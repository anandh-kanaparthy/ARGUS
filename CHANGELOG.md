# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [1.3.1] - 2026-12-01

### Fixed
- **Impact Correlation Precision**: Prevented bare `ObjectCreation` symbol evidence (e.g. `PaymentIntentService` without invoking affected methods) from matching `Type.Method` changes as `Level3StrongCompatibilityEvidence` in `ImpactCorrelationEngine`.
- **Registry Verification & Loading**: Updated `ChangeRegistry` to merge verified local `registry/changes/*.json` entries while strictly excluding unverified records, and added SemVer range + `Verified` status checks to `ValidateRegistry`.
- **Dependency Scanner Consistency**: Removed unimplemented `SendGrid` placeholder mapping in `NuGetDependencyScanner` so provider resolution matches verified analyzers and registry adapters.
- **CI & Repository Metadata**: Updated `.github/workflows/ci.yml` and `.github/workflows/argus-scan.yml` to trigger on the `master` branch, and corrected repository URLs, SARIF `informationUri`, `SECURITY.md`, and `README.md` to reference `anandh-kanaparthy/ARGUS` accurately.

## [1.3.0] - 2026-12-01

### Added
- **Commercial Licensing Foundation**: Added `LicensingModel.cs` (`PlanTier`, `FeatureEntitlement`, `LicenseToken`, `LicenseValidationResult`, `UsageReport`, `EntitlementException`) and `LicenseService` for offline Base64/HMAC-SHA256 license token generation, constant-time cryptographic verification, and 7-day expiration grace periods.
- **Entitlement Gate & Usage Metering**: Added `EntitlementGate` for feature-tier authorization with actionable upgrade guidance, and `UsageMeter` (`IDisposable`) for thread-safe monthly scan quota persistence (`~/.argus/usage.json`) with automatic monthly rollover.
- **Commercial CLI Commands**: Added `argus account status`, `argus account login <token>`, `argus account logout`, `argus usage`, and `argus plan`, plus non-fatal scan usage tracking in `argus scan`.
- **Roslyn Analyzer Enhancements**: Added detection for target-typed implicit object creation (`new()`) and standalone property assignments (`config.ForcePathStyle = true`) in `RoslynSourceAnalyzer`.
- **Real-World Intelligence Accuracy Benchmark**: Added `IntelligenceAccuracyBenchmarkTests` (8 scenarios) validating Precision = 1.0, Recall = 1.0, Specificity = 1.0, and F1 = 1.0 across Stripe, AWS S3, Azure Storage, and standard-library baselines.
- **Commercial Licensing Test Suite**: Added 31 automated tests (`LicenseServiceTests`: 12, `EntitlementGateTests`: 12, `UsageMeterTests`: 7), expanding the suite from 73 to 112 passing tests.
- **Documentation**: Added `docs/commercial-licensing.md` and updated `README.md` with commercial tier and CLI details.

### Fixed
- **Unresolved Version Correlation**: Updated `ImpactCorrelationEngine` so floating/unparsed `RequestedVersion` values (e.g., `*`) with `ResolvedVersion == null` evaluate as version-applicable with uncertainty (`Level2PotentiallyAffectedUsage`) rather than being silently skipped.

## [1.2.0] - 2026-11-09

### Added
- **Autonomous Provider Intelligence Engine**: Ingestion pipeline for continuous discovery, evidence capture, normalization, and verification of upstream API deprecations and breaking changes.
- **Provider Source Adapters**: 5 modular source adapters for Stripe (`StripeSourceAdapter`), OpenAI (`OpenAiSourceAdapter`), Twilio (`TwilioSourceAdapter`), AWS (`AwsSourceAdapter`), and Azure (`AzureSourceAdapter`).
- **Semantic Classification Engine**: `ChangeClassifier` for structured classification of 12 change categories and automatic extraction of SemVer ranges and symbols.
- **Evidence Verification & Whitelisting**: `ChangeValidator` enforcing authoritative domain checks, valid NuGet SemVer ranges, and symbol resolution.
- **Idempotency & Content Hashing**: SHA256 tracking and state caching in `registry/sources.json` to eliminate redundant network traffic and duplicate candidate creation.
- **Candidate Management & Human-in-the-Loop Review**: `CandidateManager` supporting candidate inspection, rejection, and atomic promotion from `registry/candidates/` to production intelligence `registry/changes/`.
- **CLI Intelligence Commands**: Added `argus registry sources`, `argus registry sync [--dry-run]`, `argus registry status`, `argus registry inspect <id>`, and `argus registry verify <id>`.
- **Expanded Test Suite**: Added 29 new tests across classification, validation, offline fixture sync, and end-to-end impact correlation, reaching 73 total passing tests in <1 second.

## [1.1.0] - 2026-11-09

### Added
- **Inter-Procedural Call Chaining**: Multi-hop static call chain resolution across classes and project files (e.g., `CheckoutController.CheckoutAsync -> OrderService.ProcessOrderAsync -> PaymentGateway.AuthorizeAsync -> PaymentIntentService.CreateAsync`).
- **Dependency Injection (DI) Analysis**: Detection of service container registrations (`AddScoped`, `AddSingleton`, `AddTransient`, `AddHttpClient`, `AddAWSService`, `AddAzureClients`) with `EvidenceKind.DependencyInjectionRegistration`.
- **Constructor Injection & Parameter Tracking**: Accurate receiver resolution across constructor-injected fields, parameters, and primary constructors (C# 12).
- **Cloud SDK Coverage Expansion**: Added verified upstream provider coverage for Amazon Web Services (`AWSSDK.Core`, `AWSSDK.S3` - S3 Path-Style addressing deprecation) and Microsoft Azure (`Azure.Storage.Blobs`, `Microsoft.Azure.Storage.Blob` - legacy v11 breaking retirement).
- **OASIS SARIF 2.1.0 Reporting**: Added standard SARIF v2.1.0 report formatter (`SarifReportFormatter`) for seamless GitHub Advanced Security and CodeQL integration.
- **Pull Request Intelligence**: Added actionable PR Markdown summaries (`PrSummaryFormatter`) with high-confidence call chain links and collapsible observational notes.
- **Official ARGUS GitHub Action**: Production-ready composite action (`action.yml`) and reference PR workflow (`.github/workflows/argus-scan.yml`).
- **Automated Test Suite Expansion**: Expanded xUnit test suite from 27 to 44 automated tests with zero warnings and 100% pass rate in <600 ms.

## [1.0.0] - 2026-11-09

### Added
- **ARGUS Brand Identity**: Officially established brand name ARGUS with executable tool command `argus`.
- **Global .NET Tool Packaging**: Package configuration for `Argus.Cli` (.NET tool) with isolated execution support.
- **Foundational CLI**: Implemented `argus` CLI with `scan`, `providers`, `registry validate`, `version`, and `help` commands.
- **Project Discovery**: Automatic safe discovery of `.sln`, `.csproj`, and nested multi-project directories with target framework and reference extraction.
- **NuGet Dependency Scanner**: Deep dependency scanner supporting `project.assets.json`, direct vs. transitive classification, requested vs. resolved version extraction, and Central Package Management (`Directory.Packages.props`).
- **Roslyn AST Source Analyzer**: Source-code intelligence powered by `Microsoft.CodeAnalysis.CSharp`, identifying provider SDK instantiations, method invocations, object initializers, and HTTP client endpoint configurations with 1-based line numbers.
- **Provider Adapters**: Initial coverage for Stripe (`Stripe.net`), OpenAI (`OpenAI`, `Azure.AI.OpenAI`), and Twilio (`Twilio`).
- **Upstream Change Registry**: Curated JSON schema and validator for provider breaking changes and deprecations with official source citations.
- **Impact Correlation Engine**: Multi-dimensional correlation engine with 5 explicit confidence levels (Levels 0 to 4) and false-positive prevention.
- **Reporting Engine**: Comprehensive Terminal reporter with ANSI hierarchy and structured JSON output reporter.
- **Automated Tests**: 27 unit and end-to-end integration tests covering discovery, scanning, Roslyn analysis, registry validation, and impact matching.
