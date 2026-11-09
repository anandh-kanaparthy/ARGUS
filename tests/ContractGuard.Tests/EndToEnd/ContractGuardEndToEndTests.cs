using System.Text.Json;
using ContractGuard.Core.Models;
using ContractGuard.Engine;
using Xunit;

namespace ContractGuard.Tests.EndToEnd;

public class ContractGuardEndToEndTests
{
    private readonly ContractGuardEngine _engine = new();

    [Fact]
    public async Task ExecuteScan_PaymentApplication_EndToEndCompatibilityCheck()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../.."));
        var sampleDir = Path.Combine(rootDir, "samples", "PaymentApplication");

        var report = await _engine.ExecuteScanAsync(sampleDir);

        Assert.NotNull(report);
        Assert.Single(report.Projects);
        Assert.Equal("PaymentApplication", report.Projects[0].ProjectName);

        // Verify dependencies
        var stripeDep = report.Dependencies.FirstOrDefault(d => d.PackageId.Equals("Stripe.net", StringComparison.OrdinalIgnoreCase));
        Assert.NotNull(stripeDep);
        Assert.Equal("43.0.0", stripeDep.ResolvedVersion);

        // Verify source usages
        Assert.NotEmpty(report.SdkUsages);
        Assert.Contains(report.SdkUsages, u => u.MatchedSymbol.Contains("PaymentIntentService"));

        // Verify findings
        Assert.NotEmpty(report.Findings);
        var highRisk = report.Findings.FirstOrDefault(f => f.Change.ChangeId == "STRIPE-2024-001");
        Assert.NotNull(highRisk);
        Assert.Equal(ConfidenceLevel.Level3StrongCompatibilityEvidence, highRisk.Confidence);
        Assert.Equal(ChangeSeverity.High, highRisk.Severity);
        Assert.NotNull(highRisk.Location);
        Assert.Contains("PaymentService.cs", highRisk.Location.FilePath);

        // Verify Terminal report formatting
        var terminalText = _engine.FormatTerminalReport(report);
        Assert.Contains("CONTRACTGUARD SCAN", terminalText);
        Assert.Contains("PaymentApplication", terminalText);
        Assert.Contains("Stripe.net", terminalText);
        Assert.Contains("STRONG EVIDENCE", terminalText);
        Assert.Contains("STRIPE-2024-001", terminalText);

        // Verify JSON report formatting and schema round-trip
        var jsonText = _engine.FormatJsonReport(report);
        Assert.NotNull(jsonText);
        using var jsonDoc = JsonDocument.Parse(jsonText);
        Assert.True(jsonDoc.RootElement.TryGetProperty("metadata", out _));
        Assert.True(jsonDoc.RootElement.TryGetProperty("findings", out var findingsElem));
        Assert.True(findingsElem.GetArrayLength() > 0);
    }
}
