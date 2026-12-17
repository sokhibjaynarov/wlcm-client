# Wlcm.Client

.NET client for the [WLCM](https://wlcm.uz) payment API: orders, hosted checkout, subscriptions, webhooks,
split and fiscalization.

> **Unofficial library, not affiliated with WLCM.** It follows the public documentation at docs.wlcm.uz. Request
> signing, partner, orders, checkout, subscription create/get/cancel and webhook management were verified against the
> WLCM sandbox by the library's own sandbox suite (`tests/Wlcm.Client.SandboxTests`); see "Coverage" for the rest.
> "WLCM" is the name of the service this library talks to.

Packages (target `net10.0`):

- `Wlcm.Client`: the API client, webhook parser and onboarding client.
- `Wlcm.Client.AspNetCore`: `MapWlcmWebhook<THandler>`, a minimal API endpoint that verifies and dispatches webhooks.

Version `0.1.0`: the API may change before `1.0.0`.

## Install

The repository is private for now, so the packages are on GitHub Packages. nuget.org will follow; then the source
below is no longer needed.

```bash
dotnet nuget add source https://nuget.pkg.github.com/sokhibjaynarov/index.json -n github -u <user> -p <PAT with read:packages>
dotnet add package Wlcm.Client --version 0.1.0
dotnet add package Wlcm.Client.AspNetCore --version 0.1.0
```

## Quick start

```csharp
using Wlcm;
using Wlcm.AspNetCore;
using Wlcm.Orders;

var builder = WebApplication.CreateBuilder(args);

// Section "Wlcm": Environment (Sandbox | Production), ApiKey, ApiSecret, optional BaseAddress and Timeout.
// Keys come from user-secrets or environment variables, never from source control.
builder.Services.AddWlcm(builder.Configuration.GetSection("Wlcm"));
builder.Services.AddScoped<MyWebhookHandler>();

var app = builder.Build();

// Writes get no request-abort token: a cancelled write has an unknown outcome (see "Errors and idempotency").
app.MapPost("/pay", async (IWlcmClient wlcm) =>
{
    var returnUrl = new Uri("https://example.com/paid");
    var order = await wlcm.Orders.CreateAsync(
        new CreateOrderRequest("inv-42", UzsAmount.FromSom(99_000), returnUrl, "Subscription, December"));
    var link = await wlcm.Orders.GenerateLinkAsync(order.OrderId, WlcmProvider.Click, returnUrl);
    return Results.Redirect(link.CheckoutUrl.ToString());
});

// The secret_key you gave WLCM when creating the webhook (wlcm.Webhooks.CreateAsync).
app.MapWlcmWebhook<MyWebhookHandler>("/webhooks/wlcm", builder.Configuration["Wlcm:WebhookSecret"]!);

app.Run();
```

`IWlcmClient` exposes `Partner`, `Orders`, `Checkout`, `Subscriptions`, `Webhooks`, and the experimental
`Fiscalization` and `Split`. Endpoints mirror the WLCM documentation one to one; there are no high-level "flow"
methods. `AddWlcm` returns an `IHttpClientBuilder` for a proxy or a custom primary handler (for example to leave
through a whitelisted server: WLCM production requires a static IPv4 address, otherwise `403 ip_not_allowed`).

Several merchants in one process: `IWlcmClientFactory.Create(new WlcmCredentials(apiKey, apiSecret))`.
Rotating a key: `AddWlcm(IConfiguration)` rebuilds the options when the configuration reloads (for example a JSON
file with `reloadOnChange`) and the client reads them on every request, so the new key applies to the next request
without a restart. `AddWlcm(Action<WlcmOptions>)` sets the options once and does not observe reloads: to rotate keys,
use the `IConfiguration` overload or `IWlcmClientFactory`.

## Amounts

`UzsAmount` is a readonly struct that holds whole tiyin (1 so'm = 100 tiyin); no floating point. Build it with
`UzsAmount.FromSom(99_000)` or `UzsAmount.FromTiyin(9_900_000)`. The public API takes and returns only `UzsAmount`;
the package converts to the unit each WLCM field uses:

| Field | Unit on the wire | Status |
|---|---|---|
| Order create `amount` (request and response) | tiyin | docs; create response checked in sandbox |
| Checkout `amount` | tiyin | docs |
| Order status `amount` | so'm (JSON number) | sandbox-verified (50000 tiyin order reads back as `500.0`) |
| Subscription `amount` | so'm, **whole so'm only** | docs |
| Payment webhook `amount` | so'm, string | docs |
| Subscription webhook `amount` | unconfirmed | `[Experimental("WLCM0001")]` |
| Split amounts, fiscal `price` / `discount` / `voucher` | unconfirmed | `[Experimental("WLCM0001")]` |

- WLCM silently rounds a fractional so'm amount **up** on subscriptions, so the package throws `ArgumentException`
  when a subscription amount has a tiyin part.
- So'm values in responses may arrive as a JSON number or a numeric string; both are accepted.
- Experimental members fail the build until you suppress `WLCM0001` on purpose
  (`<NoWarn>$(NoWarn);WLCM0001</NoWarn>`). The marker is removed once WLCM or the sandbox confirms the unit.

## Errors and idempotency

A failed call throws `WlcmApiException` (`StatusCode`, `ErrorCode`, `RetryAfter`, `OutcomeUnknown`, method and path
without the query). Request bodies and headers never appear in its message. `OutcomeUnknown` is `true` when a write
may have reached WLCM: timeout, network error, a 5xx on a POST, or a 2xx whose body could not be read.

A cancelled `CancellationToken` throws `OperationCanceledException`, not `WlcmApiException`. On a write
(`Orders.CreateAsync`, `Checkout.CreateAsync`, `Subscriptions.ActivateAsync`, `Subscriptions.ChargeAsync`, cancel,
refund) it means the outcome is unknown, exactly like `OutcomeUnknown`: the request may already have reached WLCM.
Do not pass an HTTP request-abort token (`HttpContext.RequestAborted`, or a minimal API `CancellationToken`
parameter) to money-moving calls: a payer who closes the tab would leave you not knowing whether the card was
charged. The `HttpClient` timeout (`WlcmOptions.Timeout`) still bounds every call.

**The package never retries a request.** WLCM has no idempotency header. What is safe depends on the method:

| Method | After a failure or `OutcomeUnknown` |
|---|---|
| any `GET` (`Orders.GetStatusAsync`, `Subscriptions.GetAsync`, ...) | Safe to retry. |
| `Orders.CreateAsync` | No money moves (the order is unpaid). `external_id` is unique per partner, even after the order is cancelled: a repeat answers `409 conflict` and does not return the existing order. There is no lookup by `external_id`. After `OutcomeUnknown` (or a cancelled call), a `409` on a retry with the same id means the earlier order exists, but its id cannot be retrieved and it cannot be paid through this flow; it is harmless (unpaid). Create a new order with a new id derived from yours (for example `inv-42-r1`). |
| `Checkout.CreateAsync` | Do not retry. Check the order status or wait for the webhook first. |
| `Subscriptions.ActivateAsync` | Do not retry. It charges the first payment; check `Subscriptions.GetAsync` or the webhook. |
| `Subscriptions.ChargeAsync` | A 2xx answer is not always a success. `charge.Succeeded`: paid. `charge.IsDeclined`: declined (for example `insufficient_funds`); retry later with a **new** `ExternalOrderId`. Neither (`pending` or an unknown status): the outcome is not final; wait for the webhook or `Subscriptions.GetAsync` and never retry with a new id meanwhile. The **same** `ExternalOrderId` never re-attempts a charge: WLCM returns the earlier payment, even a failed one, so it is the safe retry after `OutcomeUnknown` or a cancelled call. A **new** id is a new charge: use one only once the earlier payment's final status is known. |
| other writes (`Cancel`, `Refund`, webhook management) | Check the resulting state with a `GET` before repeating. |

If you add a resilience handler (`Microsoft.Extensions.Http.Resilience`), exclude unsafe methods:

```csharp
builder.Services.AddWlcm(builder.Configuration.GetSection("Wlcm"))
    .AddStandardResilienceHandler(o => o.Retry.DisableForUnsafeHttpMethods());
```

## Webhooks

`MapWlcmWebhook<THandler>(pattern, secretKey, options?)` reads the raw body, verifies the signature, then calls
`IWlcmWebhookHandler.HandlePaymentAsync` or `HandleSubscriptionAsync`. A second overload takes a
`Func<IServiceProvider, string>` that returns the secret on every request (rotation without restart).

| Answer | When |
|---|---|
| `200` | the handler returned normally |
| `400` | the body is not a JSON object (checked before the signature) |
| `401` | signature missing or wrong, or the event is older than `MaxAge` (WLCM does not retry) |
| `413` | body above 64 KB |
| `500` | a verified event whose signed fields cannot be read (`InvalidPayload`, logged at Error), or the handler threw (WLCM retries both) |

```csharp
public sealed class MyWebhookHandler(IWlcmClient wlcm, IMyOrders orders) : IWlcmWebhookHandler
{
    public async Task HandlePaymentAsync(WlcmPaymentEvent e, CancellationToken ct)
    {
        var dedupeKey = $"{e.PaymentId}:{(int)e.State}";
        if (await orders.IsHandledAsync(dedupeKey, ct)) return;   // a repeat of an event already handled

        // amount, status and provider are not signed: confirm with WLCM before granting value.
        var info = await wlcm.Orders.GetStatusAsync(e.OrderId, ct);
        if (info.IsPaid)
        {
            // Fulfil and record the dedupe key in ONE transaction (unique index on the key). If anything above
            // throws, nothing is recorded: the endpoint answers 500 and WLCM's retry runs this again.
            await orders.FulfilAndRecordAsync(e.OrderId, dedupeKey, ct);
        }
    }

    public Task HandleSubscriptionAsync(WlcmSubscriptionEvent e, CancellationToken ct) => Task.CompletedTask;
}
```

Facts to design around:

- **Signature**: a `signature` field in the body (HMAC-SHA256 of the webhook `secret_key`), not a header. Only
  `order_id`, `payment_id`, `state`, `timestamp` (payment) and `external_order_id`, `event`, `timestamp`
  (subscription) are signed.
- **Unsigned fields**: `amount`, `status`, `card_id`, `external_id`, `provider` can be altered in transit without
  breaking the signature. Before granting value, verify with `Orders.GetStatusAsync` (payments) or
  `Subscriptions.GetAsync` (subscriptions). A missing or unreadable unsigned field is `null` on the event
  (`WlcmPaymentEvent.Amount`, `WlcmSubscriptionEvent.SubscriptionId`, ...); the event is still delivered.
- **Duplicates**: events repeat. Dedupe payments on `payment_id` + `state`, subscriptions on
  `subscription_id` + `event` + `payment_id`.
- **Unknown subscription events**: ignore a `subscription.*` event type you do not know; do not fail on it.
- **Retries**: WLCM resends payment webhooks after 60, 120, 240, 480 and 960 s (about 31 minutes in total). The
  timestamp freshness check is off by default. An event older than `WlcmWebhookParseOptions.MaxAge` is answered
  `401`, which WLCM does not retry, so a short limit loses genuine retries: keep it off (`null`) or set at least one
  hour. A zero or negative value throws `ArgumentOutOfRangeException`.
- Verification without ASP.NET Core: `WlcmWebhookParser.Parse(body, secretKey)` returns a `WlcmPaymentEvent` or a
  `WlcmSubscriptionEvent`. `WlcmWebhookSecret.Generate()` makes a random 32-byte hex secret for
  `wlcm.Webhooks.CreateAsync(url, secret)`.

## Request signing

Every request carries `X-API-Key`, `X-Timestamp` (Unix ms) and `X-Signature`: hex HMAC-SHA256, keyed with the raw
`api_secret`, over `METHOD`, canonical path (path plus the **sorted** query), timestamp and the hex SHA-256 of the body,
separated by an LF character. Checked against the sandbox. The clock comes from `TimeProvider`; WLCM rejects
timestamps more than 300 s off, so keep the server clock in sync.

## Privacy

- API key, secret, webhook `secret_key`, onboarding token, request and response bodies and query strings never reach
  logs, exception messages or `ToString()`. Settings classes hide the secret; models with sensitive fields override
  `PrintMembers`.
- The package logs method, path without query, status and duration through `LoggerMessage`.
- `AddWlcm` calls `RemoveAllLoggers()` on the named `"Wlcm"` client, because the default `HttpClient` logging writes
  the full URI. If you add your own logging handler to that client, keep query strings out of it.

## Card data

Not supported by design. WLCM requires card entry in its own web view (no back-to-back card collection), so the
package has no method that takes a card number, expiry or OTP. Checkout with `card` and card binding for subscriptions
are absent until WLCM documents the web view flow; they will be added then. Subscriptions you charge need a `cardId`
that WLCM already holds.

## Coverage

Source: `docs/sandbox-findings.md`. "Sandbox-verified" means the library's own sandbox suite
(`tests/Wlcm.Client.SandboxTests`) ran the flow against `apidev.wlcm.uz` through this package's signer and models, and
it passed. "Docs-only" means the code follows docs.wlcm.uz and is unit-tested, but no sandbox call has exercised it.

| Area | Status |
|---|---|
| Signing (LF separator, sorted query, `/api/v1/...` paths) | sandbox-verified |
| Special characters in the query (space, `+`, non-ASCII) | unit-tested against Python-generated vectors; not exercised on sandbox |
| Partner: `GET /api/v1/partners/me` | sandbox-verified |
| Orders: create, status, cancel, generate link (`click`, `payme`) | sandbox-verified (duplicate `external_id` gives `409 conflict`; status `amount` reads back in so'm) |
| Checkout (`click`, without card) | sandbox-verified (creates an order; the amount is sent in tiyin) |
| Payment providers list | sandbox-verified call and shape; the sandbox partner's list is empty (`[]`) while Click and Payme still work |
| Subscriptions: create, get, cancel | sandbox-verified |
| Subscriptions: activate, charge, refund, fiscal receipt | docs-only (need a card bound through WLCM) |
| Webhook management (create, list, update, delete, deliveries) | sandbox-verified |
| Webhook verification and parsing | unit-tested against vectors; docs-only on the wire |
| Fiscalization | experimental (`WLCM0001`), docs-only |
| Split | experimental (`WLCM0001`); sandbox answered `400` for a payment without an order |
| Onboarding | docs-only; the tool was not run against the API |
| Checkout with `card`, subscription card binding | not supported, see "Card data" |

The sandbox covers Payme, Click and card; Uzum and Paylov work only in production.

## Onboarding tool

`tools/onboard.cs` exchanges a one-time onboarding token for an API key and secret:

```bash
export WLCM_ONBOARDING_TOKEN=<token>      # or enter it at the hidden prompt
dotnet run tools/onboard.cs -- --environment sandbox --name "My Shop"
```

The token is never taken from argv (shell history). The key and secret are printed once: store them in a password
manager or `dotnet user-secrets`. Run it from a whitelisted IP address.

## Sample and manual check

`samples/Wlcm.Example` is a minimal API with `POST /orders`, subscription endpoints, `POST /webhooks/wlcm` and
`GET /webhooks/received`.

```bash
dotnet user-secrets set Wlcm:ApiKey <sandbox key> --project samples/Wlcm.Example
dotnet user-secrets set Wlcm:ApiSecret <sandbox secret> --project samples/Wlcm.Example
dotnet user-secrets set Wlcm:WebhookSecret <a secret you choose> --project samples/Wlcm.Example
dotnet run --project samples/Wlcm.Example          # http://localhost:5080
cloudflared tunnel --url http://localhost:5080     # public URL for the webhook
```

1. Register the webhook once: `wlcm.Webhooks.CreateAsync(new Uri("<tunnel>/webhooks/wlcm"), <same WebhookSecret>)`.
2. `POST /orders` with `{"externalId":"t-1","amountSom":1000,"provider":"click"}` and open the returned `checkoutUrl`
   (the sandbox Click page); pay.
3. `GET /webhooks/received` shows the verified event (kind, status, ids, time).

A subscription charge check waits for the card web view flow.

## Development

```bash
dotnet build Wlcm.slnx -c Release
dotnet test --project tests/Wlcm.Client.Tests -c Release
```

Sandbox tests (`tests/Wlcm.Client.SandboxTests`) run only when `WLCM_SANDBOX_API_KEY` and `WLCM_SANDBOX_API_SECRET`
are set; they are skipped otherwise and are never part of CI. The signing and webhook fixtures in `tests/fixtures`
are committed; `tools/vectors/make_vectors.py` regenerates them (Python is not needed to build or test).

## License

[MIT](LICENSE)
