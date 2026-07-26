# Changelog

All notable changes to **UcashPay (.NET)** are documented here.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [0.1.0] - 2026-07-24

First release. A zero-dependency .NET (C#) client for U.CASH Pay, targeting
.NET 6+. Non-custodial.

- `CreateCheckout` creates a hosted crypto + card checkout, idempotent per
  `externalReference`.
- `VerifyWebhook` verifies an `X-Webhook-Signature` (`t=..,v1=..`) settlement
  webhook: HMAC-SHA256 over `t.rawBody`, a 300-second replay window, and a
  constant-time comparison.
- Constructor base-URL normalization trims trailing slashes and strips an
  `/admin|ajax|api.php` entry-point suffix.

[0.1.0]: https://github.com/UdotCASH/ucashpay-dotnet/releases/tag/v0.1.0
