# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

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
