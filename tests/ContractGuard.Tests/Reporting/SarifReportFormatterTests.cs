using System.Text.Json;
using ContractGuard.Core.Models;
using ContractGuard.Engine;
using ContractGuard.Engine.Reporting;
using Xunit;

namespace ContractGuard.Tests.Reporting;

public class SarifReportFormatterTests
{
    private readonly ContractGuardEngine _engine = new();

    private static CompatibilityReport CreateSampleReport()
    {
        var dep = new DependencyInfo("Stripe.net", "43.0.0", "43.0.0", DependencyKind.Direct, ResolutionStatus.Resolved, "net8.0", "stripe", "/path/Test.csproj");
        var usage = new SdkUsageEvidence("stripe", "Stripe.net", "PaymentIntentCreateOptions.PaymentMethodTypes", "Stripe", "PaymentIntentCreateOptions", "PaymentMethodTypes",
            EvidenceKind.MemberAccess, new SourceLocation("PaymentService.cs", 20, 13, 20, 61), "PaymentMethodTypes = ...", "Configured property");

        var change = new UpstreamChange("STRIPE-2024-001", "stripe", "PaymentIntents", ChangeCategory.Deprecation,
            "PaymentIntentService.CreateAsync", "PaymentMethodTypes", "/v1/payment_intents", "< 44.0.0", ChangeSeverity.High,
            "PaymentMethodTypes is deprecated", "Manual array allowed", "Automatic payment methods required", "Migrate to AutomaticPaymentMethods",
            "https://docs.stripe.com/upgrades", "2024-04-10", "2024-04-10", "2024-11-01", ChangeVerificationStatus.Verified);

        var finding = new ImpactFinding("FIND-001", change, dep, usage, ConfidenceLevel.Level3StrongCompatibilityEvidence,
            ChangeSeverity.High, "STRIPE: PaymentMethodTypes deprecated", "Old -> New", usage.Location, "Version matches", "None", "Migrate to AutomaticPaymentMethods", "https://docs.stripe.com/upgrades");

        var metadata = new ScannerMetadata("ARGUS", "1.0.0", DateTimeOffset.UtcNow, 150, "/path");
        var summary = new ScanSummary(1, 1, 1, 0, 1, 1, new Dictionary<string, int> { ["Level3"] = 1 }, new Dictionary<string, int> { ["High"] = 1 });

        return new CompatibilityReport(metadata, new[] { new DiscoveredProject("Test", "Test.csproj", "/path", new[] { "net8.0" }, Array.Empty<string>()) },
            new[] { dep }, new[] { usage }, new[] { finding }, summary, Array.Empty<string>());
    }

    [Fact]
    public void FormatSarifReport_ConformsToSarif210Schema()
    {
        var report = CreateSampleReport();
        var sarifJson = _engine.FormatSarifReport(report);

        Assert.NotNull(sarifJson);

        using var doc = JsonDocument.Parse(sarifJson);
        var root = doc.RootElement;

        // Verify SARIF 2.1.0 root properties
        Assert.Equal("2.1.0", root.GetProperty("version").GetString());
        Assert.Contains("sarif-schema-2.1.0.json", root.GetProperty("$schema").GetString());

        var runs = root.GetProperty("runs");
        Assert.Equal(1, runs.GetArrayLength());

        var run = runs[0];
        var driver = run.GetProperty("tool").GetProperty("driver");
        Assert.Equal("ARGUS", driver.GetProperty("name").GetString());
        Assert.Equal("1.0.0", driver.GetProperty("version").GetString());

        // Verify Rules
        var rules = driver.GetProperty("rules");
        Assert.True(rules.GetArrayLength() > 0);
        var firstRule = rules[0];
        Assert.Equal("STRIPE-2024-001", firstRule.GetProperty("id").GetString());
        Assert.Equal("https://docs.stripe.com/upgrades", firstRule.GetProperty("helpUri").GetString());
        Assert.Equal("error", firstRule.GetProperty("defaultConfiguration").GetProperty("level").GetString());

        // Verify Results
        var results = run.GetProperty("results");
        Assert.Equal(1, results.GetArrayLength());
        var firstResult = results[0];
        Assert.Equal("STRIPE-2024-001", firstResult.GetProperty("ruleId").GetString());
        Assert.Equal("error", firstResult.GetProperty("level").GetString());

        var locations = firstResult.GetProperty("locations");
        Assert.Equal(1, locations.GetArrayLength());
        var physicalLoc = locations[0].GetProperty("physicalLocation");
        Assert.Equal("PaymentService.cs", physicalLoc.GetProperty("artifactLocation").GetProperty("uri").GetString());

        var region = physicalLoc.GetProperty("region");
        Assert.Equal(20, region.GetProperty("startLine").GetInt32());
    }

    [Fact]
    public void FormatPrSummary_GeneratesActionableMarkdown()
    {
        var report = CreateSampleReport();
        var summary = _engine.FormatPrSummary(report);

        Assert.NotNull(summary);
        Assert.Contains("## 🛡️ ARGUS — Third-Party API Compatibility Report", summary);
        Assert.Contains("High-Confidence Compatibility Risks", summary);
        Assert.Contains("STRIPE", summary);
        Assert.Contains("PaymentService.cs:20", summary);
        Assert.Contains("Migrate to AutomaticPaymentMethods", summary);
        Assert.Contains("https://docs.stripe.com/upgrades", summary);
    }

    [Fact]
    public void FormatPrSummary_EmptyFindings_GeneratesAllClearBanner()
    {
        var metadata = new ScannerMetadata("ARGUS", "1.0.0", DateTimeOffset.UtcNow, 50, "/path");
        var emptySummary = new ScanSummary(1, 0, 0, 0, 0, 0, new Dictionary<string, int>(), new Dictionary<string, int>());
        var cleanReport = new CompatibilityReport(metadata, Array.Empty<DiscoveredProject>(), Array.Empty<DependencyInfo>(),
            Array.Empty<SdkUsageEvidence>(), Array.Empty<ImpactFinding>(), emptySummary, Array.Empty<string>());

        var summary = _engine.FormatPrSummary(cleanReport);

        Assert.Contains("All Clear", summary);
        Assert.DoesNotContain("High-Confidence Compatibility Risks", summary);
    }
}
