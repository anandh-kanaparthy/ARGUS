using System.Text.Json.Serialization;

namespace ContractGuard.Core.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ConfidenceLevel
{
    Level0DependencyDetected = 0,
    Level1ProviderUsageDetected = 1,
    Level2PotentiallyAffectedUsage = 2,
    Level3StrongCompatibilityEvidence = 3,
    Level4ReproducedIncompatibility = 4
}

public record ImpactFinding(
    string FindingId,
    UpstreamChange Change,
    DependencyInfo InvolvedDependency,
    SdkUsageEvidence? UsageEvidence,
    ConfidenceLevel Confidence,
    ChangeSeverity Severity,
    string Title,
    string WhyItMatters,
    SourceLocation? Location,
    string EvidenceExplanation,
    string Uncertainties,
    string RecommendedAction,
    string OfficialSourceUrl,
    string? CallChain = null
);
