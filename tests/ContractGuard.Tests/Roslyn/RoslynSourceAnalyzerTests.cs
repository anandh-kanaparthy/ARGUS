using ContractGuard.Core.Models;
using ContractGuard.RoslynAnalyzer;
using Xunit;

namespace ContractGuard.Tests.Roslyn;

public class RoslynSourceAnalyzerTests
{
    private readonly RoslynSourceAnalyzer _analyzer = new();

    [Fact]
    public async Task AnalyzeProjectSources_PaymentApplication_DetectsStripeSymbolsAndLocations()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../.."));
        var sampleDir = Path.Combine(rootDir, "samples", "PaymentApplication");
        var csprojPath = Path.Combine(sampleDir, "PaymentApplication.csproj");

        var project = new DiscoveredProject(
            ProjectName: "PaymentApplication",
            ProjectFilePath: csprojPath,
            ProjectDirectory: sampleDir,
            TargetFrameworks: new[] { "net8.0" },
            ProjectReferences: Array.Empty<string>()
        );

        var dependencies = new List<DependencyInfo>
        {
            new("Stripe.net", "43.0.0", "43.0.0", DependencyKind.Direct, ResolutionStatus.Resolved, "net8.0", "stripe", csprojPath)
        };

        var usages = await _analyzer.AnalyzeProjectSourcesAsync(project, dependencies);

        Assert.NotEmpty(usages);

        // 1. Verify using directive detected
        var usingEv = usages.FirstOrDefault(u => u.EvidenceKind == EvidenceKind.UsingDirective && u.MatchedSymbol == "Stripe");
        Assert.NotNull(usingEv);
        Assert.Equal("stripe", usingEv.Provider);
        Assert.Equal("Stripe.net", usingEv.PackageId);

        // 2. Verify object creation detected (PaymentIntentService and PaymentIntentCreateOptions)
        var objCreations = usages.Where(u => u.EvidenceKind == EvidenceKind.ObjectCreation).ToList();
        Assert.Contains(objCreations, u => u.MatchedSymbol == "PaymentIntentService");
        Assert.Contains(objCreations, u => u.MatchedSymbol == "PaymentIntentCreateOptions");

        // 3. Verify member/property configuration detected (PaymentMethodTypes)
        var memberAccess = usages.FirstOrDefault(u => u.EvidenceKind == EvidenceKind.MemberAccess && u.MatchedSymbol.Contains("PaymentMethodTypes"));
        Assert.NotNull(memberAccess);
        Assert.Equal("PaymentMethodTypes", memberAccess.MemberName);
        Assert.True(memberAccess.Location.StartLine > 0);

        // 4. Verify method invocation detected (_intentService.CreateAsync)
        var methodCall = usages.FirstOrDefault(u => u.EvidenceKind == EvidenceKind.MethodInvocation && u.MatchedSymbol.Contains("CreateAsync"));
        Assert.NotNull(methodCall);
        Assert.Equal("CreateAsync", methodCall.MemberName);
        Assert.True(methodCall.Location.StartLine > 0);
    }
}
