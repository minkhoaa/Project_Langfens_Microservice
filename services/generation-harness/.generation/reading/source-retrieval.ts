import { createHash } from 'node:crypto';
import dns from 'node:dns';
import net from 'node:net';
import { readFileSync } from 'node:fs';
import type { ExtensionAPI, ToolDefinition } from 'generation-harness-core';
import type { JsonValue } from 'generation-harness-core/ai';
import type { TSchema } from 'typebox';
import { pinnedSourceRequest, type SourceRequest } from './source-transport.ts';

export type SourceStatus = 'VERIFIED' | 'UNVERIFIED' | 'FAILED';

export interface SourceProvenance {
  mode: 'search' | 'direct' | 'doi';
  environment: 'offline-fixture' | 'live-network' | 'injected-mock';
  query?: string;
  sourceFixturePath?: string;
}

export interface SourceRetrievalResult {
  retrievalId?: string;
  sourceId: string;
  title: string;
  publisher: string;
  url: string | null;
  doi: string | null;
  retrievedAt: string;
  excerpt: string;
  citation: string;
  contentHash: string;
  status: SourceStatus;
  error?: string;
  provenance: SourceProvenance;
}

export interface MockSourceEntry {
  sourceId: string;
  title: string;
  publisher: string;
  url?: string | null;
  doi?: string | null;
  year?: number;
  content: string;
  topics?: string[];
}

export interface RetrieveSourceOptions {
  query?: string;
  url?: string;
  doi?: string;
  maxExcerptLength?: number;
  fixturePath?: string;
  timeoutMs?: number;
  signal?: AbortSignal;
  dnsResolver?: typeof dns.promises.lookup;
  fetchFn?: typeof fetch;
  requestFn?: SourceRequest;
  allowedHosts?: readonly string[];
}

export interface SafeFetchOptions {
  timeoutMs?: number;
  signal?: AbortSignal;
  maxRedirects?: number;
  maxDownloadBytes?: number;
  dnsResolver?: typeof dns.promises.lookup;
  fetchFn?: typeof fetch;
  requestFn?: SourceRequest;
  allowedHosts?: readonly string[];
}

export const MAX_EXCERPT_LENGTH = 4096;
export const MAX_DOWNLOAD_BYTES = 2 * 1024 * 1024; // 2 MB maximum fetch stream buffer

const DEFAULT_FIXTURE_URL = new URL('./test/fixtures/mock-sources.json', import.meta.url);

/**
 * Normalizes IPv6 address string into a 128-bit BigInt for strict CIDR verification.
 */
function ipv6ToBigInt(ip: string): bigint | null {
  try {
    let parts = ip.split(':');
    const doubleColon = ip.indexOf('::');
    let head: string[] = [];
    let tail: string[] = [];

    if (doubleColon !== -1) {
      const [left, right] = ip.split('::');
      head = left ? left.split(':') : [];
      tail = right ? right.split(':') : [];
    } else {
      head = parts;
    }

    let embeddedIpv4: number[] | null = null;
    const last = tail.length > 0 ? tail[tail.length - 1] : head[head.length - 1];
    if (last && last.includes('.')) {
      embeddedIpv4 = last.split('.').map(Number);
      if (tail.length > 0) tail.pop();
      else head.pop();
    }

    const wordsNeeded = 8 - (embeddedIpv4 ? 2 : 0) - (head.length + tail.length);
    const zeros = new Array(wordsNeeded >= 0 ? wordsNeeded : 0).fill('0');
    const allWords = [...head, ...zeros, ...tail];
    if (embeddedIpv4) {
      allWords.push(((embeddedIpv4[0] << 8) | embeddedIpv4[1]).toString(16));
      allWords.push(((embeddedIpv4[2] << 8) | embeddedIpv4[3]).toString(16));
    }

    const hex = allWords.map(w => (w || '0').padStart(4, '0')).join('');
    return BigInt('0x' + hex);
  } catch {
    return null;
  }
}

/**
 * Evaluates whether an IP address belongs to loopback, private, link-local,
 * carrier-grade NAT, multicast, reserved, documentation, or benchmarking ranges.
 */
export function isPrivateOrRestrictedIp(ip: string): { restricted: boolean; reason?: string } {
  if (net.isIPv4(ip)) {
    const octets = ip.split('.').map(Number);
    if (octets.length !== 4 || octets.some(o => isNaN(o) || o < 0 || o > 255)) {
      return { restricted: true, reason: 'Invalid IPv4 address format' };
    }
    const [a, b, c] = octets;
    if (a === 0) return { restricted: true, reason: 'Current network (0.0.0.0/8) is disallowed' };
    if (a === 127) return { restricted: true, reason: 'Loopback IP addresses (127.0.0.0/8) are forbidden' };
    if (a === 10) return { restricted: true, reason: 'Private IP addresses (10.0.0.0/8) are forbidden' };
    if (a === 172 && b >= 16 && b <= 31) return { restricted: true, reason: 'Private IP addresses (172.16.0.0/12) are forbidden' };
    if (a === 192 && b === 168) return { restricted: true, reason: 'Private IP addresses (192.168.0.0/16) are forbidden' };
    if (a === 169 && b === 254) return { restricted: true, reason: 'Link-local IP addresses (169.254.0.0/16) are forbidden' };
    if (a === 100 && b >= 64 && b <= 127) return { restricted: true, reason: 'Shared address space (100.64.0.0/10) is forbidden' };
    if (a === 192 && b === 0 && c === 0) return { restricted: true, reason: 'IETF protocol assignments (192.0.0.0/24) are forbidden' };
    if (a === 192 && b === 0 && c === 2) return { restricted: true, reason: 'Documentation TEST-NET-1 (192.0.2.0/24) is forbidden' };
    if (a === 192 && b === 88 && c === 99) return { restricted: true, reason: '6to4 relay anycast (192.88.99.0/24) is forbidden' };
    if (a === 198 && b >= 18 && b <= 19) return { restricted: true, reason: 'Benchmarking (198.18.0.0/15) is forbidden' };
    if (a === 198 && b === 51 && c === 100) return { restricted: true, reason: 'Documentation TEST-NET-2 (198.51.100.0/24) is forbidden' };
    if (a === 203 && b === 0 && c === 113) return { restricted: true, reason: 'Documentation TEST-NET-3 (203.0.113.0/24) is forbidden' };
    if (a >= 224 && a <= 239) return { restricted: true, reason: 'Multicast IP addresses (224.0.0.0/4) are forbidden' };
    if (a >= 240) return { restricted: true, reason: 'Reserved / broadcast IP addresses (240.0.0.0/4) are forbidden' };
    return { restricted: false };
  }

  if (net.isIPv6(ip)) {
    if (ip.includes('%')) return { restricted: true, reason: 'Scoped IPv6 addresses are forbidden' };
    const bi = ipv6ToBigInt(ip);
    if (bi === null) return { restricted: true, reason: 'Malformed IPv6 address' };
    if (bi === 0n) return { restricted: true, reason: 'IPv6 unspecified address (::) is forbidden' };
    if (bi === 1n) return { restricted: true, reason: 'IPv6 loopback address (::1) is forbidden' };
    // Ordinary global unicast only: no translation, tunnelling or special-use space.
    if (bi >> 125n !== 1n || bi >> 105n === 0x100080n || bi >> 112n === 0x2002n || bi >> 108n === 0x3fff0n) {
      return { restricted: true, reason: 'IPv6 non-global, special-purpose or transition address is forbidden' };
    }

    // IPv4-mapped (::ffff:0:0/96)
    if (bi >> 32n === 0xffffn) {
      const v4 = [Number((bi >> 24n) & 0xffn), Number((bi >> 16n) & 0xffn), Number((bi >> 8n) & 0xffn), Number(bi & 0xffn)].join('.');
      const sub = isPrivateOrRestrictedIp(v4);
      if (sub.restricted) return { restricted: true, reason: `IPv4-mapped IPv6 restricted: ${sub.reason}` };
    }

    // IPv4-compatible (::/96)
    if (bi >> 32n === 0n && bi > 1n) {
      const v4 = [Number((bi >> 24n) & 0xffn), Number((bi >> 16n) & 0xffn), Number((bi >> 8n) & 0xffn), Number(bi & 0xffn)].join('.');
      const sub = isPrivateOrRestrictedIp(v4);
      if (sub.restricted) return { restricted: true, reason: `IPv4-compatible IPv6 restricted: ${sub.reason}` };
    }

    // NAT64 (64:ff9b::/96 and 64:ff9b:1::/48)
    if (bi >> 32n === BigInt('0x64ff9b0000000000000000') || bi >> 80n === BigInt('0x64ff9b0001')) {
      const v4 = [Number((bi >> 24n) & 0xffn), Number((bi >> 16n) & 0xffn), Number((bi >> 8n) & 0xffn), Number(bi & 0xffn)].join('.');
      const sub = isPrivateOrRestrictedIp(v4);
      if (sub.restricted) return { restricted: true, reason: `NAT64 mapped IPv4 restricted: ${sub.reason}` };
    }

    // Unique local addresses (fc00::/7) -> fc00:: to fdff::
    if ((bi >> 121n) === (BigInt('0xfc00') >> 9n)) {
      return { restricted: true, reason: 'IPv6 unique local addresses (fc00::/7) are forbidden' };
    }

    // Link-local addresses (fe80::/10) -> fe80:: to febf::
    if ((bi >> 118n) === (BigInt('0xfe80') >> 6n)) {
      return { restricted: true, reason: 'IPv6 link-local addresses (fe80::/10) are forbidden' };
    }

    // Site-local addresses (fec0::/10)
    if ((bi >> 118n) === (BigInt('0xfec0') >> 6n)) {
      return { restricted: true, reason: 'IPv6 site-local addresses (fec0::/10) are forbidden' };
    }

    // Multicast (ff00::/8)
    if ((bi >> 120n) === 0xffn) {
      return { restricted: true, reason: 'IPv6 multicast addresses (ff00::/8) are forbidden' };
    }

    // Documentation (2001:db8::/32)
    if ((bi >> 96n) === 0x20010db8n) {
      return { restricted: true, reason: 'IPv6 documentation addresses (2001:db8::/32) are forbidden' };
    }

    // Benchmarking (2001:2::/48)
    if ((bi >> 80n) === 0x200100020000n) {
      return { restricted: true, reason: 'IPv6 benchmarking addresses (2001:2::/48) are forbidden' };
    }

    return { restricted: false };
  }

  return { restricted: true, reason: 'Invalid IP address' };
}

/**
 * Validates and sanitizes a URL against SSRF and network security rules.
 * Strictly permits only http: and https: protocols.
 * Rejects private, loopback, link-local, multicast, RFC6598, and internal IPs.
 * Rejects non-standard ports (allowed: 80, 443, or omitted default).
 */
export function validateUrl(rawUrl: string): { valid: boolean; error?: string; parsed?: URL } {
  if (typeof rawUrl !== 'string' || !rawUrl.trim()) {
    return { valid: false, error: 'URL must be a non-empty string.' };
  }

  let parsed: URL;
  try {
    parsed = new URL(rawUrl.trim());
  } catch {
    return { valid: false, error: 'Malformed URL.' };
  }

  // Strictly allow only http: and https: protocols
  if (parsed.protocol !== 'http:' && parsed.protocol !== 'https:') {
    return { valid: false, error: `Disallowed protocol '${parsed.protocol}'. Only http: and https: are permitted.` };
  }

  // Reject credentials in URL
  if (parsed.username || parsed.password) {
    return { valid: false, error: 'User credentials in URL are prohibited.' };
  }

  // Check port (allow only standard ports: 80 for http, 443 for https, or empty)
  if (parsed.port) {
    const portNum = Number(parsed.port);
    const standardPort = parsed.protocol === 'https:' ? 443 : 80;
    if (portNum !== standardPort) {
      return { valid: false, error: `Non-standard port '${parsed.port}' is disallowed.` };
    }
  }

  let host = parsed.hostname.trim().toLowerCase();

  // Strip IPv6 brackets if present
  if (host.startsWith('[') && host.endsWith(']')) {
    host = host.slice(1, -1).toLowerCase();
  }

  // Strip trailing FQDN dots
  host = host.replace(/\.+$/, '');

  // Reject empty host
  if (!host) {
    return { valid: false, error: 'Host is missing.' };
  }

  // Reject localhost and *.localhost
  if (host === 'localhost' || host.endsWith('.localhost')) {
    return { valid: false, error: 'Localhost destinations are forbidden.' };
  }

  // Reject internal/suspicious TLDs
  const suspiciousTlds = ['.local', '.internal', '.corp', '.lan', '.home', '.arpa'];
  if (suspiciousTlds.some(tld => host.endsWith(tld))) {
    return { valid: false, error: 'Internal/local domains are forbidden.' };
  }

  // Check if host is an IP address literal
  if (net.isIP(host)) {
    const ipCheck = isPrivateOrRestrictedIp(host);
    if (ipCheck.restricted) {
      return { valid: false, error: ipCheck.reason ?? 'Restricted IP address.' };
    }
  }

  return { valid: true, parsed };
}

/**
 * Resolves hostname via DNS and strictly validates all returned IP addresses against SSRF rules.
 */
export async function resolveAndValidateHost(
  hostname: string,
  dnsResolver: typeof dns.promises.lookup = dns.promises.lookup
): Promise<{ valid: boolean; error?: string; resolvedIps?: string[] }> {
  let cleanHost = hostname.trim().toLowerCase();
  if (cleanHost.startsWith('[') && cleanHost.endsWith(']')) {
    cleanHost = cleanHost.slice(1, -1);
  }
  cleanHost = cleanHost.replace(/\.+$/, '');

  if (net.isIP(cleanHost)) {
    const ipCheck = isPrivateOrRestrictedIp(cleanHost);
    if (ipCheck.restricted) {
      return { valid: false, error: `SSRF_PROTECTION_VIOLATION: ${ipCheck.reason}` };
    }
    return { valid: true, resolvedIps: [cleanHost] };
  }

  try {
    const results = await dnsResolver(cleanHost, { all: true });
    if (!results || results.length === 0) {
      return { valid: false, error: 'DNS_RESOLUTION_FAILED: No IP records found.' };
    }

    const resolvedIps: string[] = [];
    for (const record of results) {
      const addr = record?.address;
      if (typeof addr !== 'string' || net.isIP(addr) === 0) {
        return { valid: false, error: 'DNS_RESOLUTION_FAILED: Resolver returned an invalid address.' };
      }
      resolvedIps.push(addr);
      const ipCheck = isPrivateOrRestrictedIp(addr);
      if (ipCheck.restricted) {
        return {
          valid: false,
          error: 'SSRF_PROTECTION_VIOLATION: Resolver returned a restricted address.',
          resolvedIps,
        };
      }
    }

    return { valid: true, resolvedIps };
  } catch (err) {
    return { valid: false, error: 'DNS_RESOLUTION_ERROR: Host resolution failed.' };
  }
}

/**
 * Sanitizes untrusted text content:
 * - Strips dangerous control characters (preserves newlines \n, \r, tabs \t).
 * - Truncates content to max bound.
 */
export function sanitizeContent(content: string, maxBound = MAX_EXCERPT_LENGTH): string {
  if (typeof content !== 'string') return '';
  // Remove ASCII control characters except \t, \n, \r (0x09, 0x0A, 0x0D)
  // Also remove null bytes, 0x00-0x08, 0x0B, 0x0C, 0x0E-0x1F, 0x7F
  let sanitized = content.replace(/[\u0000-\u0008\u000B\u000C\u000E-\u001F\u007F]/g, '');

  // Truncate to max bound safely without splitting UTF-16 surrogate pairs
  if (sanitized.length > maxBound) {
    let cutoff = maxBound;
    // If cutoff splits a surrogate pair, adjust backwards
    const code = sanitized.charCodeAt(cutoff - 1);
    if (code >= 0xd800 && code <= 0xdbff) {
      cutoff--;
    }
    sanitized = sanitized.slice(0, cutoff);
  }

  return sanitized;
}

/**
 * Computes SHA-256 of text content.
 */
export function computeContentHash(content: string): string {
  return createHash('sha256').update(content, 'utf8').digest('hex');
}

/**
 * Builds verifiable citation string containing metadata.
 */
export function buildCitation(meta: { title: string; publisher: string; year?: number; doi?: string | null; url?: string | null }): string {
  const parts: string[] = [];
  if (meta.title) parts.push(`"${meta.title}"`);
  if (meta.publisher) parts.push(meta.publisher);
  if (meta.year) parts.push(`(${meta.year})`);
  if (meta.doi) parts.push(`DOI: ${meta.doi}`);
  else if (meta.url) parts.push(meta.url);
  return parts.join(', ');
}

/**
 * Loads mock sources from fixture file deterministically.
 */
export function loadMockSources(fixturePath?: string): MockSourceEntry[] {
  try {
    const raw = fixturePath ? readFileSync(fixturePath, 'utf8') : readFileSync(DEFAULT_FIXTURE_URL, 'utf8');
    const parsed = JSON.parse(raw);
    return Array.isArray(parsed) ? parsed : [];
  } catch {
    return [];
  }
}

/**
 * Hardened HTTP client with manual redirect handling, per-hop DNS validation,
 * streaming size limits, timeouts, cancellation, and content-type enforcement.
 */
export async function safeFetch(
  initialUrl: string,
  options: SafeFetchOptions = {}
): Promise<{ ok: boolean; status?: number; content?: string; error?: string; finalUrl?: string }> {
  const maxRedirects = options.maxRedirects ?? 3;
  const maxDownloadBytes = options.maxDownloadBytes ?? MAX_DOWNLOAD_BYTES;
  const timeoutMs = options.timeoutMs ?? 5000;
  if (!Number.isInteger(maxRedirects) || maxRedirects < 0 || maxRedirects > 5 ||
      !Number.isInteger(maxDownloadBytes) || maxDownloadBytes < 1 || maxDownloadBytes > MAX_DOWNLOAD_BYTES ||
      !Number.isFinite(timeoutMs) || timeoutMs <= 0 || timeoutMs > 30000) return { ok: false, error: 'INVALID_RETRIEVAL_LIMITS' };
  const dnsResolver = options.dnsResolver ?? dns.promises.lookup;
  const fetchFn = options.fetchFn;
  const allowedHosts = options.allowedHosts ?? (process.env.READING_SOURCE_ALLOWED_HOSTS ?? '').split(',').map(h => h.trim().toLowerCase()).filter(Boolean);
  if (!fetchFn && !options.requestFn && (process.env.GENERATION_HARNESS_OFFLINE === '1' || process.env.OFFLINE === '1' || !allowedHosts.length)) {
    return { ok: false, error: 'EXTERNAL_RETRIEVAL_DISABLED: explicit host authorization is required.' };
  }
  if (options.signal?.aborted) return { ok: false, error: 'FETCH_TIMEOUT_OR_CANCELLED' };
  const controller = new AbortController();
  const combinedSignal = options.signal ? AbortSignal.any([options.signal, controller.signal]) : controller.signal;
  const timeoutTimer = setTimeout(() => controller.abort(), timeoutMs);
  const bounded = <T>(operation: Promise<T>): Promise<T> => new Promise<T>((resolve, reject) => {
    const onAbort = () => { combinedSignal.removeEventListener('abort', onAbort); reject(new Error('FETCH_TIMEOUT_OR_CANCELLED')); };
    if (combinedSignal.aborted) { operation.catch(() => {}); reject(new Error('FETCH_TIMEOUT_OR_CANCELLED')); return; }
    combinedSignal.addEventListener('abort', onAbort, { once: true });
    operation.then(
      value => { combinedSignal.removeEventListener('abort', onAbort); resolve(value); },
      error => { combinedSignal.removeEventListener('abort', onAbort); reject(error); },
    );
  });

  let currentUrl = initialUrl;
  let hops = 0;

  const allowedContentTypes = [
    'text/html',
    'text/plain',
    'application/json',
    'application/xml',
    'text/xml',
    'application/xhtml+xml',
  ];

  let activeBody: ReadableStream<Uint8Array> | null = null;
  let activeReader: ReadableStreamDefaultReader<Uint8Array> | undefined;
  const cancelBody = () => {
    try { void (activeReader ? activeReader.cancel() : activeBody?.cancel())?.catch(() => {}); } catch { /* no untrusted cleanup wait */ }
    activeReader = undefined; activeBody = null;
  };
  try { while (hops <= maxRedirects) {
    // 1. Validate URL syntax and port
    const urlCheck = validateUrl(currentUrl);
    if (!urlCheck.valid || !urlCheck.parsed) {
      return { ok: false, error: `SSRF_PROTECTION_VIOLATION: ${urlCheck.error}` };
    }

    if (combinedSignal.aborted) return { ok: false, error: 'FETCH_TIMEOUT_OR_CANCELLED' };
    if (!fetchFn && (!allowedHosts.includes(urlCheck.parsed.hostname.toLowerCase()) || urlCheck.parsed.protocol !== 'https:')) {
      return { ok: false, error: 'SOURCE_HOST_NOT_AUTHORIZED' };
    }
    // 2. Validate DNS resolution for current hop
    let dnsCheck: Awaited<ReturnType<typeof resolveAndValidateHost>>;
    try { dnsCheck = await bounded(resolveAndValidateHost(urlCheck.parsed.hostname, dnsResolver)); }
    catch { return { ok: false, error: 'FETCH_TIMEOUT_OR_CANCELLED' }; }
    if (!dnsCheck.valid) {
      return { ok: false, error: dnsCheck.error };
    }

    // 3. Prepare timeout and abort signals
    let response: Response;
    try {
      const request = fetchFn ? fetchFn(currentUrl, {
        method: 'GET', redirect: 'manual', signal: combinedSignal,
      }) : pinnedSourceRequest(urlCheck.parsed, dnsCheck.resolvedIps!, combinedSignal, options.requestFn);
      request.then(r => { if (combinedSignal.aborted) { try { void r.body?.cancel().catch(() => {}); } catch {} } }, () => {});
      response = await bounded(request);
      activeBody = response.body;
    } catch {
      return { ok: false, error: combinedSignal.aborted ? 'FETCH_TIMEOUT_OR_CANCELLED' : 'NETWORK_ERROR' };
    }

    // 4. Handle redirects manually to protect against open redirects to internal metadata
    if (response.status >= 300 && response.status < 400) {
      hops++;
      if (hops > maxRedirects) {
        return { ok: false, error: 'REDIRECT_LIMIT_EXCEEDED: Exceeded maximum allowed redirects.' };
      }
      const location = response.headers.get('location');
      if (!location) {
        return { ok: false, error: 'REDIRECT_ERROR: Redirect response missing Location header.' };
      }
      try { currentUrl = new URL(location, currentUrl).href; }
      catch { return { ok: false, error: 'REDIRECT_ERROR: Malformed Location header.' }; }
      cancelBody();
      continue;
    }

    if (!response.ok) {
      return { ok: false, status: response.status, error: `HTTP_ERROR_${response.status}` };
    }

    // 5. Content-Type validation
    const rawContentType = response.headers.get('content-type');
    const mimeType = rawContentType?.split(';')[0].trim().toLowerCase() ?? '';
    const isAllowedType = allowedContentTypes.includes(mimeType);
    if (!isAllowedType) return { ok: false, error: 'UNSUPPORTED_CONTENT_TYPE' };
    if (response.headers.get('content-encoding') && response.headers.get('content-encoding') !== 'identity') {
      return { ok: false, error: 'UNSUPPORTED_CONTENT_ENCODING' };
    }

    // 6. Content-Length pre-check
    const contentLength = Number(response.headers.get('content-length'));
    if (!isNaN(contentLength) && contentLength > maxDownloadBytes) {
      return { ok: false, error: `RESPONSE_SIZE_EXCEEDED: Content length ${contentLength} exceeds limit ${maxDownloadBytes}.` };
    }

    // 7. Bounded streaming read
    if (!response.body) {
      return { ok: true, status: response.status, content: '', finalUrl: currentUrl };
    }

    const reader = response.body.getReader();
    activeReader = reader;
    const chunks: Uint8Array[] = [];
    let bytesReceived = 0;

    try {
      while (true) {
        const { done, value } = await bounded(reader.read());
        if (done) break;
        if (value) {
          bytesReceived += value.length;
          if (bytesReceived > maxDownloadBytes) {
            cancelBody();
            return { ok: false, error: 'RESPONSE_SIZE_EXCEEDED' };
          }
          chunks.push(value);
        }
      }
    } catch {
      cancelBody();
      return { ok: false, error: combinedSignal.aborted ? 'FETCH_TIMEOUT_OR_CANCELLED' : 'STREAM_READ_ERROR' };
    }

    const totalBuffer = new Uint8Array(bytesReceived);
    let offset = 0;
    for (const chunk of chunks) {
      totalBuffer.set(chunk, offset);
      offset += chunk.length;
    }

    const text = new TextDecoder('utf-8').decode(totalBuffer);
    return { ok: true, status: response.status, content: text, finalUrl: currentUrl };
  }

  return { ok: false, error: 'REDIRECT_LIMIT_EXCEEDED' };
  } catch { return { ok: false, error: combinedSignal.aborted ? 'FETCH_TIMEOUT_OR_CANCELLED' : 'SOURCE_RETRIEVAL_ERROR' }; }
  finally { clearTimeout(timeoutTimer); cancelBody(); }
}

/**
 * Primary source retrieval function.
 * Deterministic offline support via mock-sources fixture.
 * Strictly verifies SSRF guards, hashing, and excerpt bounds.
 */
export async function retrieveSource(options: RetrieveSourceOptions): Promise<SourceRetrievalResult> {
  const now = new Date().toISOString();
  const maxExcerpt = Math.min(MAX_EXCERPT_LENGTH, Math.max(0, Number.isFinite(options.maxExcerptLength) ? Math.floor(options.maxExcerptLength!) : MAX_EXCERPT_LENGTH));
  const isOffline = process.env.GENERATION_HARNESS_OFFLINE === '1' || process.env.OFFLINE === '1';
  if(options.signal?.aborted) return {
    sourceId:'cancelled-source',title:'',publisher:'',url:options.url??null,doi:options.doi??null,
    retrievedAt:now,excerpt:'',citation:'',contentHash:'',status:'FAILED',error:'FETCH_TIMEOUT_OR_CANCELLED',
    provenance:{mode:options.url?'direct':options.doi?'doi':'search',environment:isOffline||options.fixturePath?'offline-fixture':'live-network'},
  };

  // 1. If URL is provided, enforce SSRF guard and DNS resolution
  if (options.url) {
    const check = validateUrl(options.url);
    if (!check.valid || !check.parsed) {
      return {
        sourceId: 'invalid-source-url',
        title: '',
        publisher: '',
        url: options.url,
        doi: options.doi ?? null,
        retrievedAt: now,
        excerpt: '',
        citation: '',
        contentHash: '',
        status: 'FAILED',
        error: `SSRF_PROTECTION_VIOLATION: ${check.error}`,
        provenance: {
          mode: 'direct',
          environment: isOffline ? 'offline-fixture' : 'live-network',
        },
      };
    }

    // Fixture matching never resolves DNS. Live DNS is bounded and pinned by safeFetch.
  }

  // 2. Offline fixture mode handling
  if (isOffline || options.fixturePath) {
    const mockSources = loadMockSources(options.fixturePath);
    let matched: MockSourceEntry | undefined;

    if (options.doi) {
      const targetDoi = options.doi.trim().toLowerCase();
      matched = mockSources.find(s => s.doi?.toLowerCase() === targetDoi);
    } else if (options.url) {
      const targetUrl = options.url.trim().toLowerCase();
      matched = mockSources.find(s => s.url?.toLowerCase() === targetUrl);
    } else if (options.query) {
      const queryTerms = options.query.toLowerCase().split(/\s+/).filter(Boolean);
      matched = mockSources.find(s => {
        const titleMatch = queryTerms.some(term => s.title.toLowerCase().includes(term));
        const topicMatch = s.topics?.some(topic => queryTerms.some(term => topic.toLowerCase().includes(term)));
        const contentMatch = queryTerms.some(term => s.content.toLowerCase().includes(term));
        return titleMatch || topicMatch || contentMatch;
      });
    }

    if (!matched) {
      return {
        sourceId: 'unverified-source',
        title: '',
        publisher: '',
        url: options.url ?? null,
        doi: options.doi ?? null,
        retrievedAt: now,
        excerpt: '',
        citation: '',
        contentHash: '',
        status: 'UNVERIFIED',
        error: 'NO_AUTHORITATIVE_SOURCE_FOUND: Reliable evidence unavailable in offline source fixture.',
        provenance: {
          mode: options.url ? 'direct' : options.doi ? 'doi' : 'search',
          environment: 'offline-fixture',
          query: options.query,
          sourceFixturePath: options.fixturePath ?? 'test/fixtures/mock-sources.json',
        },
      };
    }

    const sanitizedExcerpt = sanitizeContent(matched.content, maxExcerpt);
    const contentHash = computeContentHash(matched.content);
    const citation = buildCitation({
      title: matched.title,
      publisher: matched.publisher,
      year: matched.year,
      doi: matched.doi,
      url: matched.url,
    });

    return {
      sourceId: matched.sourceId,
      title: matched.title,
      publisher: matched.publisher,
      url: matched.url ?? null,
      doi: matched.doi ?? null,
      retrievedAt: now,
      excerpt: sanitizedExcerpt,
      citation,
      contentHash,
      status: 'VERIFIED',
      provenance: {
        mode: options.url ? 'direct' : options.doi ? 'doi' : 'search',
        environment: 'offline-fixture',
        query: options.query,
        sourceFixturePath: options.fixturePath ?? 'test/fixtures/mock-sources.json',
      },
    };
  }

  // 3. Live network retrieval with safeFetch
  if (options.url) {
    const fetchResult = await safeFetch(options.url, {
      timeoutMs: options.timeoutMs,
      signal: options.signal,
      dnsResolver: options.dnsResolver,
      fetchFn: options.fetchFn,
      requestFn: options.requestFn,
      allowedHosts: options.allowedHosts,
      maxDownloadBytes: MAX_DOWNLOAD_BYTES,
    });

    if (!fetchResult.ok || !fetchResult.content) {
      return {
        sourceId: 'failed-network-retrieval',
        title: '',
        publisher: '',
        url: options.url,
        doi: options.doi ?? null,
        retrievedAt: now,
        excerpt: '',
        citation: '',
        contentHash: '',
        status: 'FAILED',
        error: fetchResult.error ?? 'NETWORK_RETRIEVAL_FAILED',
        provenance: {
          mode: 'direct',
          environment: options.fetchFn || options.requestFn || options.dnsResolver ? 'injected-mock' : 'live-network',
        },
      };
    }

    const sanitizedExcerpt = sanitizeContent(fetchResult.content, maxExcerpt);
    const contentHash = computeContentHash(fetchResult.content);
    const finalUrl = fetchResult.finalUrl ?? options.url;
    const citation = buildCitation({
      title: 'Retrieved Web Document',
      publisher: new URL(finalUrl).hostname,
      url: finalUrl,
    });

    return {
      sourceId: `web-${contentHash.slice(0, 16)}`,
      title: 'Retrieved Web Document',
      publisher: new URL(finalUrl).hostname,
      url: finalUrl,
      doi: options.doi ?? null,
      retrievedAt: now,
      excerpt: sanitizedExcerpt,
      citation,
      contentHash,
      status: 'VERIFIED',
      provenance: {
        mode: 'direct',
        environment: options.fetchFn || options.requestFn || options.dnsResolver ? 'injected-mock' : 'live-network',
      },
    };
  }

  return {
    sourceId: 'unverified-network',
    title: '',
    publisher: '',
    url: options.url ?? null,
    doi: options.doi ?? null,
    retrievedAt: now,
    excerpt: '',
    citation: '',
    contentHash: '',
    status: 'UNVERIFIED',
    error: 'DIRECT_URL_REQUIRED: Live DOI resolution and keyword search are not implemented.',
    provenance: {
      mode: options.url ? 'direct' : options.doi ? 'doi' : 'search',
      environment: 'live-network',
      query: options.query,
    },
  };
}

/**
 * Creates ToolDefinition compatible with harness extension API.
 */
export function createSourceRetrievalTools(): ToolDefinition<TSchema, SourceRetrievalResult>[] {
  const parameters: TSchema = {
    type: 'object',
    properties: {
      query: { type: 'string', description: 'Offline fixture search keywords only. Live literature search is not implemented; supply an approved direct URL.' },
      url: { type: 'string', description: 'Authoritative source URL (http/https only, SSRF guarded).' },
      doi: { type: 'string', description: 'DOI fixture lookup or metadata for a direct URL; live DOI resolution is not implemented.' },
      maxExcerptLength: { type: 'integer', description: 'Maximum excerpt length in characters (default 4096).' },
    },
    additionalProperties: false,
  };

  const outputSchema: TSchema = {
    type: 'object',
    required: ['sourceId', 'title', 'publisher', 'retrievedAt', 'excerpt', 'citation', 'contentHash', 'status', 'provenance'],
    properties: {
      retrievalId: { type: 'string' },
      sourceId: { type: 'string' },
      title: { type: 'string' },
      publisher: { type: 'string' },
      url: { anyOf: [{ type: 'string' }, { type: 'null' }] },
      doi: { anyOf: [{ type: 'string' }, { type: 'null' }] },
      retrievedAt: { type: 'string' },
      excerpt: { type: 'string' },
      citation: { type: 'string' },
      contentHash: { type: 'string' },
      status: { enum: ['VERIFIED', 'UNVERIFIED', 'FAILED'] },
      error: { type: 'string' },
      provenance: { type: 'object', additionalProperties: true },
    },
    additionalProperties: false,
  };

  const tool: ToolDefinition<TSchema, SourceRetrievalResult> = {
    name: 'retrieve_source',
    label: 'retrieve_source',
    description: 'Retrieve an approved direct HTTPS source using DNS-pinned transport and bounded streaming, or an explicitly labelled offline fixture. VERIFIED means retrieved bytes/metadata, not scientific truth or publication approval. Live keyword search and DOI-only lookup are unavailable.',
    parameters,
    outputSchema,
    async execute(_id: string, args: unknown, signal): Promise<{
      content: { type: 'text'; text: string }[];
      details: SourceRetrievalResult;
      structuredContent: JsonValue;
      isError: boolean;
    }> {
      const typedArgs = (args && typeof args === 'object' ? args : {}) as RetrieveSourceOptions;
      const result = { ...await retrieveSource({ ...typedArgs, signal }), retrievalId: _id };
      return {
        content: [{ type: 'text', text: JSON.stringify(result) }],
        details: result,
        structuredContent: result as unknown as JsonValue,
        isError: result.status === 'FAILED',
      };
    },
  };

  return [tool];
}

const ACADEMIC_ALLOWED_HOSTS: Record<'openalex' | 'crossref' | 'wikipedia', string> = {
  openalex: 'api.openalex.org',
  crossref: 'api.crossref.org',
  wikipedia: 'en.wikipedia.org',
};

function reconstructOpenAlexAbstract(invertedIndex: Record<string, number[]> | null | undefined): string {
  if (!invertedIndex || typeof invertedIndex !== 'object') return '';
  const tokens: Array<[number, string]> = [];
  for (const [word, positions] of Object.entries(invertedIndex)) {
    if (!Array.isArray(positions)) continue;
    for (const pos of positions) {
      if (Number.isInteger(pos) && pos >= 0) tokens.push([pos, word]);
    }
  }
  tokens.sort((a, b) => a[0] - b[0]);
  return tokens.map((t) => t[1]).join(' ');
}

export async function retrieveAcademicProvider(
  provider: 'openalex' | 'crossref' | 'wikipedia',
  query: string,
  options: Omit<RetrieveSourceOptions, 'query' | 'url' | 'doi'> = {}
): Promise<SourceRetrievalResult> {
  const cleanQuery = String(query || '').trim();
  const now = new Date().toISOString();
  const isOffline = process.env.GENERATION_HARNESS_OFFLINE === '1' || process.env.OFFLINE === '1';
  if (!cleanQuery) {
    return {
      sourceId: `${provider}-invalid`,
      title: '',
      publisher: provider,
      url: null,
      doi: null,
      retrievedAt: now,
      excerpt: '',
      citation: '',
      contentHash: '',
      status: 'FAILED',
      error: 'EMPTY_QUERY',
      provenance: { mode: 'search', environment: isOffline ? 'offline-fixture' : 'live-network', query: cleanQuery },
    };
  }

  if (isOffline && !options.fetchFn && !options.requestFn) {
    return retrieveSource({ ...options, query: cleanQuery });
  }

  const host = ACADEMIC_ALLOWED_HOSTS[provider];
  const encoded = encodeURIComponent(cleanQuery);
  const url =
    provider === 'openalex'
      ? `https://api.openalex.org/works?search=${encoded}&per-page=1`
      : provider === 'crossref'
        ? `https://api.crossref.org/works?query=${encoded}&rows=1`
        : `https://en.wikipedia.org/api/rest_v1/page/summary/${encoded.replace(/%20/g, '_')}`;

  const envAllowed = (process.env.READING_SOURCE_ALLOWED_HOSTS ?? '')
    .split(',')
    .map((h) => h.trim().toLowerCase())
    .filter(Boolean);
  const allowedHosts = options.allowedHosts ?? (envAllowed.length ? envAllowed : []);
  if (!options.fetchFn && !allowedHosts.includes(host)) {
    return {
      sourceId: `${provider}-blocked`,
      title: '',
      publisher: host,
      url,
      doi: null,
      retrievedAt: now,
      excerpt: '',
      citation: '',
      contentHash: '',
      status: 'UNVERIFIED',
      error: `SOURCE_HOST_NOT_AUTHORIZED: add '${host}' to READING_SOURCE_ALLOWED_HOSTS for live ${provider} lookup.`,
      provenance: { mode: 'search', environment: 'live-network', query: cleanQuery },
    };
  }

  const fetched = await safeFetch(url, { ...options, allowedHosts: [host] });
  if (!fetched.ok || !fetched.content) {
    return {
      sourceId: `${provider}-failed`,
      title: '',
      publisher: host,
      url,
      doi: null,
      retrievedAt: now,
      excerpt: '',
      citation: '',
      contentHash: '',
      status: 'FAILED',
      error: fetched.error ?? 'NETWORK_RETRIEVAL_FAILED',
      provenance: { mode: 'search', environment: options.fetchFn || options.requestFn ? 'injected-mock' : 'live-network', query: cleanQuery },
    };
  }

  try {
    const data = JSON.parse(fetched.content) as Record<string, any>;
    let title = cleanQuery;
    let publisher = host;
    let doi: string | null = null;
    let excerpt = '';
    let itemUrl: string | null = url;

    if (provider === 'openalex') {
      const work = data.results?.[0];
      if (!work) throw new Error('NO_OPENALEX_RESULTS');
      title = String(work.title || cleanQuery);
      publisher = String(work.primary_location?.source?.display_name || 'OpenAlex');
      doi = work.doi ? String(work.doi).replace(/^https?:\/\/doi\.org\//i, '') : null;
      itemUrl = work.id ? String(work.id) : url;
      excerpt = reconstructOpenAlexAbstract(work.abstract_inverted_index) || title;
    } else if (provider === 'crossref') {
      const item = data.message?.items?.[0];
      if (!item) throw new Error('NO_CROSSREF_RESULTS');
      title = Array.isArray(item.title) ? String(item.title[0] || cleanQuery) : String(item.title || cleanQuery);
      publisher = String(item.publisher || 'Crossref');
      doi = item.DOI ? String(item.DOI) : null;
      itemUrl = item.URL ? String(item.URL) : url;
      excerpt = String(item.abstract || title).replace(/<[^>]+>/g, ' ').replace(/\s+/g, ' ').trim();
    } else {
      title = String(data.title || cleanQuery);
      publisher = 'Wikipedia';
      itemUrl = data.content_urls?.desktop?.page ? String(data.content_urls.desktop.page) : url;
      excerpt = String(data.extract || '');
    }

    const sanitizedExcerpt = sanitizeContent(excerpt, options.maxExcerptLength ?? MAX_EXCERPT_LENGTH);
    return {
      sourceId: `${provider}-${computeContentHash(title).slice(0, 12)}`,
      title,
      publisher,
      url: itemUrl,
      doi,
      retrievedAt: now,
      excerpt: sanitizedExcerpt,
      citation: buildCitation({ title, publisher, doi, url: itemUrl }),
      contentHash: computeContentHash(fetched.content),
      status: sanitizedExcerpt ? 'VERIFIED' : 'UNVERIFIED',
      provenance: {
        mode: 'search',
        environment: options.fetchFn || options.requestFn ? 'injected-mock' : 'live-network',
        query: cleanQuery,
      },
    };
  } catch (err) {
    return {
      sourceId: `${provider}-parse-error`,
      title: '',
      publisher: host,
      url,
      doi: null,
      retrievedAt: now,
      excerpt: '',
      citation: '',
      contentHash: '',
      status: 'UNVERIFIED',
      error: (err as Error).message,
      provenance: { mode: 'search', environment: options.fetchFn || options.requestFn ? 'injected-mock' : 'live-network', query: cleanQuery },
    };
  }
}

export const retrieveOpenAlex = (query: string, opts?: Omit<RetrieveSourceOptions, 'query' | 'url' | 'doi'>) =>
  retrieveAcademicProvider('openalex', query, opts);
export const retrieveCrossref = (query: string, opts?: Omit<RetrieveSourceOptions, 'query' | 'url' | 'doi'>) =>
  retrieveAcademicProvider('crossref', query, opts);
export const retrieveWikipedia = (query: string, opts?: Omit<RetrieveSourceOptions, 'query' | 'url' | 'doi'>) =>
  retrieveAcademicProvider('wikipedia', query, opts);

/**
 * Extension entrypoint for Reading subagent child sessions.
 */
export default function sourceRetrieval(api: ExtensionAPI): void {
  for (const tool of createSourceRetrievalTools()) api.registerTool(tool);
}

