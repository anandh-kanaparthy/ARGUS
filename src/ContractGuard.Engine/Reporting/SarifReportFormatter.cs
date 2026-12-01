using System.Text.Json;
using System.Text.Json.Serialization;
using ContractGuard.Core.Models;

namespace ContractGuard.Engine.Reporting;

public static class SarifReportFormatter
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static string Format(CompatibilityReport report)
    {
        var sarifDoc = CreateSarifDocument(report);
        return JsonSerializer.Serialize(sarifDoc, Options);
    }

    public static SarifLog CreateSarifDocument(CompatibilityReport report)
    {
        // 1. Extract unique rules from findings
        var rules = new List<SarifRule>();
        var seenRuleIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var finding in report.Findings)
        {
            if (seenRuleIds.Add(finding.Change.ChangeId))
            {
                rules.Add(new SarifRule(
                    Id: finding.Change.ChangeId,
                    Name: SanitizeIdentifier(finding.Change.ProductOrApi + "_" + finding.Change.ChangeId),
                    ShortDescription: new SarifMessage(finding.Change.Summary),
                    FullDescription: new SarifMessage($"{finding.Change.OldBehavior} -> {finding.Change.NewBehavior}"),
                    HelpUri: finding.OfficialSourceUrl,
                    DefaultConfiguration: new SarifRuleConfig(MapSeverityToLevel(finding.Severity)),
                    Properties: new Dictionary<string, object>
                    {
                        ["provider"] = finding.Change.Provider,
                        ["affectedVersionRange"] = finding.Change.AffectedVersionRange,
                        ["tags"] = new[] { "api-compatibility", "third-party-dependency", finding.Change.Provider }
                    }
                ));
            }
        }

        // 2. Map findings to SARIF results
        var results = new List<SarifResult>();

        foreach (var finding in report.Findings)
        {
            var locations = new List<SarifLocation>();

            if (finding.Location != null)
            {
                locations.Add(new SarifLocation(
                    PhysicalLocation: new SarifPhysicalLocation(
                        ArtifactLocation: new SarifArtifactLocation(finding.Location.FilePath, "%SRCROOT%"),
                        Region: new SarifRegion(
                            StartLine: Math.Max(1, finding.Location.StartLine),
                            StartColumn: Math.Max(1, finding.Location.StartColumn),
                            EndLine: finding.Location.EndLine > 0 ? finding.Location.EndLine : (int?)null,
                            EndColumn: finding.Location.EndColumn > 0 ? finding.Location.EndColumn : (int?)null
                        )
                    )
                ));
            }
            else
            {
                // Fallback location: Project file
                var projRelPath = Path.GetFileName(finding.InvolvedDependency.ProjectPath);
                locations.Add(new SarifLocation(
                    PhysicalLocation: new SarifPhysicalLocation(
                        ArtifactLocation: new SarifArtifactLocation(projRelPath, "%SRCROOT%"),
                        Region: new SarifRegion(1, 1, null, null)
                    )
                ));
            }

            var messageText = $"{finding.Title}\nEvidence: {finding.EvidenceExplanation}\nRecommended Action: {finding.RecommendedAction}";

            results.Add(new SarifResult(
                RuleId: finding.Change.ChangeId,
                Level: MapSeverityToLevel(finding.Severity),
                Message: new SarifMessage(messageText),
                Locations: locations,
                Properties: new Dictionary<string, object>
                {
                    ["confidence"] = finding.Confidence.ToString(),
                    ["severity"] = finding.Severity.ToString(),
                    ["provider"] = finding.Change.Provider,
                    ["packageId"] = finding.InvolvedDependency.PackageId,
                    ["installedVersion"] = finding.InvolvedDependency.ResolvedVersion ?? finding.InvolvedDependency.RequestedVersion ?? "unspecified",
                    ["recommendedAction"] = finding.RecommendedAction,
                    ["officialSourceUrl"] = finding.OfficialSourceUrl
                }
            ));
        }

        var run = new SarifRun(
            Tool: new SarifTool(
                Driver: new SarifDriver(
                    Name: report.Metadata.ScannerName,
                    Version: report.Metadata.ScannerVersion,
                    InformationUri: "https://github.com/anandh-kanaparthy/ARGUS",
                    Rules: rules
                )
            ),
            Results: results
        );

        return new SarifLog(
            Schema: "https://raw.githubusercontent.com/oasis-tcs/sarif-spec/master/Schemata/sarif-schema-2.1.0.json",
            Version: "2.1.0",
            Runs: new[] { run }
        );
    }

    private static string MapSeverityToLevel(ChangeSeverity severity) => severity switch
    {
        ChangeSeverity.Critical => "error",
        ChangeSeverity.High => "error",
        ChangeSeverity.Medium => "warning",
        ChangeSeverity.Low => "note",
        _ => "warning"
    };

    private static string SanitizeIdentifier(string id)
    {
        return id.Replace('-', '_').Replace('.', '_').Replace('/', '_');
    }
}

// SARIF v2.1.0 strongly-typed records
public record SarifLog(
    [property: JsonPropertyName("$schema")] string Schema,
    string Version,
    IReadOnlyList<SarifRun> Runs
);

public record SarifRun(
    SarifTool Tool,
    IReadOnlyList<SarifResult> Results
);

public record SarifTool(
    SarifDriver Driver
);

public record SarifDriver(
    string Name,
    string Version,
    string InformationUri,
    IReadOnlyList<SarifRule> Rules
);

public record SarifRule(
    string Id,
    string Name,
    SarifMessage ShortDescription,
    SarifMessage FullDescription,
    string HelpUri,
    SarifRuleConfig DefaultConfiguration,
    IReadOnlyDictionary<string, object> Properties
);

public record SarifRuleConfig(
    string Level
);

public record SarifResult(
    string RuleId,
    string Level,
    SarifMessage Message,
    IReadOnlyList<SarifLocation> Locations,
    IReadOnlyDictionary<string, object> Properties
);

public record SarifMessage(
    string Text
);

public record SarifLocation(
    SarifPhysicalLocation PhysicalLocation
);

public record SarifPhysicalLocation(
    SarifArtifactLocation ArtifactLocation,
    SarifRegion Region
);

public record SarifArtifactLocation(
    string Uri,
    string? UriBaseId
);

public record SarifRegion(
    int StartLine,
    int StartColumn,
    int? EndLine,
    int? EndColumn
);
