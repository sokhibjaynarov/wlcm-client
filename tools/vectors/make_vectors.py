"""Generates deterministic WLCM request-signing test vectors.

Written from the documented formula only (Python standard library), independent of the C# code:

  message   = METHOD + "\n" + canonical_path + "\n" + timestamp_ms + "\n" + hex(sha256(body))
  signature = hex(hmac_sha256(key = utf8(api_secret), message))
  canonical_path = path + ("?" + urlencode(sorted(query_pairs)) if query_pairs else "")

Usage: python tools/vectors/make_vectors.py > tests/fixtures/signing-vectors.json
"""
import hashlib
import hmac
import json
import sys
from urllib.parse import urlencode

SECRET = "test-secret-ünicode-s3cr3t"
TS = 1766000000123

CASES = [
    ("get-no-query", "GET", "/api/v1/partners/me", [], TS, ""),
    ("get-sorted-query", "GET", "/api/v1/integrations/orders/15/status",
     [("payment_id", "1"), ("external_id", "probe")], TS + 1, ""),
    ("get-query-space-cyrillic", "GET", "/api/v1/integrations/orders",
     [("external_id", "inv 42 Тест")], TS + 2, ""),
    ("get-query-reserved", "GET", "/api/v1/integrations/orders",
     [("external_id", "a&b=c+d")], TS + 3, ""),
    ("post-json", "POST", "/api/v1/integrations/orders", [], TS + 4,
     '{"amount":50000,"external_id":"inv-1"}'),
    ("post-empty-body", "POST", "/api/v1/integrations/orders/15/cancel", [], TS + 5, ""),
    ("post-unicode-body", "POST", "/api/v1/integrations/checkout", [], TS + 6,
     '{"description":"Obuna — dekabr"}'),
    ("delete-no-body", "DELETE", "/api/v1/subscriptions/7", [], TS + 7, ""),
]


def build(name, method, path, query, ts, body):
    canonical = path
    if query:
        canonical += "?" + urlencode(sorted(query))
    body_hash = hashlib.sha256(body.encode("utf-8")).hexdigest()
    message = "\n".join([method, canonical, str(ts), body_hash])
    signature = hmac.new(SECRET.encode("utf-8"), message.encode("utf-8"), hashlib.sha256).hexdigest()
    return {
        "name": name,
        "secret": SECRET,
        "method": method,
        "path": path,
        "query": [list(p) for p in query],
        "timestamp_ms": ts,
        "body": body,
        "canonical_path": canonical,
        "signature": signature,
    }


text = json.dumps([build(*c) for c in CASES], ensure_ascii=False, indent=2) + "\n"
sys.stdout.buffer.write(text.encode("utf-8"))
