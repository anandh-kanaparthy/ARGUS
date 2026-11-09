using System.Text.Json.Serialization;

namespace ContractGuard.Core.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SourceFeedKind
{
    GitHubRelease,
    RssAtom,
    JsonFeed,
    StructuredHtml
}

public record ProviderSourceDefinition(
    string SourceId,
    string ProviderId,
    string SourceName,
    string SourceUrl,
    string DocsBaseUrl,
    SourceFeedKind FeedKind,
    string? DefaultPackageId = null,
    string? Description = null
);

public record RawSourceEvidence(
    string SourceId,
    string ProviderId,
    string SourceUrl,
    string Content,
    string ContentSha256,
    DateTimeOffset RetrievedAtUtc,
    string? ETag = null,
    string? LastModified = null,
    string? DocumentTitle = null
);

public record SourceTrackingRecord(
    string SourceId,
    string ProviderId,
    string SourceUrl,
    string LastContentSha256,
    DateTimeOffset LastCheckedAtUtc,
    DateTimeOffset? LastModifiedAtUtc,
    int DiscoveredRecordCount,
    string? LastErrorMessage = null
);

public record SourceTrackingState(
    DateTimeOffset LastSyncUtc,
    IReadOnlyList<SourceTrackingRecord> Sources
);

public record RecordValidationDetails(
    bool IsValid,
    bool IsAuthoritativeSource,
    bool HasRecognizedPackage,
    bool HasResolvableSymbol,
    bool HasValidVersionRange,
    IReadOnlyList<string> Errors,
    IReadOnlyList<string> Warnings
);

public record IntelligenceSyncOptions(
    bool DryRun = false,
    string? ProviderFilter = null,
    string? SourceFilter = null,
    string? ProductionDir = null,
    string? CandidateDir = null,
    string? StateFilePath = null,
    int TimeoutSeconds = 30
);

public record IntelligenceSyncReport(
    DateTimeOffset StartedAtUtc,
    DateTimeOffset CompletedAtUtc,
    long DurationMs,
    int SourcesChecked,
    int SourcesSucceeded,
    int SourcesFailed,
    int CandidatesDiscovered,
    int CandidatesWritten,
    int DuplicatesSkipped,
    int RecordsAwaitingReview,
    IReadOnlyList<string> Errors,
    IReadOnlyList<string> Warnings
);
