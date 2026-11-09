using System.Text.Json;
using ContractGuard.Core.Models;

namespace ContractGuard.Engine.Intelligence.Adapters;

public class OpenAiSourceAdapter : IProviderSourceAdapter
{
    public string ProviderId => "openai";

    public IReadOnlyList<ProviderSourceDefinition> GetSources() => new List<ProviderSourceDefinition>
    {
        new(
            SourceId: "openai-dotnet-releases",
            ProviderId: "openai",
            SourceName: "OpenAI .NET SDK GitHub Releases",
            SourceUrl: "https://api.github.com/repos/openai/openai-dotnet/releases",
            DocsBaseUrl: "https://github.com/openai/openai-dotnet",
            FeedKind: SourceFeedKind.GitHubRelease,
            DefaultPackageId: "OpenAI",
            Description: "Official release history and changelog for official OpenAI .NET SDK"
        ),
        new(
            SourceId: "openai-api-changelog",
            ProviderId: "openai",
            SourceName: "OpenAI Platform API Changelog",
            SourceUrl: "https://platform.openai.com/docs/changelog",
            DocsBaseUrl: "https://platform.openai.com/docs/changelog",
            FeedKind: SourceFeedKind.JsonFeed,
            DefaultPackageId: "OpenAI",
            Description: "Official OpenAI developer platform API changelog and deprecation announcements"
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
                    var versionRange = classifier.ExtractAffectedVersionRange(title, body, tag) ?? (string.IsNullOrEmpty(tag) ? "< 2.0.0" : $"< {tag.TrimStart('v')}");
                    var (symbol, field, endpoint) = classifier.ExtractAffectedTargets("openai", title, body);
                    var action = classifier.GenerateRecommendedAction(category, symbol, field);

                    var hashFragment = evidence.ContentSha256[..6].ToUpperInvariant();
                    var year = publishedAt.Length >= 4 ? publishedAt[..4] : DateTime.UtcNow.Year.ToString();
                    var changeId = $"OPENAI-{year}-{hashFragment}-{changes.Count + 1:D2}";

                    var change = new UpstreamChange(
                        ChangeId: changeId,
                        Provider: "openai",
                        ProductOrApi: "Chat",
                        Category: category,
                        AffectedSymbol: symbol ?? "OpenAIClient.GetChatCompletions",
                        AffectedField: field,
                        AffectedEndpoint: endpoint ?? "https://api.openai.com/v1/chat/completions",
                        AffectedVersionRange: versionRange,
                        Severity: severity,
                        Summary: !string.IsNullOrEmpty(title) ? title : $"OpenAI SDK / API update ({tag})",
                        OldBehavior: "Legacy client implementation prior to release.",
                        NewBehavior: !string.IsNullOrEmpty(body) ? (body.Length > 200 ? body[..197] + "..." : body) : "Updated client behavior as specified in release notes.",
                        RecommendedAction: action,
                        SourceUrl: url,
                        PublishedAt: publishedAt,
                        EffectiveAt: publishedAt,
                        VerifiedAt: null,
                        Status: ChangeVerificationStatus.Candidate,
                        PackageId: "OpenAI",
                        SourceDocumentTitle: evidence.DocumentTitle ?? "OpenAI Release",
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
