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
    EndpointRetired,
    SdkVersionMigration,
    RequestParameterChanged,
    ResponseSchemaChanged,
    SecurityRelatedChange,
    ServiceRetirement,
    Informational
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
    Discovered,
    Candidate,
    Verified,
    Unverified,
    Rejected,
    FixtureOnly
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AnnouncementStatus
{
    Announced,
    InEffect,
    Retired,
    Preview,
    Unknown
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
    ChangeVerificationStatus Status,
    // Milestone M4 Provider Intelligence Extensions (Fully backward-compatible)
    string? PackageId = null,
    string? SourceDocumentTitle = null,
    string? SourceContentHash = null,
    AnnouncementStatus AnnouncementStatus = AnnouncementStatus.Unknown,
    string? UnaffectedVersionRange = null,
    string? VersionRangeEvidence = null,
    IReadOnlyList<string>? AffectedSymbols = null,
    IReadOnlyList<string>? AffectedEndpoints = null,
    string? MigrationDocUrl = null,
    string? LastCheckedAt = null,
    string? LastUpdatedAt = null,
    string? VerificationNotes = null
);
