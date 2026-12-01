# ARGUS GitHub Action

Official GitHub Action for **ARGUS — Third-Party API Dependency Intelligence for .NET**.

Automatically scans your .NET projects on every pull request, detects upstream API breaking changes and deprecations (Stripe, OpenAI, Twilio), and maps them directly to the exact source code files and line numbers.

---

## Quickstart

Add the following step to your `.github/workflows/ci.yml`:

```yaml
- name: Run ARGUS API Compatibility Scan
  uses: anandh-kanaparthy/ARGUS@master
  with:
    target-path: '.'
    sarif-file: 'argus-results.sarif'
    pr-summary-file: 'argus-summary.md'
    annotations: 'true'
    fail-on-risk: 'false'
```

---

## Action Inputs

| Input | Description | Default |
|---|---|:---:|
| `target-path` | Path to solution (`.sln`), project (`.csproj`), or directory to scan. | `.` |
| `format` | Terminal output format: `terminal`, `json`, `sarif`, or `summary`. | `terminal` |
| `sarif-file` | Path to write SARIF v2.1.0 output for GitHub Code Scanning. | `argus-results.sarif` |
| `pr-summary-file` | Path to write Pull Request Markdown summary (added to Job Summary). | `argus-summary.md` |
| `severity` | Minimum severity threshold to report: `Low`, `Medium`, `High`, or `Critical`. | `Low` |
| `confidence` | Minimum confidence threshold: `Level0DependencyDetected`, `Level1ProviderUsageDetected`, `Level2PotentiallyAffectedUsage`, `Level3StrongCompatibilityEvidence`. | `Level0DependencyDetected` |
| `fail-on-risk` | If `true`, fails the CI step with exit code 1 when compatibility risks are found. | `false` |
| `annotations` | If `true`, emits GitHub workflow commands (`::error` / `::warning`) on PR files. | `true` |

---

## Outputs

| Output | Description |
|---|---|
| `sarif-path` | Path to the generated SARIF v2.1.0 file. |
| `pr-summary-path` | Path to the generated PR Markdown summary file. |
| `has-risks` | `true` if any compatibility risks were identified, otherwise `false`. |

---

## Integrating with GitHub Code Scanning (SARIF)

ARGUS outputs full OASIS SARIF v2.1.0 logs. You can upload them directly to GitHub Code Scanning to display inline code alerts under the **Security > Code scanning** tab:

```yaml
- name: Run ARGUS
  uses: anandh-kanaparthy/ARGUS@master
  with:
    sarif-file: 'argus-results.sarif'

- name: Upload to GitHub Code Scanning
  uses: github/codeql-action/upload-sarif@v3
  if: always() && hashFiles('argus-results.sarif') != ''
  with:
    sarif_file: 'argus-results.sarif'
    category: 'argus-api-compatibility'
```

---

## Sample PR Job Summary

When ARGUS runs, it automatically appends a rich Markdown summary to the GitHub Actions Job Summary (`$GITHUB_STEP_SUMMARY`):

```markdown
## 🛡️ ARGUS — Third-Party API Compatibility Report

> ⚠️ **Action Recommended**: ARGUS detected **1 high-confidence compatibility risk(s)** matching verified upstream third-party API changes.

| Projects | Analyzed Dependencies | Direct Packages | High-Confidence Risks | Observational Notes | Scan Duration |
|:---:|:---:|:---:|:---:|:---:|:---:|
| 1 | 9 | 1 | **1** | 1 | 240 ms |

### 🚨 High-Confidence Compatibility Risks
These findings match both the installed package version range and the exact source code invocations.

| Severity | Provider / Package | Affected Symbol / Field | Source Location | Recommended Action | Source |
|:---:|---|---|---|---|:---:|
| 🔴 **HIGH** | STRIPE<br>`Stripe.net` (v43.0.0) | `PaymentIntentService.CreateAsync` (`PaymentMethodTypes`) | `PaymentService.cs:20` | Migrate PaymentIntentCreateOptions to AutomaticPaymentMethods. | [Docs](https://docs.stripe.com/upgrades#2024-04-10) |

<details>
<summary><b>ℹ️ Observational Findings (1) — Click to expand</b></summary>

| Confidence | Provider / Package | Upstream Change | Status | Details |
|---|---|---|---|---|
| Provider Detected | STRIPE<br>`Stripe.net` (v43.0.0) | `STRIPE-2024-002` | Medium | Charges API direct card creation is discouraged. |

</details>
```

---

## Safety & Security Guarantees

- **100% Offline & Local**: Analyzes code on the runner using Microsoft Roslyn. Zero source code is uploaded to any external server.
- **Zero Secret Exposure**: Does not read `.env`, connection strings, or authorization tokens.
- **Read-Only**: Does not modify your repository files or automatically bump package versions.
