using System.Text.Json;
using ContractGuard.Core.Models;

namespace ContractGuard.Engine.Intelligence.Adapters;

public class TwilioSourceAdapter : IProviderSourceAdapter
{
    public string ProviderId => "twilio";

    public IReadOnlyList<ProviderSourceDefinition> GetSources() => new List<ProviderSourceDefinition>
    {
        new(
            SourceId: "twilio-csharp-releases",
            ProviderId: "twilio",
            SourceName: "Twilio C# SDK GitHub Releases",
            SourceUrl: "https://api.github.com/repos/twilio/twilio-csharp/releases",
            DocsBaseUrl: "https://www.twilio.com/docs/csharp/install",
            FeedKind: SourceFeedKind.GitHubRelease,
            DefaultPackageId: "Twilio",
            Description: "Official release history and changelog for Twilio C# helper library"
        ),
        new(
            SourceId: "twilio-regulatory-notices",
            ProviderId: "twilio",
            SourceName: "Twilio Regulatory & A2P 10DLC Notices",
            SourceUrl: "https://help.twilio.com/articles/1260800720410",
            DocsBaseUrl: "https://help.twilio.com",
            FeedKind: SourceFeedKind.JsonFeed,
            DefaultPackageId: "Twilio",
            Description: "Official Twilio messaging compliance, carrier filtering, and sender ID notices"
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
                    var versionRange = classifier.ExtractAffectedVersionRange(title, body, tag) ?? (string.IsNullOrEmpty(tag) ? "< 6.0.0" : $"< {tag.TrimStart('v')}");
                    var (symbol, field, endpoint) = classifier.ExtractAffectedTargets("twilio", title, body);
                    var action = classifier.GenerateRecommendedAction(category, symbol, field);

                    var hashFragment = evidence.ContentSha256[..6].ToUpperInvariant();
                    var year = publishedAt.Length >= 4 ? publishedAt[..4] : DateTime.UtcNow.Year.ToString();
                    var changeId = $"TWILIO-{year}-{hashFragment}-{changes.Count + 1:D2}";

                    var change = new UpstreamChange(
                        ChangeId: changeId,
                        Provider: "twilio",
                        ProductOrApi: "Messaging",
                        Category: category,
                        AffectedSymbol: symbol ?? "MessageResource.Create",
                        AffectedField: field,
                        AffectedEndpoint: endpoint ?? "https://api.twilio.com/2010-04-01/Accounts/{AccountSid}/Messages.json",
                        AffectedVersionRange: versionRange,
                        Severity: severity,
                        Summary: !string.IsNullOrEmpty(title) ? title : $"Twilio SDK / API update ({tag})",
                        OldBehavior: "Legacy client implementation prior to release.",
                        NewBehavior: !string.IsNullOrEmpty(body) ? (body.Length > 200 ? body[..197] + "..." : body) : "Updated client behavior as specified in release notes.",
                        RecommendedAction: action,
                        SourceUrl: url,
                        PublishedAt: publishedAt,
                        EffectiveAt: publishedAt,
                        VerifiedAt: null,
                        Status: ChangeVerificationStatus.Candidate,
                        PackageId: "Twilio",
                        SourceDocumentTitle: evidence.DocumentTitle ?? "Twilio Release",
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
