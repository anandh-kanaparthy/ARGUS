using System.Text.Json;
using ContractGuard.Core.Models;

namespace ContractGuard.Engine.Intelligence.Adapters;

public class AwsSourceAdapter : IProviderSourceAdapter
{
    public string ProviderId => "aws";

    public IReadOnlyList<ProviderSourceDefinition> GetSources() => new List<ProviderSourceDefinition>
    {
        new(
            SourceId: "aws-sdk-net-releases",
            ProviderId: "aws",
            SourceName: "AWS SDK for .NET GitHub Releases",
            SourceUrl: "https://api.github.com/repos/aws/aws-sdk-net/releases",
            DocsBaseUrl: "https://aws.amazon.com/sdk-for-net/",
            FeedKind: SourceFeedKind.GitHubRelease,
            DefaultPackageId: "AWSSDK.S3",
            Description: "Official release history and changelog for AWS SDK for .NET"
        ),
        new(
            SourceId: "aws-s3-path-deprecation",
            ProviderId: "aws",
            SourceName: "Amazon S3 Path-Style Deprecation Plan",
            SourceUrl: "https://aws.amazon.com/blogs/aws/amazon-s3-path-deprecation-plan-the-rest-of-the-story/",
            DocsBaseUrl: "https://docs.aws.amazon.com/AmazonS3/latest/userguide/",
            FeedKind: SourceFeedKind.JsonFeed,
            DefaultPackageId: "AWSSDK.S3",
            Description: "Official announcement regarding Amazon S3 path-style addressing deprecation"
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
                    var versionRange = classifier.ExtractAffectedVersionRange(title, body, tag) ?? (string.IsNullOrEmpty(tag) ? "< 3.7.400.0" : $"< {tag.TrimStart('v')}");
                    var (symbol, field, endpoint) = classifier.ExtractAffectedTargets("aws", title, body);
                    var action = classifier.GenerateRecommendedAction(category, symbol, field);

                    var hashFragment = evidence.ContentSha256[..6].ToUpperInvariant();
                    var year = publishedAt.Length >= 4 ? publishedAt[..4] : DateTime.UtcNow.Year.ToString();
                    var changeId = $"AWS-{year}-{hashFragment}-{changes.Count + 1:D2}";

                    var change = new UpstreamChange(
                        ChangeId: changeId,
                        Provider: "aws",
                        ProductOrApi: "AmazonS3",
                        Category: category,
                        AffectedSymbol: symbol ?? "AmazonS3Client.PutObjectAsync",
                        AffectedField: field,
                        AffectedEndpoint: endpoint,
                        AffectedVersionRange: versionRange,
                        Severity: severity,
                        Summary: !string.IsNullOrEmpty(title) ? title : $"AWS SDK / S3 update ({tag})",
                        OldBehavior: "Legacy AWS SDK behavior prior to release.",
                        NewBehavior: !string.IsNullOrEmpty(body) ? (body.Length > 200 ? body[..197] + "..." : body) : "Updated SDK behavior as specified in release notes.",
                        RecommendedAction: action,
                        SourceUrl: url,
                        PublishedAt: publishedAt,
                        EffectiveAt: publishedAt,
                        VerifiedAt: null,
                        Status: ChangeVerificationStatus.Candidate,
                        PackageId: "AWSSDK.S3",
                        SourceDocumentTitle: evidence.DocumentTitle ?? "AWS SDK Release",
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
