import json
from types import SimpleNamespace
from unittest.mock import MagicMock

import httpx
from openai import APIStatusError

from app.services import groq_service as runtime


def test_mock_preflight_writes_a_report_without_calling_the_provider(monkeypatch, tmp_path, capsys):
    from app.eval.preflight_groq import main

    probe = MagicMock(side_effect=AssertionError("Mock mode must not call Groq"))
    monkeypatch.setattr(runtime.groq_service, "probe", probe)
    assert main(["--mode", "mock", "--out-dir", str(tmp_path)]) == 0
    report = json.loads((tmp_path / "groq_preflight.json").read_text(encoding="utf-8"))
    assert report == json.loads(capsys.readouterr().out) == {"ok": True, "mode": "mock", "model": "simulated"}
    probe.assert_not_called()


def test_preflight_checks_one_completion_without_sdk_retries(monkeypatch, capsys):
    from app.eval.preflight_groq import main

    client = MagicMock()
    client.__enter__.return_value = client
    client.chat.completions.create.return_value = SimpleNamespace(model="test-credential")
    factory = MagicMock(return_value=client)
    monkeypatch.setattr(runtime, "OpenAI", factory)
    monkeypatch.setattr(runtime.key_manager, "get_next_key", lambda _: ("test-credential", 0))
    monkeypatch.setitem(runtime.PROVIDERS["groq"]["models"], "large", "configured-model")

    assert main(["--mode", "live"]) == 0
    output = capsys.readouterr().out
    assert "test-credential" not in output
    report = json.loads(output)
    assert report["model"] == "configured-model"
    assert report["latency_ms"] >= 0
    client.chat.completions.create.assert_called_once()
    assert factory.call_args.kwargs["max_retries"] == 0
    assert factory.call_args.kwargs["http_client"].follow_redirects is False


def test_preflight_failure_does_not_disclose_upstream_error(monkeypatch, capsys):
    from app.eval.preflight_groq import main

    request = httpx.Request("POST", "https://example.test/")
    error = APIStatusError("would leak the credential", response=httpx.Response(401, request=request), body=None)
    client = MagicMock()
    client.__enter__.return_value = client
    client.chat.completions.create.side_effect = error
    monkeypatch.setattr(runtime, "OpenAI", lambda **_: client)
    monkeypatch.setattr(runtime.key_manager, "get_next_key", lambda _: ("test-credential", 0))

    assert main(["--mode", "live"]) != 0
    output = capsys.readouterr().out
    assert "credential" not in output
    assert json.loads(output) == {"ok": False, "status": 401, "reason": "authentication_failed"}
    client.chat.completions.create.assert_called_once()
