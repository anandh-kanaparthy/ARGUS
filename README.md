# ARGUS

[![CI Build & Test](https://github.com/argus-dev/argus/actions/workflows/ci.yml/badge.svg)](https://github.com/argus-dev/argus/actions)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)
[![.NET 8.0](https://img.shields.io/badge/.NET-8.0%20LTS-purple.svg)](https://dotnet.microsoft.com/)
[![NuGet Tool](https://img.shields.io/badge/dotnet%20tool-Argus.Cli-blue)](https://www.nuget.org/packages/Argus.Cli)

**Third-Party API Dependency Intelligence for .NET**

> *"Know which third-party API changes affect your actual codebase before they break your integrations."*

---

## The Problem

Modern software applications rely on external APIs and SDKs for mission-critical operations: payments, authentication, LLMs, messaging, and cloud services. 

API providers continuously evolve:
- Deprecating parameters and endpoints.
- Introducing breaking protocol and SDK changes.
- Changing authentication mechanisms and error structures.
- Retiring legacy API versions.

A conventional diff tool merely reports that a provider changed something upstream. Engineering teams are left spending hours manually reviewing changelogs, searching source files, and wondering: **"Does this change actually break our application?"**

## The ARGUS Solution

ARGUS acts as an **intelligence layer between upstream third-party API providers and the actual source code that depends on them**.

Rather than saying *"Provider X deprecated a parameter"*, ARGUS tells you:
```text
[STRONG EVIDENCE] [HIGH] STRIPE-2024-001 - STRIPE: PaymentMethodTypes manual array is deprecated in favor of automatic payment methods and new Stripe.net v44 contract requirements.
Location:    PaymentService.cs:20
Provider:    STRIPE (Package: Stripe.net)
Finding:     PaymentMethodTypes manual array is deprecated in favor of automatic payment methods and new Stripe.net v44 contract requirements.
Evidence:    Installed dependency version '43.0.0' falls within affected range '< 44.0.0', 
             and source code usage was directly located at PaymentService.cs:20.
Action:      Migrate PaymentIntentCreateOptions to AutomaticPaymentMethods = new PaymentIntentAutomaticPaymentMethodsOptions { Enabled = true }.
Source:      https://docs.stripe.com/upgrades#2024-04-10
```

---

## Key Capabilities

- **Deep Dependency Discovery**: Reads `.sln`, `.csproj`, `Directory.Packages.props` (Central Package Management), and `obj/project.assets.json`. Distinguishes direct from transitive dependencies and requested vs. resolved versions.
- **Roslyn AST Source Intelligence**: Uses Microsoft Roslyn syntax trees and semantic symbol matching to detect genuine SDK invocations, object initializers, typed client registrations, and direct HTTP client endpoint configurations.
- **Inter-Procedural Call Chaining**: Resolves multi-class, multi-layer service wrappers (e.g. `CheckoutController.CheckoutAsync -> OrderService.ProcessOrderAsync -> PaymentGateway.AuthorizeAsync -> PaymentIntentService.CreateAsync`) to trace breaking upstream impacts across architectural boundaries.
- **Dependency Injection (DI) Analysis**: Identifies container service registrations (`AddScoped<T>()`, `AddSingleton<T>()`, `AddTransient<T>()`, `AddHttpClient<T>()`, `AddAWSService<T>()`, `AddAzureClients()`) and constructor-injected fields.
- **Upstream Change Registry**: Curated, verified registry of provider breaking changes, version applicability ranges (SemVer), affected symbols, and migration paths.
- **Impact Correlation Engine**: Correlates resolved dependency versions, source-level symbol usages, call chains, and upstream changes to assess risk confidence without guessing.
- **5-Level Confidence Model**:
  - `Level 0 - Dependency Detected`: Package installed; no direct source calls observed.
  - `Level 1 - Provider Usage Detected`: Provider SDK types used; specific affected symbol not observed in static call paths.
  - `Level 2 - Potentially Affected Usage`: Affected symbol, field, or DI registration used; dependency version unverified.
  - `Level 3 - Strong Compatibility Evidence`: Verified resolved dependency version falls in affected range AND exact source location or traced call chain invokes affected functionality.
  - `Level 4 - Reproduced Incompatibility`: Verified via controlled test harness.
- **100% Local-First Privacy**: Never uploads source code, secrets, repository tokens, or environment variables. Zero telemetry by default. Runs completely offline.

---

## Supported Providers

| Provider | Supported Packages | Analyzed Capabilities |
|---|---|---|
| **Stripe** | `Stripe.net` | PaymentIntents, Charges, Customers, Subscriptions, Webhooks, Direct HTTP |
| **OpenAI** | `OpenAI`, `Azure.AI.OpenAI` | ChatClient, Completions, Assistants, Audio, Embeddings, Direct HTTP |
| **Twilio** | `Twilio` | MessageResource, CallResource, Verify, Serverless, Direct HTTP |
| **Amazon Web Services (AWS)** | `AWSSDK.Core`, `AWSSDK.S3` | AmazonS3Client, IAmazonS3, PutObjectAsync, GetObjectAsync, ForcePathStyle deprecation |
| **Microsoft Azure** | `Azure.Storage.Blobs`, `Microsoft.Azure.Storage.Blob`, `WindowsAzure.Storage` | BlobServiceClient, BlobClient, CloudBlockBlob, UploadAsync, Modern v12 Migration |

---

## Quickstart

### Prerequisites
- [.NET 8.0 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) or higher.

### Installation as a Global Tool
```powershell
dotnet tool install -g Argus.Cli
```

### Running a Scan
Scan a solution or project directory:
```powershell
argus scan ./samples/PaymentApplication
```

Output formatted JSON report:
```powershell
argus scan ./samples/PaymentApplication --format json
```

Save report to a file and fail CI on risks:
```powershell
argus scan . --output report.json --fail-on-risk
```

Validate registry JSON files:
```powershell
argus registry validate ./registry
```

### Provider Intelligence Pipeline
List authoritative sources and feeds:
```powershell
argus registry sources
```

Simulate upstream feed synchronization:
```powershell
argus registry sync --dry-run
```

Check registry status and candidate review queue:
```powershell
argus registry status
```

Inspect provenance and SHA256 hashes of a record:
```powershell
argus registry inspect STRIPE-2024-001
```

Promote a verified candidate to production intelligence:
```powershell
argus registry verify <changeId> "Verified against official documentation"
```

### Building From Source
```powershell
git clone https://github.com/argus-dev/argus.git
cd argus
dotnet build
dotnet test
```

---

## Commercial Plans & Licensing

ARGUS combines **100% local-first execution** with a cryptographically signed, offline-capable commercial licensing engine (`docs/commercial-licensing.md`):

- **Community (Free)**: Basic dependency discovery, terminal/JSON reporting, and up to 50 monthly scans.
- **Professional**: Multi-hop inter-procedural call chain tracing, DI container resolution, SARIF 2.1.0 export, GitHub PR intelligence summaries, and continuous provider registry sync.
- **Business**: Provider change candidate review workflows, multi-repository monitoring, and policy enforcement.
- **Enterprise**: Custom private provider registries, unlimited monthly scans, and organizational compliance auditing.

Manage your subscription and quota directly from the CLI:
```powershell
argus plan                    # Compare plans and entitlements
argus account status          # View active tier, validity, and entitlements
argus account login <token>   # Activate a signed HMAC-SHA256 license token
argus account logout          # Remove license token and revert to Community
argus usage                   # View current monthly scan quota and reset date
```

See [Commercial Licensing & Entitlement Architecture](docs/commercial-licensing.md) for details.

---

## Architecture

```text
                     ARGUS CLI
                         |
                         v
                 PROJECT DISCOVERY
             (.sln, .csproj, directories)
                         |
                         v
              NUGET DEPENDENCY SCANNER
      (project.assets.json, CPM, direct/transitive)
                         |
                         v
               ROSLYN SOURCE ANALYZER
            (AST syntax trees, symbol usages)
                         |
                         v
              UPSTREAM CHANGE REGISTRY
        (Verified provider changes, SemVer ranges)
                         |
                         v
               IMPACT CORRELATION ENGINE
        (Version matching, 5-level confidence)
                         |
                         v
                  REPORTING ENGINE
             +-----------+-----------+
             |                       |
             v                       v
      TERMINAL OUTPUT           JSON ARTIFACT
```

---

## Running Automated Tests

Run the full xUnit test suite (112 unit, benchmark, licensing, and end-to-end integration tests):
```powershell
dotnet test
```

---

## License

ARGUS is released under the [MIT License](LICENSE).
