using System.Text;
using ContractGuard.Core.Models;

namespace ContractGuard.Engine.Reporting;

public static class PrSummaryFormatter
{
    public static string Format(CompatibilityReport report)
    {
        var sb = new StringBuilder();

        sb.AppendLine("## 🛡️ ARGUS — Third-Party API Compatibility Report");
        sb.AppendLine();

        var highConfidence = report.Findings
            .Where(f => f.Confidence == ConfidenceLevel.Level3StrongCompatibilityEvidence)
            .ToList();

        var observational = report.Findings
            .Where(f => f.Confidence != ConfidenceLevel.Level3StrongCompatibilityEvidence)
            .ToList();

        // Status Banner
        if (highConfidence.Count > 0)
        {
            sb.AppendLine($"> ⚠️ **Action Recommended**: ARGUS detected **{highConfidence.Count} high-confidence compatibility risk(s)** matching verified upstream third-party API changes.");
        }
        else if (report.Findings.Count > 0)
        {
            sb.AppendLine($"> ℹ️ **Notice**: ARGUS detected {report.Findings.Count} potential dependency observation(s). No confirmed source-level breaking calls were detected.");
        }
        else
        {
            sb.AppendLine("> ✅ **All Clear**: No third-party API compatibility risks detected across analyzed projects.");
        }
        sb.AppendLine();

        // Metric Table
        sb.AppendLine("| Projects | Analyzed Dependencies | Direct Packages | High-Confidence Risks | Observational Notes | Scan Duration |");
        sb.AppendLine("|:---:|:---:|:---:|:---:|:---:|:---:|");
        sb.AppendLine($"| {report.Summary.TotalProjects} | {report.Summary.TotalDependencies} | {report.Summary.TotalDirectDependencies} | **{highConfidence.Count}** | {observational.Count} | {report.Metadata.ScanDurationMs} ms |");
        sb.AppendLine();

        // Section 1: High-Confidence Risks (Level 3)
        if (highConfidence.Count > 0)
        {
            sb.AppendLine("### 🚨 High-Confidence Compatibility Risks");
            sb.AppendLine("These findings match both the installed package version range and the exact source code invocations.");
            sb.AppendLine();
            sb.AppendLine("| Severity | Provider / Package | Affected Symbol / Field | Source Location | Recommended Action | Source |");
            sb.AppendLine("|:---:|---|---|---|---|:---:|");

            foreach (var finding in highConfidence)
            {
                var sevIcon = finding.Severity switch
                {
                    ChangeSeverity.Critical => "⛔ **CRITICAL**",
                    ChangeSeverity.High => "🔴 **HIGH**",
                    ChangeSeverity.Medium => "🟡 **MEDIUM**",
                    _ => "🔵 **LOW**"
                };

                var locStr = finding.Location != null
                    ? (!string.IsNullOrEmpty(finding.CallChain)
                        ? $"`{finding.Location.FilePath}:{finding.Location.StartLine}`<br>⛓️ <code>{finding.CallChain}</code>"
                        : $"`{finding.Location.FilePath}:{finding.Location.StartLine}`")
                    : "`(Package level)`";

                var symbolStr = !string.IsNullOrEmpty(finding.Change.AffectedField)
                    ? $"`{finding.Change.AffectedSymbol}` (`{finding.Change.AffectedField}`)"
                    : $"`{finding.Change.AffectedSymbol}`";

                var provPkg = $"{finding.Change.Provider.ToUpperInvariant()}<br>`{finding.InvolvedDependency.PackageId}` (v{finding.InvolvedDependency.ResolvedVersion})";

                sb.AppendLine($"| {sevIcon} | {provPkg} | {symbolStr} | {locStr} | {finding.RecommendedAction} | [Docs]({finding.OfficialSourceUrl}) |");
            }
            sb.AppendLine();
        }

        // Section 2: Observational / Potential Findings (Collapsible to prevent PR clutter)
        if (observational.Count > 0)
        {
            sb.AppendLine("<details>");
            sb.AppendLine($"<summary><b>ℹ️ Observational Findings ({observational.Count}) — Click to expand</b></summary>");
            sb.AppendLine();
            sb.AppendLine("These packages are detected, but specific breaking call paths were not directly observed at high confidence:");
            sb.AppendLine();
            sb.AppendLine("| Confidence | Provider / Package | Upstream Change | Status | Details |");
            sb.AppendLine("|---|---|---|---|---|");

            foreach (var obs in observational)
            {
                var confLabel = obs.Confidence switch
                {
                    ConfidenceLevel.Level2PotentiallyAffectedUsage => "Potentially Affected",
                    ConfidenceLevel.Level1ProviderUsageDetected => "Provider Detected",
                    ConfidenceLevel.Level0DependencyDetected => "Dependency Only",
                    _ => obs.Confidence.ToString()
                };

                var pkgVer = $"{obs.InvolvedDependency.PackageId} (v{obs.InvolvedDependency.ResolvedVersion ?? obs.InvolvedDependency.RequestedVersion ?? "unresolved"})";
                sb.AppendLine($"| {confLabel} | {obs.Change.Provider.ToUpperInvariant()}<br>`{pkgVer}` | `{obs.Change.ChangeId}` | {obs.Severity} | {obs.EvidenceExplanation} |");
            }
            sb.AppendLine();
            sb.AppendLine("</details>");
            sb.AppendLine();
        }

        sb.AppendLine("---");
        sb.AppendLine("*Scanned by [ARGUS](https://github.com/argus-dev/argus) — Local-first third-party API dependency intelligence.*");

        return sb.ToString();
    }
}
