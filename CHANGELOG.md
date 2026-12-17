# Changelog

All notable changes to this project are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/); versions follow [SemVer](https://semver.org/).
Before `1.0.0` the API may change between minor versions.

## [0.1.0] - 2026-12-17

First release. Request signing, paths and the order and checkout flows were verified against the WLCM sandbox with
a probe (`tools/probe.cs`); the library's own sandbox suite (`tests/Wlcm.Client.SandboxTests`) is pending and runs
before the `0.1.0` tag. See the coverage table in the README.

### Added

- `Wlcm.Client`: HMAC-SHA256 request signing, `IWlcmClient` with Partner, Orders, Checkout, Subscriptions, Webhooks,
  Fiscalization and Split, `UzsAmount`, `IWlcmClientFactory` for per-tenant credentials, `WlcmOnboardingClient`,
  `WlcmWebhookParser` and `WlcmWebhookSecret`.
- `Wlcm.Client.AspNetCore`: `MapWlcmWebhook<THandler>` and `IWlcmWebhookHandler`.
- `samples/Wlcm.Example`, `tools/onboard.cs` (onboarding) and opt-in sandbox tests.
- CI (build and unit tests on pull requests) and a GitHub Packages publish workflow.

### Not included

- Anything that takes raw card data (checkout with `card`, subscription card binding): WLCM requires card entry
  in its web view. Added once WLCM documents that flow.
- Split and fiscal endpoints are marked `[Experimental("WLCM0001")]`: their money units are unconfirmed.
