# ARGUS Commercial Licensing & Entitlement Architecture

ARGUS includes an **offline-capable licensing and entitlement foundation** with **100% local-first privacy**. Source code, dependencies, and scan telemetry never leave the developer workstation or CI runner.

> **Scope Note**: This repository implements the cryptographic token format, `EntitlementGate`, and `UsageMeter` CLI infrastructure as an offline architecture foundation. There is no external payment portal, SaaS subscription backend, or automated CLI enforcement blocking Community users from scanning or exporting reports in the open-source CLI.

---

## 1. Plan Tiers & Feature Entitlements

ARGUS defines four commercial tiers (`PlanTier` in `ContractGuard.Core.Models`):

| Tier | Target Audience | Monthly Scan Quota | Included Capabilities (`FeatureEntitlement`) |
|---|---|---|---|
| **Community** (Free) | Individual developers & evaluation | 50 scans/month (default CLI limit) | `BasicScan` (basic dependency scan and terminal/JSON reports) |
| **Professional** | Active engineering teams & CI/CD | Defined by license token (`MaxMonthlyScans`) | Everything in Community + `CallChainingAnalysis`, `DependencyInjectionResolution`, `SarifExport`, `PrSummary`, `RegistrySync` |
| **Business** | Growing software organizations | Defined by license token (`MaxMonthlyScans`) | Everything in Professional + `CandidateManagement`, `MultiRepoMonitoring` |
| **Enterprise** | Regulated & large-scale orgs | Unlimited (`UnlimitedScans` / `int.MaxValue`) | Everything in Business + `CustomRegistry`, `UnlimitedScans` |

---

## 2. Cryptographic License Token Format

Licenses are distributed as Base64-encoded JSON payloads (`LicenseToken`) signed using **HMAC-SHA256** and verified in constant time (`CryptographicOperations.FixedTimeEquals`) by `LicenseService`:

- **Token Storage**: `~/.argus/license.token` (falls back to `.argus/license.token` in the current directory if user profile is unavailable).
- **Signed Payload Fields**: `LicenseId`, `CustomerEmail`, `OrganizationName`, `Plan`, `ExpiresAtUtc` (Unix seconds), `MaxMonthlyScans`, and sorted `AllowedFeatures`.
- **Founder Key Override**: Defaults to a built-in development verification key (`DefaultFounderKey`) for local testing/demonstration, overridable via the `ARGUS_FOUNDER_KEY` environment variable. Production token issuance must set `ARGUS_FOUNDER_KEY` (or migrate to asymmetric Ed25519/RSA verification) rather than relying on the built-in development key.
- **Tamper & Expiration Handling**:
  - Modified tokens fail signature validation with `LicenseStatus.Tampered` and fall back to `PlanTier.Community` capabilities.
  - Expired tokens enter a **7-day grace period** (`LicenseStatus.GracePeriod`), preserving entitlements with renewal warnings before reverting to `LicenseStatus.Expired` (`PlanTier.Community`).

---

## 3. Entitlement Gate & Usage Metering

- **Entitlement Enforcement (`EntitlementGate`)**: Central authorization boundary (`IsAllowed`, `Require`, `GetUpgradeAdvice`). Checks active `LicenseValidationResult`, gracefully allows `BasicScan` for Community, preserves entitlements during `GracePeriod`, and throws `EntitlementException` with documentation references when an unauthorized feature is required.
- **Monthly Quota Metering (`UsageMeter`)**: Thread-safe (`SemaphoreSlim`) monthly scan counter persisted locally to `~/.argus/usage.json`. Tracks `PeriodYearMonth` (`yyyy-MM`), `ScansCount`, and `LastScanUtc`, automatically resets on calendar month rollover, and treats `PlanTier.Enterprise` or `MaxMonthlyScans <= 0` as unlimited.

---

## 4. Commercial CLI Commands

```powershell
# Inspect current license status, active plan, entitlements, and monthly quota
argus account status

# Activate a signed license token
argus account login <token>

# Remove installed license token and revert to Community plan
argus account logout

# Display current monthly scan usage and reset date
argus usage

# Compare Community, Professional, Business, and Enterprise plans
argus plan
```
