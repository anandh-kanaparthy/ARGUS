using ContractGuard.Core.Models;
using ContractGuard.Engine.Intelligence;
using Xunit;

namespace ContractGuard.Tests.Intelligence;

public class ChangeValidatorTests
{
    private readonly ChangeValidator _validator = new();

    [Fact]
    public void ValidateChange_ValidRecord_ReturnsValid()
    {
        var change = new UpstreamChange(
            ChangeId: "STRIPE-2024-001",
            Provider: "stripe",
            ProductOrApi: "PaymentIntents",
            Category: ChangeCategory.Deprecation,
            AffectedSymbol: "PaymentIntentService.CreateAsync",
            AffectedField: "PaymentMethodTypes",
            AffectedEndpoint: "/v1/payment_intents",
            AffectedVersionRange: "< 44.0.0",
            Severity: ChangeSeverity.High,
            Summary: "PaymentMethodTypes array is deprecated.",
            OldBehavior: "Manual list passed directly.",
            NewBehavior: "Requires AutomaticPaymentMethods.",
            RecommendedAction: "Migrate to AutomaticPaymentMethods.",
            SourceUrl: "https://docs.stripe.com/upgrades#2024-04-10",
            PublishedAt: "2024-04-10",
            EffectiveAt: "2024-04-10",
            VerifiedAt: "2024-11-01",
            Status: ChangeVerificationStatus.Verified,
            PackageId: "Stripe.net"
        );

        var result = _validator.ValidateChange(change);

        Assert.True(result.IsValid);
        Assert.True(result.IsAuthoritativeSource);
        Assert.True(result.HasRecognizedPackage);
        Assert.True(result.HasResolvableSymbol);
        Assert.True(result.HasValidVersionRange);
        Assert.Empty(result.Errors);
    }

    [Fact]
    public void ValidateChange_NonAuthoritativeUrl_RejectsWithErrors()
    {
        var change = new UpstreamChange(
            ChangeId: "STRIPE-FAKE-01",
            Provider: "stripe",
            ProductOrApi: "PaymentIntents",
            Category: ChangeCategory.Deprecation,
            AffectedSymbol: "PaymentIntentService.CreateAsync",
            AffectedField: null,
            AffectedEndpoint: null,
            AffectedVersionRange: "< 44.0.0",
            Severity: ChangeSeverity.High,
            Summary: "Fake change.",
            OldBehavior: "Old",
            NewBehavior: "New",
            RecommendedAction: "Migrate",
            SourceUrl: "https://untrusted-blog.xyz/stripe-news",
            PublishedAt: "2024-04-10",
            EffectiveAt: null,
            VerifiedAt: null,
            Status: ChangeVerificationStatus.Candidate
        );

        var result = _validator.ValidateChange(change);

        Assert.False(result.IsValid);
        Assert.False(result.IsAuthoritativeSource);
        Assert.Contains(result.Errors, e => e.Contains("not from an authoritative domain"));
    }

    [Fact]
    public void ValidateChange_InvalidVersionRange_RejectsWithErrors()
    {
        var change = new UpstreamChange(
            ChangeId: "OPENAI-TEST-01",
            Provider: "openai",
            ProductOrApi: "Chat",
            Category: ChangeCategory.BreakingChange,
            AffectedSymbol: "OpenAIClient.GetChatCompletions",
            AffectedField: null,
            AffectedEndpoint: null,
            AffectedVersionRange: "invalid-semver-string!!",
            Severity: ChangeSeverity.Critical,
            Summary: "OpenAI redesign",
            OldBehavior: "Old",
            NewBehavior: "New",
            RecommendedAction: "Migrate",
            SourceUrl: "https://platform.openai.com/docs/changelog",
            PublishedAt: "2024-09-27",
            EffectiveAt: null,
            VerifiedAt: null,
            Status: ChangeVerificationStatus.Candidate
        );

        var result = _validator.ValidateChange(change);

        Assert.False(result.IsValid);
        Assert.False(result.HasValidVersionRange);
        Assert.Contains(result.Errors, e => e.Contains("not a valid NuGet"));
    }

    [Fact]
    public void ValidateChange_MissingSymbolsAndEndpoints_RejectsWithErrors()
    {
        var change = new UpstreamChange(
            ChangeId: "TWILIO-TEST-01",
            Provider: "twilio",
            ProductOrApi: "Messaging",
            Category: ChangeCategory.BehaviorChange,
            AffectedSymbol: "",
            AffectedField: null,
            AffectedEndpoint: null,
            AffectedVersionRange: "< 6.0.0",
            Severity: ChangeSeverity.Medium,
            Summary: "Twilio update",
            OldBehavior: "Old",
            NewBehavior: "New",
            RecommendedAction: "Migrate",
            SourceUrl: "https://help.twilio.com/articles/1260800720410",
            PublishedAt: "2023-08-31",
            EffectiveAt: null,
            VerifiedAt: null,
            Status: ChangeVerificationStatus.Candidate
        );

        var result = _validator.ValidateChange(change);

        Assert.False(result.IsValid);
        Assert.False(result.HasResolvableSymbol);
        Assert.Contains(result.Errors, e => e.Contains("specify at least one resolvable AffectedSymbol"));
    }
}
