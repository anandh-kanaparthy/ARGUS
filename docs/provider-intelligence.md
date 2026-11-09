# ARGUS Provider Intelligence Engine
## Continuous, Evidence-Verified Third-Party API Compatibility Architecture

ARGUS operates as an **intelligence layer between upstream third-party API providers and the application code that depends on them**.

Unlike generic web scrapers or uncurated changelog aggregators, the ARGUS Provider Intelligence Engine enforces a strict, evidence-backed lifecycle that ensures **every production intelligence record is authoritatively cited, SemVer-verified, and mapped to concrete symbols and call chains in application source code**.

---

## 1. Architectural Pipeline

```text
       OFFICIAL PROVIDER SOURCES
   (GitHub Releases, API Changelogs, Docs)
                     │
                     ▼
          PROVIDER SOURCE ADAPTERS
   (Stripe, OpenAI, Twilio, AWS, Azure)
                     │
                     ▼
             EVIDENCE CAPTURE
         (SHA256 Content Hashing)
                     │
                     ▼
         CLASSIFICATION & NORMALIZATION
    (Category, Severity, Range, Symbols)
                     │
                     ▼
            EVIDENCE VALIDATION
  (Authoritative Domain, SemVer Check, Schema)
                     │
                     ▼
            DUPLICATE DETECTION
  (Content Hash & ChangeId Idempotency)
                     │
                     ▼
           CANDIDATE INTELLIGENCE
          (registry/candidates/*.json)
                     │
                     ▼
          HUMAN-IN-THE-LOOP REVIEW
            (`argus registry verify`)
                     │
                     ▼
        VERIFIED PRODUCTION REGISTRY
           (registry/changes/*.json)
                     │
                     ▼
       ARGUS IMPACT CORRELATION ENGINE
       (Multi-Hop Call Chain Analysis)
```

---

## 2. Controlled Record Lifecycle

To prevent unverified scraped statements from generating false alarms in developer workflows, records transition through a controlled status lifecycle:

1. **Discovered**: Raw document or release note payload retrieved from an authoritative provider feed.
2. **Candidate**: Document normalized, classified, and schema-validated. Stored in `registry/candidates/{provider}.json` awaiting human review.
3. **Verified**: Confirmed by an engineer or designated verification harness. Transferred to `registry/changes/{provider}.json` for active production impact correlation.
4. **Rejected**: Held or marked rejected if the upstream evidence is ambiguous, unverified, or out of scope.
5. **FixtureOnly**: Synthetic records restricted strictly to automated regression test suites.

---

## 3. Supported Providers & Authoritative Sources

| Provider | Authoritative Feed Sources | NuGet Packages | Analyzed Capabilities |
|---|---|---|---|
| **Stripe** | `api.github.com/repos/stripe/stripe-dotnet/releases`<br>`docs.stripe.com/upgrades` | `Stripe.net` | PaymentIntents, Charges, Customers, `PaymentMethodTypes`, Automatic Payment Methods |
| **OpenAI** | `api.github.com/repos/openai/openai-dotnet/releases`<br>`platform.openai.com/docs/changelog` | `OpenAI`, `Azure.AI.OpenAI` | ChatClient, OpenAIClient v2.0 breaking rewrite, Completions, Embeddings |
| **Twilio** | `api.github.com/repos/twilio/twilio-csharp/releases`<br>`help.twilio.com/articles/1260800720410` | `Twilio` | MessageResource, `messagingServiceSid`, A2P 10DLC campaign compliance |
| **Amazon Web Services (AWS)** | `api.github.com/repos/aws/aws-sdk-net/releases`<br>`aws.amazon.com/blogs/aws/` | `AWSSDK.Core`, `AWSSDK.S3` | AmazonS3Client, `ForcePathStyle` path-style addressing deprecation |
| **Microsoft Azure** | `api.github.com/repos/Azure/azure-sdk-for-net/releases`<br>`learn.microsoft.com/en-us/azure/storage/` | `Azure.Storage.Blobs`, `Microsoft.Azure.Storage.Blob` | `CloudBlockBlob` legacy v11 retirement, v12 `BlobClient` migration |

---

## 4. CLI Operations

### Listing Configured Authoritative Sources
```powershell
argus registry sources
```
Lists all configured provider feeds, feed types (`GitHubRelease`, `JsonFeed`), and last-checked timestamps.

### Running Autonomous Feed Sync (Dry-Run Mode)
```powershell
argus registry sync --dry-run
```
Simulates feed discovery, content hashing, and classification without writing to disk.

### Running Live Sync
```powershell
argus registry sync --provider stripe
```
Discovers newly published breaking changes and deprecations, placing new verified candidates into `registry/candidates/stripe.json`.

### Checking Registry Status
```powershell
argus registry status
```
Displays health, verified record count, pending candidate count, and last sync timestamp.

### Inspecting Provenance and Hashes
```powershell
argus registry inspect STRIPE-2024-001
```
Displays full record details, authoritative URL, publication date, affected SemVer range, and source content hash.

### Promoting a Candidate to Production
```powershell
argus registry verify STRIPE-2024-CAND01 "Verified against official Stripe API upgrade notice"
```
Atomically promotes a candidate into `registry/changes/` as production intelligence.

---

## 5. Security & Idempotency Safeguards

- **Content SHA256 Hashing**: Prevents redundant network downloads and duplicate record creation across identical feed versions.
- **Authoritative Domain Whitelisting**: Strictly restricts source URLs to official provider domains (`stripe.com`, `openai.com`, `twilio.com`, `amazon.com`, `microsoft.com`).
- **Safe Dry-Run Execution**: Ensures operators can audit feed discovery before committing candidates.
- **Local-First Zero Telemetry**: Operates completely within your environment without transmitting source code or secrets.
