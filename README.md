# ARGUS

[![CI Build & Test](https://github.com/anandh-kanaparthy/ARGUS/actions/workflows/ci.yml/badge.svg?branch=master)](https://github.com/anandh-kanaparthy/ARGUS/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)
[![.NET 8.0](https://img.shields.io/badge/.NET-8.0%20LTS-purple.svg)](https://dotnet.microsoft.com/)

**Third-Party API Dependency Intelligence for .NET**

> *"Know which third-party API changes affect your actual codebase before they break your integrations."*

---

## The Problem

Modern .NET applications rely on external APIs and SDKs for payments, AI completions, messaging, and cloud storage. Upstream providers continuously deprecate parameters, retire legacy SDKs, and introduce breaking changes. Standard dependency tools report package versions, leaving engineers to manually check changelogs and grep source files to determine whether a breaking change actually affects their code.

## The ARGUS Solution

ARGUS connects **upstream provider change intelligence** with **static Roslyn AST analysis** of your C# source code. Running `argus scan ./samples/PaymentApplication` produces traceable, confidence-ranked findings:

```text
[STRONG EVIDENCE] [HIGH] STRIPE-2024-001 - STRIPE: PaymentMethodTypes manual array is deprecated in favor of automatic payment methods and new Stripe.net v44 contract requirements.
Location:    PaymentService.cs:20
Provider:    STRIPE (Package: Stripe.net)
Finding:     PaymentMethodTypes manual array is deprecated in favor of automatic payment methods and new Stripe.net v44 contract requirements.
Evidence:    Installed dependency version '43.0.0' falls within affected range '< 44.0.0', and source code usage was directly located at PaymentService.cs:20.
Action:      Migrate PaymentIntentCreateOptions to AutomaticPaymentMethods = new PaymentIntentAutomaticPaymentMethodsOptions { Enabled = true }.
Source:      https://docs.stripe.com/upgrades#2024-04-10
```

---

## Key Capabilities

- **Deep Dependency Discovery**: Parses `.sln`, `.csproj`, `Directory.Packages.props` (Central Package Management), and `obj/project.assets.json` to distinguish direct vs. transitive dependencies and requested vs. resolved versions.
- **Roslyn AST Source Intelligence**: Uses `Microsoft.CodeAnalysis.CSharp` syntax trees to locate SDK instantiations, method invocations, object initializers, property assignments, DI container registrations, and `HttpClient` endpoint strings with 1-based line/column positions.
- **Inter-Procedural Call Chaining**: Traces multi-hop delegations across classes (up to 4 hops, e.g., controller -> service -> gateway -> provider SDK) and constructor/primary-constructor injection.
- **Verified Upstream Change Registry**: Evaluates NuGet SemVer ranges (`VersionRangeMatcher`) against curated, source-cited provider changes (`registry/changes/*.json` and built-in verified rules). Candidate changes discovered during sync require explicit human verification (`argus registry verify`) before promotion.
- **5-Level Confidence Model**:
  - `Level 0 - Dependency Detected`: Package is installed; no provider source usage detected.
  - `Level 1 - Provider Usage Detected`: Provider SDK types are used; specific affected symbol was not observed in static call paths.
  - `Level 2 - Potentially Affected Usage`: Affected symbol/DI registration observed, but resolved version could not be confirmed from lock/assets files.
  - `Level 3 - Strong Compatibility Evidence`: Verified resolved version falls in the affected range AND exact source usage or traced call chain invokes the affected symbol/field/endpoint.
  - `Level 4 - Reproduced Incompatibility`: Reserved for controlled runtime harness verification.
- **CI/CD & Reporting Outputs**: Terminal report, structured JSON, OASIS SARIF 2.1.0 ([SarifReportFormatter](src/ContractGuard.Engine/Reporting/SarifReportFormatter.cs)), GitHub PR Markdown summaries, and workflow annotations via [action.yml](action.yml).
- **100% Local-First Execution**: Analyzes source files locally in-process; never uploads source code, secrets, or environment variables.

---

## Verified Provider Support

| Provider | Supported Packages | Analyzed Capabilities |
|---|---|---|
| **Stripe** | `Stripe.net` | `PaymentIntentService`, `PaymentIntentCreateOptions`, `ChargeService`, `CustomerService`, `SubscriptionService`, direct HTTP |
| **OpenAI** | `OpenAI`, `Azure.AI.OpenAI` | `OpenAIClient`, `ChatClient`, `EmbeddingClient`, `AudioClient`, `AssistantClient`, `AzureOpenAIClient`, direct HTTP |
| **Twilio** | `Twilio` | `MessageResource`, `CallResource`, `TwilioClient`, direct HTTP |
| **Amazon Web Services (AWS)** | `AWSSDK.Core`, `AWSSDK.S3` | `AmazonS3Client`, `IAmazonS3`, `AmazonS3Config` (`ForcePathStyle`), `PutObjectRequest`, `GetObjectRequest` |
| **Microsoft Azure** | `Azure.Storage.Blobs`, `Microsoft.Azure.Storage.Blob`, `WindowsAzure.Storage` | `BlobServiceClient`, `BlobClient`, `CloudBlockBlob`, `CloudBlobContainer`, legacy v11 migration |

*(See [docs/provider-intelligence.md](docs/provider-intelligence.md) for registry feed sync and validation details.)*

---

## Prerequisites & Quickstart

### Prerequisites
- [.NET 8.0 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) or higher.

### Build & Run from Source
```powershell
git clone https://github.com/anandh-kanaparthy/ARGUS.git
cd ARGUS
dotnet restore ContractGuard.sln
dotnet build ContractGuard.sln -c Release
```

### Install Locally as a Global .NET Tool
`Argus.Cli` is configured with `<PackAsTool>true</PackAsTool>` and is not published on NuGet.org. You can pack and install it locally from source:

```powershell
dotnet pack src/ContractGuard.Cli/ContractGuard.Cli.csproj -c Release
dotnet tool install --global --add-source ./artifacts/packages Argus.Cli
```

### Running Scans
```powershell
# Scan the included sample application (terminal report)
dotnet run --project src/ContractGuard.Cli -- scan ./samples/PaymentApplication

# Export JSON or SARIF v2.1.0
dotnet run --project src/ContractGuard.Cli -- scan ./samples/PaymentApplication --format json --output report.json
dotnet run --project src/ContractGuard.Cli -- scan ./samples/PaymentApplication --sarif argus-results.sarif --fail-on-risk

# Validate upstream registry files
dotnet run --project src/ContractGuard.Cli -- registry validate ./registry/changes
```

### Registry Intelligence Commands
```powershell
dotnet run --project src/ContractGuard.Cli -- registry sources
dotnet run --project src/ContractGuard.Cli -- registry sync --dry-run
dotnet run --project src/ContractGuard.Cli -- registry status
dotnet run --project src/ContractGuard.Cli -- registry inspect STRIPE-2024-001
```

---

## GitHub Action & SARIF Integration

ARGUS includes a composite GitHub Action ([action.yml](action.yml)) and workflow ([.github/workflows/argus-scan.yml](.github/workflows/argus-scan.yml)) that run on `master`, export OASIS SARIF 2.1.0 logs for GitHub Code Scanning, emit PR annotations, and write a Markdown summary to `$GITHUB_STEP_SUMMARY`. See [docs/github-action.md](docs/github-action.md).

---

## Licensing & Entitlement Foundation

ARGUS includes an offline-capable licensing engine (`LicenseService`, `EntitlementGate`, `UsageMeter`) supporting HMAC-SHA256 signed license tokens, 7-day grace periods, and monthly scan quota tracking (`~/.argus/usage.json`). All CLI scan and reporting features run freely without a license in Community mode; there is no external billing backend. See [docs/commercial-licensing.md](docs/commercial-licensing.md).

---

## Architecture

```text
ARGUS CLI (ContractGuard.Cli)
  ├── ProjectDiscoveryService (.sln, .csproj, multi-targeting)
  ├── NuGetDependencyScanner (project.assets.json, Directory.Packages.props, direct/transitive)
  ├── RoslynSourceAnalyzer (AST usages, DI registrations, 4-hop call chains, HTTP endpoints)
  ├── ChangeRegistry & AutonomousIntelligenceEngine (verified changes, SemVer ranges, candidate review)
  ├── ImpactCorrelationEngine (version applicability + symbol matching + 5-level confidence)
  └── Reporting (Terminal, JSON, OASIS SARIF 2.1.0, GitHub PR Summary)
```

---

## Automated Testing

Run the full xUnit suite (114 tests covering project discovery, dependency resolution, Roslyn AST & inter-procedural call chains, version range matching, false-positive controls, accuracy benchmarks, SARIF formatting, intelligence sync/validation, and licensing):

```powershell
dotnet test ContractGuard.sln -c Release
```

---

## Security & Privacy

- 100% local execution using in-process Microsoft Roslyn.
- Does not read `.env` files, secrets, or connection strings, and skips symlinks outside the scan root.
- See [SECURITY.md](SECURITY.md) for vulnerability reporting via GitHub Security Advisories.

---

## Limitations & Roadmap

- **Current Limitations**:
  - Roslyn analysis uses syntax-tree heuristics and known type/namespace dictionaries rather than full MSBuild semantic compilation, so dynamic reflection or deeply aliased custom wrappers may produce `Level 1` observations instead of `Level 3` matches.
  - Built-in verified provider intelligence currently covers 5 providers (Stripe, OpenAI, Twilio, AWS S3, Azure Storage Blobs).
  - `Argus.Cli` is packaged locally from source and not yet published to NuGet.org.
- **Roadmap**:
  - Expand verified change definitions for additional .NET cloud/auth/messaging SDKs.
  - Add optional semantic compilation mode when full solution restore metadata is available.
  - Publish `Argus.Cli` to NuGet.org and tag versioned GitHub releases.

---

## Contributing & License

Contributions are welcome — see [CONTRIBUTING.md](CONTRIBUTING.md).  
ARGUS is released under the [MIT License](LICENSE).
