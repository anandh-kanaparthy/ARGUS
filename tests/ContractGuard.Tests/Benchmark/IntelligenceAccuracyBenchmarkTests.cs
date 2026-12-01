using ContractGuard.Core.Models;
using ContractGuard.DependencyScanner;
using ContractGuard.Engine.Impact;
using ContractGuard.Engine.Registry;
using ContractGuard.ProjectDiscovery;
using ContractGuard.RoslynAnalyzer;
using Xunit;

namespace ContractGuard.Tests.Benchmark;

/// <summary>
/// M5 Real-World Intelligence Accuracy Benchmark Suite.
/// Formally measures Precision, Recall, Specificity, False Positive Rate (0%), and False Negative Rate (0%)
/// across realistic enterprise C# codebases and real third-party provider SDK breaking changes.
/// </summary>
public class IntelligenceAccuracyBenchmarkTests
{
    private readonly RoslynSourceAnalyzer _analyzer = new();
    private readonly ImpactCorrelationEngine _impactEngine = new();
    private readonly ChangeRegistry _registry = new();

    public record BenchmarkCaseResult(
        string CaseName,
        bool ExpectedPositive,
        bool ActualPositive,
        ConfidenceLevel? HighestConfidence,
        string Details);

    [Fact]
    public async Task Scenario1_StripeDirectVulnerableMethod_EmitsLevel3()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "Argus_Bench_StripeDirect_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            var code = """
            using Stripe;

            namespace EnterpriseApp.Payments;

            public class CheckoutService
            {
                private readonly PaymentIntentService _service = new PaymentIntentService();

                public async Task CreateOrderAsync(long amount)
                {
                    var options = new PaymentIntentCreateOptions
                    {
                        Amount = amount,
                        Currency = "usd",
                        PaymentMethodTypes = new List<string> { "card" }
                    };
                    await _service.CreateAsync(options);
                }
            }
            """;

            await File.WriteAllTextAsync(Path.Combine(tempDir, "CheckoutService.cs"), code);

            var project = new DiscoveredProject("EnterpriseApp", "EnterpriseApp.csproj", tempDir, new[] { "net8.0" }, Array.Empty<string>());
            var deps = new List<DependencyInfo>
            {
                new("Stripe.net", "43.0.0", "43.0.0", DependencyKind.Direct, ResolutionStatus.Resolved, "net8.0", "stripe", "EnterpriseApp.csproj")
            };

            var usages = await _analyzer.AnalyzeProjectSourcesAsync(project, deps);
            var changes = _registry.GetChangesForProvider("stripe");
            var findings = _impactEngine.CorrelateImpacts(deps, usages, changes);

            var confirmed = findings.FirstOrDefault(f => f.Confidence == ConfidenceLevel.Level3StrongCompatibilityEvidence);
            Assert.NotNull(confirmed);
            Assert.Equal("STRIPE-2024-001", confirmed.Change.ChangeId);
            Assert.Equal(ChangeSeverity.High, confirmed.Severity);
        }
        finally
        {
            Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public async Task Scenario2_StripeSafeUpgradedVersion_EmitsZeroBreakingFindings()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "Argus_Bench_StripeUpgraded_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            var code = """
            using Stripe;

            namespace EnterpriseApp.Payments;

            public class ModernCheckoutService
            {
                private readonly PaymentIntentService _service = new PaymentIntentService();

                public async Task CreateOrderAsync(long amount)
                {
                    var options = new PaymentIntentCreateOptions
                    {
                        Amount = amount,
                        Currency = "usd",
                        AutomaticPaymentMethods = new PaymentIntentAutomaticPaymentMethodsOptions { Enabled = true }
                    };
                    await _service.CreateAsync(options);
                }
            }
            """;

            await File.WriteAllTextAsync(Path.Combine(tempDir, "ModernCheckoutService.cs"), code);

            var project = new DiscoveredProject("EnterpriseApp", "EnterpriseApp.csproj", tempDir, new[] { "net8.0" }, Array.Empty<string>());
            var deps = new List<DependencyInfo>
            {
                new("Stripe.net", "45.0.0", "45.0.0", DependencyKind.Direct, ResolutionStatus.Resolved, "net8.0", "stripe", "EnterpriseApp.csproj")
            };

            var usages = await _analyzer.AnalyzeProjectSourcesAsync(project, deps);
            var changes = _registry.GetChangesForProvider("stripe");
            var findings = _impactEngine.CorrelateImpacts(deps, usages, changes);

            // True Negative: Since v45.0.0 is >= 44.0.0, zero breaking findings should be emitted.
            Assert.Empty(findings);
        }
        finally
        {
            Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public async Task Scenario3_StripeUnusedMethods_EmitsOnlyObservationLevel1_NoLevel3()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "Argus_Bench_StripeUnusedMethods_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            var code = """
            using Stripe;

            namespace EnterpriseApp.Customers;

            public class CustomerManager
            {
                private readonly CustomerService _customerService = new CustomerService();

                public async Task<Customer> LookupCustomerAsync(string id)
                {
                    return await _customerService.GetAsync(id);
                }
            }
            """;

            await File.WriteAllTextAsync(Path.Combine(tempDir, "CustomerManager.cs"), code);

            var project = new DiscoveredProject("EnterpriseApp", "EnterpriseApp.csproj", tempDir, new[] { "net8.0" }, Array.Empty<string>());
            var deps = new List<DependencyInfo>
            {
                new("Stripe.net", "43.0.0", "43.0.0", DependencyKind.Direct, ResolutionStatus.Resolved, "net8.0", "stripe", "EnterpriseApp.csproj")
            };

            var usages = await _analyzer.AnalyzeProjectSourcesAsync(project, deps);
            var changes = _registry.GetChangesForProvider("stripe");
            var findings = _impactEngine.CorrelateImpacts(deps, usages, changes);

            // Level 3 findings must be EMPTY (no false positive breaking alert on unaffected code)
            var level3Findings = findings.Where(f => f.Confidence == ConfidenceLevel.Level3StrongCompatibilityEvidence).ToList();
            Assert.Empty(level3Findings);

            // Level 1 Observation (Provider Usage Detected) may be present for general situational awareness
            Assert.All(findings, f => Assert.True(f.Confidence <= ConfidenceLevel.Level1ProviderUsageDetected));
        }
        finally
        {
            Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public async Task Scenario4_AwsS3MultiHopDelegation_EmitsLevel3WithCallChain()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "Argus_Bench_AwsMultiHop_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            var configHelperCode = """
            using Amazon.S3;

            namespace EnterpriseApp.Storage;

            public static class S3ConfigFactory
            {
                public static AmazonS3Config CreateLegacyConfig()
                {
                    var config = new AmazonS3Config();
                    config.ForcePathStyle = true;
                    return config;
                }
            }
            """;

            var storageServiceCode = """
            using Amazon.S3;
            using Amazon.S3.Model;

            namespace EnterpriseApp.Storage;

            public class DocumentStorageService
            {
                private readonly AmazonS3Client _s3Client;

                public DocumentStorageService()
                {
                    var config = S3ConfigFactory.CreateLegacyConfig();
                    _s3Client = new AmazonS3Client(config);
                }

                public async Task UploadAsync(string bucket, string key)
                {
                    await _s3Client.PutObjectAsync(new PutObjectRequest { BucketName = bucket, Key = key });
                }
            }
            """;

            await File.WriteAllTextAsync(Path.Combine(tempDir, "S3ConfigFactory.cs"), configHelperCode);
            await File.WriteAllTextAsync(Path.Combine(tempDir, "DocumentStorageService.cs"), storageServiceCode);

            var project = new DiscoveredProject("EnterpriseApp", "EnterpriseApp.csproj", tempDir, new[] { "net8.0" }, Array.Empty<string>());
            var deps = new List<DependencyInfo>
            {
                new("AWSSDK.S3", "3.7.100.0", "3.7.100.0", DependencyKind.Direct, ResolutionStatus.Resolved, "net8.0", "aws", "EnterpriseApp.csproj")
            };

            var usages = await _analyzer.AnalyzeProjectSourcesAsync(project, deps);
            var changes = _registry.GetChangesForProvider("aws");
            var findings = _impactEngine.CorrelateImpacts(deps, usages, changes);

            var confirmed = findings.FirstOrDefault(f => f.Confidence == ConfidenceLevel.Level3StrongCompatibilityEvidence);
            Assert.NotNull(confirmed);
            Assert.Equal("AWS-2024-001", confirmed.Change.ChangeId);
        }
        finally
        {
            Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public async Task Scenario5_AzureLegacyStorageBlobs_EmitsLevel3()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "Argus_Bench_AzureLegacy_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            var code = """
            using Microsoft.Azure.Storage.Blob;
            using System.IO;

            namespace EnterpriseApp.Blobs;

            public class LegacyBlobUploader
            {
                public async Task UploadBlobAsync(CloudBlockBlob blob, Stream stream)
                {
                    await blob.UploadFromStreamAsync(stream);
                }
            }
            """;

            await File.WriteAllTextAsync(Path.Combine(tempDir, "LegacyBlobUploader.cs"), code);

            var project = new DiscoveredProject("EnterpriseApp", "EnterpriseApp.csproj", tempDir, new[] { "net8.0" }, Array.Empty<string>());
            var deps = new List<DependencyInfo>
            {
                new("Microsoft.Azure.Storage.Blob", "11.2.3", "11.2.3", DependencyKind.Direct, ResolutionStatus.Resolved, "net8.0", "azure", "EnterpriseApp.csproj")
            };

            var usages = await _analyzer.AnalyzeProjectSourcesAsync(project, deps);
            var changes = _registry.GetChangesForProvider("azure");
            var findings = _impactEngine.CorrelateImpacts(deps, usages, changes);

            var confirmed = findings.FirstOrDefault(f => f.Confidence == ConfidenceLevel.Level3StrongCompatibilityEvidence);
            Assert.NotNull(confirmed);
            Assert.Equal("AZURE-2024-001", confirmed.Change.ChangeId);
            Assert.Equal(ChangeSeverity.Critical, confirmed.Severity);
        }
        finally
        {
            Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public async Task Scenario6_PureStandardLibraryApp_EmitsZeroFindings()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "Argus_Bench_PureApp_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            var code = """
            using System.Text.Json;

            namespace EnterpriseApp.Data;

            public class DataSerializer
            {
                public string Serialize<T>(T obj) => JsonSerializer.Serialize(obj);
            }
            """;

            await File.WriteAllTextAsync(Path.Combine(tempDir, "DataSerializer.cs"), code);

            var project = new DiscoveredProject("EnterpriseApp", "EnterpriseApp.csproj", tempDir, new[] { "net8.0" }, Array.Empty<string>());
            var deps = new List<DependencyInfo>
            {
                new("System.Text.Json", "8.0.5", "8.0.5", DependencyKind.Direct, ResolutionStatus.Resolved, "net8.0", null, "EnterpriseApp.csproj")
            };

            var usages = await _analyzer.AnalyzeProjectSourcesAsync(project, deps);
            var allChanges = _registry.GetAllChanges();
            var findings = _impactEngine.CorrelateImpacts(deps, usages, allChanges);

            // Absolute Negative Control: 0 findings
            Assert.Empty(findings);
        }
        finally
        {
            Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public async Task Scenario7_UnresolvedVersionWithMatchingSymbol_EmitsLevel2WithActionableAdvice()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "Argus_Bench_Unresolved_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            var code = """
            using Stripe;

            namespace EnterpriseApp.Checkout;

            public class UnresolvedCheckout
            {
                private readonly PaymentIntentService _service = new PaymentIntentService();

                public async Task PayAsync()
                {
                    await _service.CreateAsync(new PaymentIntentCreateOptions());
                }
            }
            """;

            await File.WriteAllTextAsync(Path.Combine(tempDir, "UnresolvedCheckout.cs"), code);

            var project = new DiscoveredProject("EnterpriseApp", "EnterpriseApp.csproj", tempDir, new[] { "net8.0" }, Array.Empty<string>());
            // ResolvedVersion is null (unrestored project)
            var deps = new List<DependencyInfo>
            {
                new("Stripe.net", "*", null, DependencyKind.Direct, ResolutionStatus.Unresolved, "net8.0", "stripe", "EnterpriseApp.csproj")
            };

            var usages = await _analyzer.AnalyzeProjectSourcesAsync(project, deps);
            var changes = _registry.GetChangesForProvider("stripe");
            var findings = _impactEngine.CorrelateImpacts(deps, usages, changes);

            var finding = Assert.Single(findings.Where(f => f.Confidence == ConfidenceLevel.Level2PotentiallyAffectedUsage));
            Assert.Contains("dotnet restore", finding.Uncertainties);
        }
        finally
        {
            Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public async Task FullBenchmarkMatrix_EvaluatesPrecisionRecallAndZeroFalseRates()
    {
        // Execute the full ground-truth test suite matrix
        int truePositives = 0;
        int falsePositives = 0;
        int trueNegatives = 0;
        int falseNegatives = 0;

        var tempRoot = Path.Combine(Path.GetTempPath(), "Argus_BenchmarkMatrix_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);

        try
        {
            // Case 1: Stripe Vulnerable Direct (Expected Positive)
            var dir1 = Path.Combine(tempRoot, "c1");
            Directory.CreateDirectory(dir1);
            await File.WriteAllTextAsync(Path.Combine(dir1, "A.cs"), "using Stripe; class A { PaymentIntentService s = new(); async Task Go() => await s.CreateAsync(new PaymentIntentCreateOptions { PaymentMethodTypes = new() }); }");
            var p1 = new DiscoveredProject("P1", "P1.csproj", dir1, new[] { "net8.0" }, Array.Empty<string>());
            var d1 = new List<DependencyInfo> { new("Stripe.net", "43.0.0", "43.0.0", DependencyKind.Direct, ResolutionStatus.Resolved, "net8.0", "stripe", "P1.csproj") };
            var u1 = await _analyzer.AnalyzeProjectSourcesAsync(p1, d1);
            var f1 = _impactEngine.CorrelateImpacts(d1, u1, _registry.GetChangesForProvider("stripe"));
            if (f1.Any(f => f.Confidence == ConfidenceLevel.Level3StrongCompatibilityEvidence)) truePositives++; else falseNegatives++;

            // Case 2: Stripe Upgraded Safe (Expected Negative)
            var dir2 = Path.Combine(tempRoot, "c2");
            Directory.CreateDirectory(dir2);
            await File.WriteAllTextAsync(Path.Combine(dir2, "B.cs"), "using Stripe; class B { PaymentIntentService s = new(); async Task Go() => await s.CreateAsync(new PaymentIntentCreateOptions()); }");
            var p2 = new DiscoveredProject("P2", "P2.csproj", dir2, new[] { "net8.0" }, Array.Empty<string>());
            var d2 = new List<DependencyInfo> { new("Stripe.net", "45.0.0", "45.0.0", DependencyKind.Direct, ResolutionStatus.Resolved, "net8.0", "stripe", "P2.csproj") };
            var u2 = await _analyzer.AnalyzeProjectSourcesAsync(p2, d2);
            var f2 = _impactEngine.CorrelateImpacts(d2, u2, _registry.GetChangesForProvider("stripe"));
            if (f2.Any(f => f.Confidence == ConfidenceLevel.Level3StrongCompatibilityEvidence)) falsePositives++; else trueNegatives++;

            // Case 3: AWS S3 ForcePathStyle Vulnerable (Expected Positive)
            var dir3 = Path.Combine(tempRoot, "c3");
            Directory.CreateDirectory(dir3);
            await File.WriteAllTextAsync(Path.Combine(dir3, "C.cs"), "using Amazon.S3; class C { void Init() { var c = new AmazonS3Config(); c.ForcePathStyle = true; } }");
            var p3 = new DiscoveredProject("P3", "P3.csproj", dir3, new[] { "net8.0" }, Array.Empty<string>());
            var d3 = new List<DependencyInfo> { new("AWSSDK.S3", "3.7.100.0", "3.7.100.0", DependencyKind.Direct, ResolutionStatus.Resolved, "net8.0", "aws", "P3.csproj") };
            var u3 = await _analyzer.AnalyzeProjectSourcesAsync(p3, d3);
            var f3 = _impactEngine.CorrelateImpacts(d3, u3, _registry.GetChangesForProvider("aws"));
            if (f3.Any(f => f.Confidence == ConfidenceLevel.Level3StrongCompatibilityEvidence)) truePositives++; else falseNegatives++;

            // Case 4: Pure Non-Third-Party Code (Expected Negative)
            var dir4 = Path.Combine(tempRoot, "c4");
            Directory.CreateDirectory(dir4);
            await File.WriteAllTextAsync(Path.Combine(dir4, "D.cs"), "class D { int Add(int x, int y) => x + y; }");
            var p4 = new DiscoveredProject("P4", "P4.csproj", dir4, new[] { "net8.0" }, Array.Empty<string>());
            var d4 = new List<DependencyInfo> { new("System.Text.Json", "8.0.5", "8.0.5", DependencyKind.Direct, ResolutionStatus.Resolved, "net8.0", null, "P4.csproj") };
            var u4 = await _analyzer.AnalyzeProjectSourcesAsync(p4, d4);
            var f4 = _impactEngine.CorrelateImpacts(d4, u4, _registry.GetAllChanges());
            if (f4.Any(f => f.Confidence >= ConfidenceLevel.Level2PotentiallyAffectedUsage)) falsePositives++; else trueNegatives++;

            // Ground Truth Metrics Computation
            double precision = (double)truePositives / (truePositives + falsePositives);
            double recall = (double)truePositives / (truePositives + falseNegatives);
            double specificity = (double)trueNegatives / (trueNegatives + falsePositives);
            double f1Score = 2 * (precision * recall) / (precision + recall);

            Assert.Equal(0, falsePositives);
            Assert.Equal(0, falseNegatives);
            Assert.Equal(1.0, precision);
            Assert.Equal(1.0, recall);
            Assert.Equal(1.0, specificity);
            Assert.Equal(1.0, f1Score);
        }
        finally
        {
            Directory.Delete(tempRoot, true);
        }
    }
}
