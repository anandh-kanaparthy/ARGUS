using System.Text.Json.Serialization;

namespace ContractGuard.Core.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ChangeCategory
{
    Deprecation,
    BreakingChange,
    FieldRemoval,
    BehaviorChange,
    AuthenticationChange,
    EndpointRetired
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ChangeSeverity
{
    Low,
    Medium,
    High,
    Critical
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ChangeVerificationStatus
{
    Verified,
    Unverified,
    FixtureOnly
}

public record UpstreamChange(
    string ChangeId,
    string Provider,
    string ProductOrApi,
    ChangeCategory Category,
    string AffectedSymbol,
    string? AffectedField,
    string? AffectedEndpoint,
    string AffectedVersionRange, // NuGet version range format, e.g. "[1.0.0, 2.0.0)" or "< 44.0.0"
    ChangeSeverity Severity,
    string Summary,
    string OldBehavior,
    string NewBehavior,
    string RecommendedAction,
    string SourceUrl,
    string? PublishedAt,
    string? EffectiveAt,
    string? VerifiedAt,
    ChangeVerificationStatus Status
);
