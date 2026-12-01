using ContractGuard.Core.Models;
using ContractGuard.Engine.Impact;
using Xunit;

namespace ContractGuard.Tests.Impact;

public class ImpactCorrelationEngineTests
{
    private readonly ImpactCorrelationEngine _engine = new();

    private static readonly UpstreamChange StripeBreakingChange = new(
        ChangeId: "STRIPE-2024-001",
        Provider: "stripe",
        ProductOrApi: "PaymentIntents",
        Category: ChangeCategory.Deprecation,
        AffectedSymbol: "PaymentIntentService.CreateAsync",
        AffectedField: "PaymentMethodTypes",
        AffectedEndpoint: "/v1/payment_intents",
        AffectedVersionRange: "< 44.0.0",
        Severity: ChangeSeverity.High,
        Summary: "PaymentMethodTypes is deprecated in favor of automatic payment methods",
        OldBehavior: "Manual payment_method_types allowed",
        NewBehavior: "Automatic payment methods recommended",
        RecommendedAction: "Migrate to AutomaticPaymentMethods",
        SourceUrl: "https://docs.stripe.com/upgrades",
        PublishedAt: "2024-04-10",
        EffectiveAt: "2024-04-10",
        VerifiedAt: "2024-11-01",
        Status: ChangeVerificationStatus.Verified
    );

    [Fact]
    public void CorrelateImpacts_MatchingVersionAndSourceUsage_EmitsLevel3Finding()
    {
        var dependencies = new List<DependencyInfo>
        {
            new("Stripe.net", "43.0.0", "43.0.0", DependencyKind.Direct, ResolutionStatus.Resolved, "net8.0", "stripe", "/path/proj.csproj")
        };

        var usages = new List<SdkUsageEvidence>
        {
            new("stripe", "Stripe.net", "PaymentIntentCreateOptions.PaymentMethodTypes", null, "PaymentIntentCreateOptions", "PaymentMethodTypes",
                EvidenceKind.MemberAccess, new SourceLocation("PaymentService.cs", 20, 13, 20, 31), "PaymentMethodTypes = ...", "Configured property")
        };

        var findings = _engine.CorrelateImpacts(dependencies, usages, new[] { StripeBreakingChange });

        var finding = Assert.Single(findings);
        Assert.Equal(ConfidenceLevel.Level3StrongCompatibilityEvidence, finding.Confidence);
        Assert.Equal("STRIPE-2024-001", finding.Change.ChangeId);
        Assert.Equal("PaymentService.cs", finding.Location?.FilePath);
        Assert.Equal(20, finding.Location?.StartLine);
        Assert.Contains("falls within affected range", finding.EvidenceExplanation);
    }

    [Fact]
    public void CorrelateImpacts_VersionNotAffected_EmitsZeroFindings()
    {
        // Stripe.net version 45.0.0 is >= 44.0.0, so the change does not affect this application!
        var dependencies = new List<DependencyInfo>
        {
            new("Stripe.net", "45.0.0", "45.0.0", DependencyKind.Direct, ResolutionStatus.Resolved, "net8.0", "stripe", "/path/proj.csproj")
        };

        var usages = new List<SdkUsageEvidence>
        {
            new("stripe", "Stripe.net", "PaymentIntentService.CreateAsync", null, "PaymentIntentService", "CreateAsync",
                EvidenceKind.MethodInvocation, new SourceLocation("PaymentService.cs", 24, 9, 24, 45), "_intentService.CreateAsync", "Invoked method")
        };

        var findings = _engine.CorrelateImpacts(dependencies, usages, new[] { StripeBreakingChange });

        // False positive prevention: version is safe, so no finding should be raised!
        Assert.Empty(findings);
    }

    [Fact]
    public void CorrelateImpacts_InstalledDependencyWithoutSourceUsage_EmitsLevel0Only()
    {
        var dependencies = new List<DependencyInfo>
        {
            new("Stripe.net", "43.0.0", "43.0.0", DependencyKind.Direct, ResolutionStatus.Resolved, "net8.0", "stripe", "/path/proj.csproj")
        };

        var emptyUsages = new List<SdkUsageEvidence>();

        var findings = _engine.CorrelateImpacts(dependencies, emptyUsages, new[] { StripeBreakingChange });

        var finding = Assert.Single(findings);
        Assert.Equal(ConfidenceLevel.Level0DependencyDetected, finding.Confidence);
        Assert.Null(finding.Location);
    }

    [Fact]
    public void CorrelateImpacts_BareObjectCreationWithoutAffectedMethod_DoesNotEmitLevel3FalsePositive()
    {
        var dependencies = new List<DependencyInfo>
        {
            new("Stripe.net", "43.0.0", "43.0.0", DependencyKind.Direct, ResolutionStatus.Resolved, "net8.0", "stripe", "/path/proj.csproj")
        };

        // Only instantiates PaymentIntentService without calling CreateAsync or setting PaymentMethodTypes
        var usages = new List<SdkUsageEvidence>
        {
            new("stripe", "Stripe.net", "PaymentIntentService", null, "PaymentIntentService", null,
                EvidenceKind.ObjectCreation, new SourceLocation("PaymentService.cs", 11, 20, 11, 46), "new PaymentIntentService()", "Instantiated client")
        };

        var findings = _engine.CorrelateImpacts(dependencies, usages, new[] { StripeBreakingChange });

        var finding = Assert.Single(findings);
        Assert.Equal(ConfidenceLevel.Level1ProviderUsageDetected, finding.Confidence);
    }
}
