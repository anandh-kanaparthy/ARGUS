using System.Text.Json;
using ContractGuard.Core.Models;

namespace ContractGuard.Engine.Intelligence.Adapters;

public class AzureSourceAdapter : IProviderSourceAdapter
{
    public string ProviderId => "azure";

    public IReadOnlyList<ProviderSourceDefinition> GetSources() => new List<ProviderSourceDefinition>
    {
        new(
            SourceId: "azure-sdk-net-releases",
            ProviderId: "azure",
            SourceName: "Azure SDK for .NET GitHub Releases",
            SourceUrl: "https://api.github.com/repos/Azure/azure-sdk-for-net/releases",
            DocsBaseUrl: "https://azure.github.io/azure-sdk/",
            FeedKind: SourceFeedKind.GitHubRelease,
            DefaultPackageId: "Azure.Storage.Blobs",
            Description: "Official release history and changelog for modern Azure SDK for .NET"
        ),
        new(
            SourceId: "azure-storage-retirement",
            ProviderId: "azure",
            SourceName: "Azure Storage Legacy SDK Retirement Notices",
            SourceUrl: "https://learn.microsoft.com/en-us/azure/storage/blobs/storage-quickstart-blobs-dotnet",
            DocsBaseUrl: "https://learn.microsoft.com/en-us/azure/storage/",
            FeedKind: SourceFeedKind.JsonFeed,
            DefaultPackageId: "Microsoft.Azure.Storage.Blob",
            Description: "Official Microsoft Azure deprecation announcements for legacy WindowsAzure.Storage v11 SDKs"
        )
    };

    public Task<IReadOnlyList<UpstreamChange>> ParseEvidenceAsync(
        RawSourceEvidence evidence,
        IChangeClassifier classifier,
        CancellationToken cancellationToken = default)
    {
        var changes = new List<UpstreamChange>();

        try
        {
            using var doc = JsonDocument.Parse(evidence.Content);
            if (doc.RootElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var el in doc.RootElement.EnumerateArray())
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    string title = el.TryGetProperty("name", out var n) && n.GetString() != null ? n.GetString()! : "";
                    string body = el.TryGetProperty("body", out var b) && b.GetString() != null ? b.GetString()! : "";
                    string tag = el.TryGetProperty("tag_name", out var t) && t.GetString() != null ? t.GetString()! : "";
                    string publishedAt = el.TryGetProperty("published_at", out var p) && p.GetString() != null ? p.GetString()! : evidence.RetrievedAtUtc.ToString("yyyy-MM-dd");
                    string url = el.TryGetProperty("html_url", out var u) && u.GetString() != null ? u.GetString()! : evidence.SourceUrl;

                    if (string.IsNullOrEmpty(title) && el.TryGetProperty("title", out var titleProp))
                    {
                        title = titleProp.GetString() ?? "";
                    }
                    if (string.IsNullOrEmpty(body) && el.TryGetProperty("description", out var descProp))
                    {
                        body = descProp.GetString() ?? "";
                    }

                    if (string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(body))
                    {
                        continue;
                    }

                    var category = classifier.ClassifyCategory(title, body);
                    if (category == ChangeCategory.Informational && !title.Contains("breaking", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    var severity = classifier.ClassifySeverity(category, title, body);
                    var versionRange = classifier.ExtractAffectedVersionRange(title, body, tag) ?? (string.IsNullOrEmpty(tag) ? "< 12.0.0" : $"< {tag.TrimStart('v')}");
                    var (symbol, field, endpoint) = classifier.ExtractAffectedTargets("azure", title, body);
                    var action = classifier.GenerateRecommendedAction(category, symbol, field);

                    var hashFragment = evidence.ContentSha256[..6].ToUpperInvariant();
                    var year = publishedAt.Length >= 4 ? publishedAt[..4] : DateTime.UtcNow.Year.ToString();
                    var changeId = $"AZURE-{year}-{hashFragment}-{changes.Count + 1:D2}";

                    var change = new UpstreamChange(
                        ChangeId: changeId,
                        Provider: "azure",
                        ProductOrApi: "StorageBlobs",
                        Category: category,
                        AffectedSymbol: symbol ?? "CloudBlockBlob.UploadFromStreamAsync",
                        AffectedField: field,
                        AffectedEndpoint: endpoint,
                        AffectedVersionRange: versionRange,
                        Severity: severity,
                        Summary: !string.IsNullOrEmpty(title) ? title : $"Azure SDK / Storage update ({tag})",
                        OldBehavior: "Legacy client implementation prior to release.",
                        NewBehavior: !string.IsNullOrEmpty(body) ? (body.Length > 200 ? body[..197] + "..." : body) : "Updated client behavior as specified in release notes.",
                        RecommendedAction: action,
                        SourceUrl: url,
                        PublishedAt: publishedAt,
                        EffectiveAt: publishedAt,
                        VerifiedAt: null,
                        Status: ChangeVerificationStatus.Candidate,
                        PackageId: "Microsoft.Azure.Storage.Blob",
                        SourceDocumentTitle: evidence.DocumentTitle ?? "Azure SDK Release",
                        SourceContentHash: evidence.ContentSha256,
                        AnnouncementStatus: AnnouncementStatus.Announced,
                        LastCheckedAt: DateTimeOffset.UtcNow.ToString("O")
                    );

                    changes.Add(change);
                }
            }
        }
        catch (JsonException)
        {
        }

        return Task.FromResult<IReadOnlyList<UpstreamChange>>(changes);
    }
}
