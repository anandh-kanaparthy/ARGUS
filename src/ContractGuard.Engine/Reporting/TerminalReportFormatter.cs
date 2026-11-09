using System.Text;
using ContractGuard.Core.Models;

namespace ContractGuard.Engine.Reporting;

public static class TerminalReportFormatter
{
    public static string Format(CompatibilityReport report)
    {
        var sb = new StringBuilder();

        sb.AppendLine("================================================================================");
        sb.AppendLine("                                   ARGUS SCAN                                   ");
        sb.AppendLine("================================================================================");
        sb.AppendLine($"Target:     {report.Metadata.TargetPath}");
        sb.AppendLine($"Scan Time:  {report.Metadata.ScanTimestampUtc:yyyy-MM-dd HH:mm:ss} UTC");
        sb.AppendLine($"Duration:   {report.Metadata.ScanDurationMs} ms");
        sb.AppendLine($"Projects:   {report.Summary.TotalProjects}");
        sb.AppendLine();

        sb.AppendLine("--------------------------------------------------------------------------------");
        sb.AppendLine("PROJECTS & DEPENDENCIES");
        sb.AppendLine("--------------------------------------------------------------------------------");

        foreach (var proj in report.Projects)
        {
            var tfm = proj.TargetFrameworks.Count > 0 ? string.Join(", ", proj.TargetFrameworks) : "unknown";
            sb.AppendLine($"Project:    {proj.ProjectName} ({tfm})");

            var projDeps = report.Dependencies.Where(d => d.ProjectPath == proj.ProjectFilePath).ToList();
            if (projDeps.Count == 0)
            {
                sb.AppendLine("  (No third-party packages detected)");
            }
            else
            {
                foreach (var dep in projDeps)
                {
                    var provTag = dep.Provider != null ? $"[{dep.Provider.ToUpperInvariant()}]" : "";
                    var kindTag = dep.DependencyKind == DependencyKind.Direct ? "Direct" : "Transitive";
                    var verStr = dep.ResolvedVersion != null ? $"v{dep.ResolvedVersion}" : $"(req: {dep.RequestedVersion ?? "unspecified"}, un-restored)";
                    sb.AppendLine($"  - {dep.PackageId,-30} {verStr,-15} {kindTag,-10} {provTag}");
                }
            }
            sb.AppendLine();
        }

        sb.AppendLine("--------------------------------------------------------------------------------");
        sb.AppendLine("SOURCE USAGE INVENTORY");
        sb.AppendLine("--------------------------------------------------------------------------------");
        sb.AppendLine($"SDK Usages Located: {report.Summary.TotalSdkUsagesFound}");

        if (report.SdkUsages.Count > 0)
        {
            foreach (var usage in report.SdkUsages.Take(10))
            {
                sb.AppendLine($"  {usage.Location,-25} {usage.EvidenceKind,-18} {usage.MatchedSymbol}");
            }
            if (report.SdkUsages.Count > 10)
            {
                sb.AppendLine($"  ... and {report.SdkUsages.Count - 10} more SDK usages");
            }
        }
        else
        {
            sb.AppendLine("  (No direct SDK calls or endpoint configurations observed)");
        }
        sb.AppendLine();

        sb.AppendLine("--------------------------------------------------------------------------------");
        sb.AppendLine("COMPATIBILITY FINDINGS");
        sb.AppendLine("--------------------------------------------------------------------------------");

        if (report.Findings.Count == 0)
        {
            sb.AppendLine("  No active compatibility risks detected across analyzed dependencies.");
        }
        else
        {
            foreach (var finding in report.Findings)
            {
                var confLabel = FormatConfidence(finding.Confidence);
                var locLabel = finding.Location != null ? finding.Location.ToString() : "(Package level)";

                sb.AppendLine($"[{confLabel}] [{finding.Severity.ToString().ToUpperInvariant()}] {finding.Change.ChangeId} - {finding.Title}");
                sb.AppendLine($"Location:    {locLabel}");
                if (!string.IsNullOrEmpty(finding.CallChain))
                {
                    sb.AppendLine($"Call Chain:  {finding.CallChain}");
                }
                sb.AppendLine($"Provider:    {finding.Change.Provider.ToUpperInvariant()} (Package: {finding.InvolvedDependency.PackageId})");
                sb.AppendLine($"Finding:     {finding.Change.Summary}");
                sb.AppendLine($"Evidence:    {finding.EvidenceExplanation}");
                if (!string.IsNullOrEmpty(finding.Uncertainties))
                {
                    sb.AppendLine($"Uncertainty: {finding.Uncertainties}");
                }
                sb.AppendLine($"Action:      {finding.RecommendedAction}");
                sb.AppendLine($"Source:      {finding.OfficialSourceUrl}");
                sb.AppendLine();
            }
        }

        sb.AppendLine("--------------------------------------------------------------------------------");
        sb.AppendLine("SUMMARY");
        sb.AppendLine("--------------------------------------------------------------------------------");
        sb.AppendLine($"Total Dependencies:    {report.Summary.TotalDependencies} (Direct: {report.Summary.TotalDirectDependencies}, Transitive: {report.Summary.TotalTransitiveDependencies})");
        sb.AppendLine($"Total Findings:        {report.Summary.TotalFindings}");
        foreach (var (conf, count) in report.Summary.FindingsByConfidence)
        {
            sb.AppendLine($"  {conf,-35}: {count}");
        }
        sb.AppendLine("================================================================================");

        return sb.ToString();
    }

    private static string FormatConfidence(ConfidenceLevel level) => level switch
    {
        ConfidenceLevel.Level3StrongCompatibilityEvidence => "STRONG EVIDENCE",
        ConfidenceLevel.Level2PotentiallyAffectedUsage => "POTENTIALLY AFFECTED",
        ConfidenceLevel.Level1ProviderUsageDetected => "PROVIDER DETECTED",
        ConfidenceLevel.Level0DependencyDetected => "DEPENDENCY ONLY",
        ConfidenceLevel.Level4ReproducedIncompatibility => "REPRODUCED INCOMPATIBILITY",
        _ => level.ToString()
    };
}
