using System.Text.Json;
using ContractGuard.Core.Models;

namespace ContractGuard.Engine.Intelligence.Adapters;

public class StripeSourceAdapter : IProviderSourceAdapter
{
    public string ProviderId => "stripe";

    public IReadOnlyList<ProviderSourceDefinition> GetSources() => new List<ProviderSourceDefinition>
    {
        new(
            SourceId: "stripe-dotnet-releases",
            ProviderId: "stripe",
            SourceName: "Stripe.net SDK GitHub Releases",
            SourceUrl: "https://api.github.com/repos/stripe/stripe-dotnet/releases",
            DocsBaseUrl: "https://docs.stripe.com/libraries/dotnet",
            FeedKind: SourceFeedKind.GitHubRelease,
            DefaultPackageId: "Stripe.net",
            Description: "Official release history and changelog for Stripe .NET SDK (Stripe.net)"
        ),
        new(
            SourceId: "stripe-api-upgrades",
            ProviderId: "stripe",
            SourceName: "Stripe API Upgrades Changelog",
            SourceUrl: "https://docs.stripe.com/upgrades",
            DocsBaseUrl: "https://docs.stripe.com/upgrades",
            FeedKind: SourceFeedKind.JsonFeed,
            DefaultPackageId: "Stripe.net",
            Description: "Official Stripe API version upgrade notes and breaking change announcements"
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

                    // Fallback to title/summary/publishedAt if custom changelog format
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
                    // Filter out purely informational or patch releases with no compatibility impact
                    if (category == ChangeCategory.Informational && !title.Contains("breaking", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    var severity = classifier.ClassifySeverity(category, title, body);
                    var versionRange = classifier.ExtractAffectedVersionRange(title, body, tag) ?? (string.IsNullOrEmpty(tag) ? "< 44.0.0" : $"< {tag.TrimStart('v')}");
                    var (symbol, field, endpoint) = classifier.ExtractAffectedTargets("stripe", title, body);
                    var action = classifier.GenerateRecommendedAction(category, symbol, field);

                    // Generate deterministic change ID
                    var hashFragment = evidence.ContentSha256[..6].ToUpperInvariant();
                    var year = publishedAt.Length >= 4 ? publishedAt[..4] : DateTime.UtcNow.Year.ToString();
                    var changeId = $"STRIPE-{year}-{hashFragment}-{changes.Count + 1:D2}";

                    var change = new UpstreamChange(
                        ChangeId: changeId,
                        Provider: "stripe",
                        ProductOrApi: "PaymentIntents",
                        Category: category,
                        AffectedSymbol: symbol ?? "PaymentIntentService.CreateAsync",
                        AffectedField: field,
                        AffectedEndpoint: endpoint ?? "/v1/payment_intents",
                        AffectedVersionRange: versionRange,
                        Severity: severity,
                        Summary: !string.IsNullOrEmpty(title) ? title : $"Stripe API / SDK update ({tag})",
                        OldBehavior: "Legacy Stripe API behavior prior to release.",
                        NewBehavior: !string.IsNullOrEmpty(body) ? (body.Length > 200 ? body[..197] + "..." : body) : "Updated API behavior as specified in release notes.",
                        RecommendedAction: action,
                        SourceUrl: url,
                        PublishedAt: publishedAt,
                        EffectiveAt: publishedAt,
                        VerifiedAt: null,
                        Status: ChangeVerificationStatus.Candidate,
                        PackageId: "Stripe.net",
                        SourceDocumentTitle: evidence.DocumentTitle ?? "Stripe Release",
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
            // Non-JSON or malformed payload gracefully handled
        }

        return Task.FromResult<IReadOnlyList<UpstreamChange>>(changes);
    }
}
