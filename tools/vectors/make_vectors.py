"""Generates deterministic WLCM request-signing test vectors.

Written from the documented formula only (Python standard library), independent of the C# code:

  message   = METHOD + "\n" + canonical_path + "\n" + timestamp_ms + "\n" + hex(sha256(body))
  signature = hex(hmac_sha256(key = utf8(api_secret), message))
  canonical_path = path + ("?" + urlencode(sorted(query_pairs)) if query_pairs else "")

Usage: python tools/vectors/make_vectors.py > tests/fixtures/signing-vectors.json
       python tools/vectors/make_vectors.py --webhooks > tests/fixtures/webhook-vectors.json

Webhook signature (a body field, not a header), values rendered like Python str():
  payment events      message = "{order_id}:{payment_id}:{state}:{timestamp}"
  subscription events message = "{external_order_id}:{event}:{timestamp}"
  signature = hex(hmac_sha256(key = utf8(secret_key), message))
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


WEBHOOK_SECRET = "whsec-test-ünicode-k3y"
WH_TS = 1766000000123


def signed_body(fields, message):
    """Returns compact JSON text of the fields plus the signature over the message."""
    signature = hmac.new(WEBHOOK_SECRET.encode("utf-8"), message.encode("utf-8"), hashlib.sha256).hexdigest()
    return json.dumps({**fields, "signature": signature}, ensure_ascii=False, separators=(",", ":"))


def payment(order_id, payment_id, state, amount, external_id, provider, ts):
    fields = {
        "order_id": order_id, "payment_id": payment_id, "state": state, "amount": amount,
        "external_id": external_id, "provider": provider, "timestamp": ts,
    }
    # Python str() of each value (the JSON integers and strings used here)
    message = ":".join(str(x) for x in (order_id, payment_id, state, ts))
    return fields, message


def subscription(event, ext_order, ts, extra):
    fields = {"event": event, "external_order_id": ext_order, "timestamp": ts, **extra}
    return fields, ":".join([ext_order, event, str(ts)])


def webhook_vectors():
    out = []

    def add(name, fields_message, valid=True, note=None):
        fields, message = fields_message
        entry = {"name": name, "secret": WEBHOOK_SECRET, "body": signed_body(fields, message), "valid": valid}
        if note:
            entry["note"] = note
        out.append(entry)
        return fields, message

    def tamper(name, base, change, valid, note):
        fields, message = base
        changed = {**fields, **change}
        # same signature as the untampered body: it was computed over the original message
        sig = json.loads(signed_body(fields, message))["signature"]
        body = json.dumps({**changed, "signature": sig}, ensure_ascii=False, separators=(",", ":"))
        out.append({"name": name, "secret": WEBHOOK_SECRET, "body": body, "valid": valid, "note": note})

    base = add("payment-success", payment(15, 77, 2, "990.00", "inv-15", "click", WH_TS))
    tamper("payment-success-amount-tampered", base, {"amount": "1.00"}, True, "amount is not signed")
    tamper("payment-success-state-tampered", base, {"state": 1}, False, "state is signed")

    base = add("payment-cancelled", payment(15, 77, -2, "990.00", "inv-15", "payme", WH_TS + 1))
    tamper("payment-cancelled-amount-tampered", base, {"amount": "1.00"}, True, "amount is not signed")
    tamper("payment-cancelled-state-tampered", base, {"state": 2}, False, "state is signed")

    # ids as JSON strings: str() of a string is the string itself, so the message is the same
    fields, message = payment(15, 77, 2, "990.00", "inv-15", "click", WH_TS + 2)
    base = add("payment-string-ids", ({**fields, "order_id": "15", "payment_id": "77"}, message))
    tamper("payment-string-ids-amount-tampered", base, {"amount": "1.00"}, True, "amount is not signed")
    tamper("payment-string-ids-state-tampered", base, {"state": 1}, False, "state is signed")

    base = add("payment-null-external-id", payment(16, 78, 2, "50000.50", None, None, WH_TS + 3))
    tamper("payment-null-external-id-amount-tampered", base, {"amount": "1.00"}, True, "amount is not signed")
    tamper("payment-null-external-id-state-tampered", base, {"state": 1}, False, "state is signed")

    base = add("subscription-charged", subscription(
        "subscription.charged", "sub-ord-9", WH_TS + 4,
        {"external_user_id": "u-1", "subscription_id": 5, "payment_id": 91, "card_id": "card-1",
         "amount": "49000.00", "status": "success"}))
    tamper("subscription-charged-amount-tampered", base, {"amount": "1.00"}, True, "amount is not signed")
    tamper("subscription-charged-event-tampered", base, {"event": "subscription.refunded"}, False, "event is signed")

    base = add("subscription-charge-failed", subscription(
        "subscription.charge_failed", "sub-ord-9", WH_TS + 5,
        {"external_user_id": "u-1", "subscription_id": 5, "payment_id": None, "card_id": "card-1",
         "amount": "49000.00", "status": "failed"}))
    tamper("subscription-charge-failed-amount-tampered", base, {"amount": "1.00"}, True, "amount is not signed")
    tamper("subscription-charge-failed-event-tampered", base, {"event": "subscription.charged"}, False, "event is signed")
    return out


if "--webhooks" in sys.argv[1:]:
    text = json.dumps(webhook_vectors(), ensure_ascii=False, indent=2) + "\n"
else:
    text = json.dumps([build(*c) for c in CASES], ensure_ascii=False, indent=2) + "\n"
sys.stdout.buffer.write(text.encode("utf-8"))
