import asyncio
import hashlib
import json
import logging

import redis

from app.config import settings

logger = logging.getLogger(__name__)

_redis_client: redis.Redis | None = None


def _get_redis() -> redis.Redis | None:
    global _redis_client
    if _redis_client is None:
        try:
            client = redis.Redis(
                host=settings.redis_host,
                port=settings.redis_port,
                password=settings.redis_password or None,
                ssl=settings.redis_ssl,
                ssl_cert_reqs="none" if settings.redis_ssl else None,
                decode_responses=True,
                socket_connect_timeout=2,
                socket_timeout=2,
            )
            client.ping()
        except Exception as e:
            logger.warning("Redis unavailable, caching disabled: %s", e)
        else:
            _redis_client = client
    return _redis_client


def reassembly_prefix(collection: str) -> str:
    return f"reassemble:{collection}"


def versioned_prefix(prefix: str) -> str | None:
    client = _get_redis()
    if client is None:
        return None
    try:
        generation = client.get(f"{prefix}:generation") or "0"
    except redis.RedisError as exc:
        logger.warning("Unable to read cache generation for %s: %s", prefix, exc)
        return None
    return f"{prefix}:{generation}"


def invalidate_prefix(prefix: str) -> None:
    client = _get_redis()
    if client is None:
        return
    try:
        # Old entries expire normally; subsequent lookups use a new namespace.
        client.incr(f"{prefix}:generation")
    except redis.RedisError as exc:
        logger.warning("Unable to invalidate cache for %s: %s", prefix, exc)


def _cache_key(prefix: str, query_vector: list[float], top_k: int, filters: dict) -> str:
    # Hash the full vector (e.g., 1024-dim bge-m3) so queries that share a prefix
    # never collide in Redis.
    raw = json.dumps({"q": query_vector, "k": top_k, "f": filters}, sort_keys=True)
    digest = hashlib.sha256(raw.encode()).hexdigest()[:16]
    return f"{prefix}:{digest}"


def get_cached(prefix: str, query_vector: list[float], top_k: int, filters: dict) -> str | None:
    client = _get_redis()
    if not client:
        return None
    key = _cache_key(prefix, query_vector, top_k, filters)
    try:
        return client.get(key)
    except Exception:
        return None


def set_cached(
    prefix: str,
    query_vector: list[float],
    top_k: int,
    filters: dict,
    data: str,
    ttl_seconds: int = 3600,
) -> None:
    client = _get_redis()
    if not client:
        return
    key = _cache_key(prefix, query_vector, top_k, filters)
    try:
        client.setex(key, ttl_seconds, data)
    except Exception as e:
        logger.warning("Failed to cache: %s", e)


async def async_versioned_prefix(prefix: str) -> str | None:
    return await asyncio.to_thread(versioned_prefix, prefix)


async def async_invalidate_prefix(prefix: str) -> None:
    await asyncio.to_thread(invalidate_prefix, prefix)


async def async_get_cached(prefix: str, query_vector: list[float], top_k: int, filters: dict) -> str | None:
    return await asyncio.to_thread(get_cached, prefix, query_vector, top_k, filters)


async def async_set_cached(
    prefix: str,
    query_vector: list[float],
    top_k: int,
    filters: dict,
    data: str,
    ttl_seconds: int = 3600,
) -> None:
    await asyncio.to_thread(set_cached, prefix, query_vector, top_k, filters, data, ttl_seconds)
