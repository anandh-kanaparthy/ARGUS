using ContractGuard.Core.Models;
using ContractGuard.Core.Versioning;
using ContractGuard.DependencyScanner;
using ContractGuard.Engine.Impact;
using ContractGuard.Engine.Registry;
using ContractGuard.ProjectDiscovery;
using ContractGuard.RoslynAnalyzer;
using Xunit;

namespace ContractGuard.Tests.Accuracy;

public class AccuracyEvaluationTests
{
    private readonly RoslynSourceAnalyzer _analyzer = new();
    private readonly ImpactCorrelationEngine _impactEngine = new();
    private readonly ChangeRegistry _registry = new();

    [Fact]
    public async Task EdgeCase_UnrelatedMethodWithSameName_DoesNotTriggerFalsePositive()
    {
        // Scenario: A local class defines 'CreateAsync', but is completely unrelated to Stripe.
        // Even if the file imports 'System.Threading.Tasks', it should not be falsely linked to PaymentIntentService.
        var tempDir = Path.Combine(Path.GetTempPath(), "Argus_Accuracy_Unrelated_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            var code = """
            namespace MyApp.Services;

            public class LocalCustomerOptions { }

            public class LocalCustomerService
            {
                public Task CreateAsync(LocalCustomerOptions options)
                {
                    return Task.CompletedTask;
                }
            }

            public class Consumer
            {
                private readonly LocalCustomerService _service = new();

                public async Task RunAsync()
                {
                    await _service.CreateAsync(new LocalCustomerOptions());
                }
            }
            """;

            await File.WriteAllTextAsync(Path.Combine(tempDir, "LocalCustomerService.cs"), code);

            var project = new DiscoveredProject("AccuracyTest", "Fake.csproj", tempDir, new[] { "net8.0" }, Array.Empty<string>());
            var deps = new List<DependencyInfo>
            {
                new("Stripe.net", "43.0.0", "43.0.0", DependencyKind.Direct, ResolutionStatus.Resolved, "net8.0", "stripe", "Fake.csproj")
            };

            var usages = await _analyzer.AnalyzeProjectSourcesAsync(project, deps);
            var changes = _registry.GetChangesForProvider("stripe");

            // Evaluate impact
            var findings = _impactEngine.CorrelateImpacts(deps, usages, changes);

            // Level 3 requires direct symbol match. Since LocalCustomerService is not Stripe's PaymentIntentService,
            // no Level 3 (Strong Evidence) finding should be emitted!
            var highConfidenceFindings = findings.Where(f => f.Confidence == ConfidenceLevel.Level3StrongCompatibilityEvidence).ToList();
            Assert.Empty(highConfidenceFindings);
        }
        finally
        {
            Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public async Task EdgeCase_UnusedDependency_ProducesOnlyLevel0()
    {
        // Scenario: Package Stripe.net 43.0.0 is referenced, but code does not use Stripe at all.
        var tempDir = Path.Combine(Path.GetTempPath(), "Argus_Accuracy_Unused_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            var code = """
            namespace MyApp.Utility;

            public static class MathHelper
            {
                public static int Add(int a, int b) => a + b;
            }
            """;

            await File.WriteAllTextAsync(Path.Combine(tempDir, "MathHelper.cs"), code);

            var project = new DiscoveredProject("UnusedTest", "Fake.csproj", tempDir, new[] { "net8.0" }, Array.Empty<string>());
            var deps = new List<DependencyInfo>
            {
                new("Stripe.net", "43.0.0", "43.0.0", DependencyKind.Direct, ResolutionStatus.Resolved, "net8.0", "stripe", "Fake.csproj")
            };

            var usages = await _analyzer.AnalyzeProjectSourcesAsync(project, deps);
            Assert.Empty(usages);

            var changes = _registry.GetChangesForProvider("stripe");
            var findings = _impactEngine.CorrelateImpacts(deps, usages, changes);

            // All findings must be Level 0 (Dependency Detected) only; never Level 1, 2, or 3!
            Assert.All(findings, f => Assert.Equal(ConfidenceLevel.Level0DependencyDetected, f.Confidence));
            Assert.All(findings, f => Assert.Null(f.Location));
        }
        finally
        {
            Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public async Task EdgeCase_UpgradedVersion_YieldsZeroCompatibilityRisks()
    {
        // Scenario: Code uses PaymentIntentService.CreateAsync, but Stripe.net is version 45.0.0 (safe range >= 44.0.0)
        var tempDir = Path.Combine(Path.GetTempPath(), "Argus_Accuracy_Upgraded_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            var code = """
            using Stripe;

            namespace MyApp;

            public class Checkout
            {
                private readonly PaymentIntentService _service = new();

                public async Task PayAsync()
                {
                    await _service.CreateAsync(new PaymentIntentCreateOptions());
                }
            }
            """;

            await File.WriteAllTextAsync(Path.Combine(tempDir, "Checkout.cs"), code);

            var project = new DiscoveredProject("UpgradedTest", "Fake.csproj", tempDir, new[] { "net8.0" }, Array.Empty<string>());
            var deps = new List<DependencyInfo>
            {
                new("Stripe.net", "45.0.0", "45.0.0", DependencyKind.Direct, ResolutionStatus.Resolved, "net8.0", "stripe", "Fake.csproj")
            };

            var usages = await _analyzer.AnalyzeProjectSourcesAsync(project, deps);
            Assert.NotEmpty(usages);

            var changes = _registry.GetChangesForProvider("stripe");
            var findings = _impactEngine.CorrelateImpacts(deps, usages, changes);

            // False positive control: Because version 45.0.0 is >= 44.0.0, zero breaking findings should be emitted!
            Assert.Empty(findings);
        }
        finally
        {
            Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public async Task EdgeCase_OpenAiMigration_DetectsLegacyVsModernApi()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "Argus_Accuracy_OpenAI_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            // Legacy OpenAI 1.x code calling OpenAIClient
            var legacyCode = """
            using OpenAI;

            namespace MyApp;

            public class AiHelper
            {
                private readonly OpenAIClient _client = new OpenAIClient();

                public void Query()
                {
                    // Direct reference to OpenAIClient
                }
            }
            """;

            await File.WriteAllTextAsync(Path.Combine(tempDir, "AiHelper.cs"), legacyCode);

            var project = new DiscoveredProject("AiTest", "Fake.csproj", tempDir, new[] { "net8.0" }, Array.Empty<string>());
            var legacyDeps = new List<DependencyInfo>
            {
                new("OpenAI", "1.1.0", "1.1.0", DependencyKind.Direct, ResolutionStatus.Resolved, "net8.0", "openai", "Fake.csproj")
            };

            var usages = await _analyzer.AnalyzeProjectSourcesAsync(project, legacyDeps);
            var changes = _registry.GetChangesForProvider("openai");

            var findings = _impactEngine.CorrelateImpacts(legacyDeps, usages, changes);
            Assert.NotEmpty(findings);
            Assert.Contains(findings, f => f.Change.ChangeId == "OPENAI-2024-001");
        }
        finally
        {
            Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public async Task EdgeCase_SourceLocation_AccuratelyReportsLineAndFile()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "Argus_Accuracy_Location_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            var code = """
            using Stripe;

            namespace MyApp;

            public class LineTester
            {
                // Line 8: Object creation
                private readonly PaymentIntentService _service = new PaymentIntentService();
            }
            """;

            await File.WriteAllTextAsync(Path.Combine(tempDir, "LineTester.cs"), code);

            var project = new DiscoveredProject("LocationTest", "Fake.csproj", tempDir, new[] { "net8.0" }, Array.Empty<string>());
            var deps = new List<DependencyInfo>
            {
                new("Stripe.net", "43.0.0", "43.0.0", DependencyKind.Direct, ResolutionStatus.Resolved, "net8.0", "stripe", "Fake.csproj")
            };

            var usages = await _analyzer.AnalyzeProjectSourcesAsync(project, deps);
            var objCreation = Assert.Single(usages.Where(u => u.EvidenceKind == EvidenceKind.ObjectCreation));

            Assert.Equal("LineTester.cs", objCreation.Location.FilePath);
            Assert.Equal(8, objCreation.Location.StartLine);
        }
        finally
        {
            Directory.Delete(tempDir, true);
        }
    }
}
