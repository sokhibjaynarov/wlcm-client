# Changelog

All notable changes to this project are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/); versions follow [SemVer](https://semver.org/).
Before `1.0.0` the API may change between minor versions.

## [0.1.0] - 2026-12-17

First release. Request signing, partner, orders, checkout, subscription create/get/cancel and webhook management
were verified against the WLCM sandbox by the library's own sandbox suite (`tests/Wlcm.Client.SandboxTests`). See the
coverage table in the README for what is docs-only.

### Added

- `Wlcm.Client`: HMAC-SHA256 request signing, `IWlcmClient` with Partner, Orders, Checkout, Subscriptions, Webhooks,
  Fiscalization and Split, `UzsAmount`, `IWlcmClientFactory` for per-tenant credentials, `WlcmOnboardingClient`,
  `WlcmWebhookParser` and `WlcmWebhookSecret`.
- `Wlcm.Client.AspNetCore`: `MapWlcmWebhook<THandler>` and `IWlcmWebhookHandler`.
- `samples/Wlcm.Example`, `tools/onboard.cs` (onboarding) and opt-in sandbox tests.
- CI (build, unit tests and pack on pull requests and on `main`) and a nuget.org publish workflow (Trusted
  Publishing, on a version tag such as `v0.1.0` whose commit is on `main`).

### Guarantees

- A write is sent once: a retry handler above the client cannot send a `POST`, `PATCH` or `DELETE` a second time, and
  a write without a body carries an empty content, so the HTTP stack does not resend it when a pooled connection
  drops. The named `"Wlcm"` client does not follow redirects (`SocketsHttpHandler` and `HttpClientHandler`).
- Every failure of a call is a `WlcmApiException`, also an exception thrown by a handler the application added
  (resilience timeout, open circuit); `OutcomeUnknown` says when a write may have been applied.
- A 2xx answer without a field the result depends on (`status` of a charge, `order_id`, `checkout_url`, ...) is
  `invalid_response`, never a result with default values.
- Configuration is checked on start: environment by name only, `Timeout` as `hours:minutes:seconds` up to 10 minutes,
  `BaseAddress` an `https` root, key and secret trimmed and printable ASCII.
- `UzsAmount` has a JSON form of its own (`{"tiyin":N}`) outside WLCM's wire models.
- Webhooks: a body with `order_id` and `state` is a payment event; any other body with a dotted `event` name is
  verified with the subscription signature, so an event type the package does not know is still delivered; a payment
  event without a payment id (`payment_id: null`) is delivered with `PaymentId == null`; an unregistered handler
  fails on start.
- Onboarding: once the answer carries `api_key` and `api_secret`, the credentials are returned whatever the rest of
  the answer looks like (`WlcmOnboardingResult.Id` is `null` when WLCM sends no readable id). The token works once.

### Not included

- Anything that takes raw card data (checkout with `card`, subscription card binding): WLCM requires card entry
  in its web view. Added once WLCM documents that flow.
- Split and fiscal endpoints are marked `[Experimental("WLCM0001")]`: their money units are unconfirmed.
