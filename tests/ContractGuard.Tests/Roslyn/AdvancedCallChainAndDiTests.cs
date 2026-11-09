using ContractGuard.Core.Models;
using ContractGuard.Engine.Impact;
using ContractGuard.Engine.Registry;
using ContractGuard.Engine.Reporting;
using ContractGuard.RoslynAnalyzer;
using Xunit;

namespace ContractGuard.Tests.Roslyn;

public class AdvancedCallChainAndDiTests : IDisposable
{
    private readonly string _tempDir;
    private readonly RoslynSourceAnalyzer _analyzer = new();

    public AdvancedCallChainAndDiTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "ArgusTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, true);
            }
        }
        catch
        {
            // Ignore cleanup failures on temp dirs
        }
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task AnalyzeProjectSources_DependencyInjection_DetectsRegistrations()
    {
        var code = """
        using Microsoft.Extensions.DependencyInjection;
        using Stripe;
        using Amazon.S3;
        using Azure.Storage.Blobs;

        public static class ServiceRegistration
        {
            public static void ConfigureServices(IServiceCollection services)
            {
                services.AddScoped<PaymentIntentService>();
                services.AddSingleton<IAmazonS3, AmazonS3Client>();
                services.AddTransient<BlobServiceClient>();
            }
        }
        """;

        File.WriteAllText(Path.Combine(_tempDir, "ServiceRegistration.cs"), code);

        var project = new DiscoveredProject(
            ProjectName: "DiTestApp",
            ProjectFilePath: Path.Combine(_tempDir, "DiTestApp.csproj"),
            ProjectDirectory: _tempDir,
            TargetFrameworks: new[] { "net8.0" },
            ProjectReferences: Array.Empty<string>()
        );

        var usages = await _analyzer.AnalyzeProjectSourcesAsync(project, Array.Empty<DependencyInfo>());

        var diUsages = usages.Where(u => u.EvidenceKind == EvidenceKind.DependencyInjectionRegistration).ToList();
        Assert.NotEmpty(diUsages);

        // Stripe DI
        var stripeDi = diUsages.FirstOrDefault(u => u.MatchedSymbol == "PaymentIntentService");
        Assert.NotNull(stripeDi);
        Assert.Equal("stripe", stripeDi.Provider);
        Assert.Equal("Stripe.net", stripeDi.PackageId);

        // AWS DI
        var awsDi = diUsages.FirstOrDefault(u => u.MatchedSymbol == "IAmazonS3" || u.MatchedSymbol == "AmazonS3Client");
        Assert.NotNull(awsDi);
        Assert.Equal("aws", awsDi.Provider);
        Assert.Equal("AWSSDK.S3", awsDi.PackageId);

        // Azure DI
        var azureDi = diUsages.FirstOrDefault(u => u.MatchedSymbol == "BlobServiceClient");
        Assert.NotNull(azureDi);
        Assert.Equal("azure", azureDi.Provider);
        Assert.Equal("Azure.Storage.Blobs", azureDi.PackageId);
    }

    [Fact]
    public async Task AnalyzeProjectSources_ConstructorInjection_ResolvesFieldInvocation()
    {
        var code = """
        using System.Threading.Tasks;
        using Stripe;

        public class PaymentGateway
        {
            private readonly PaymentIntentService _service;

            public PaymentGateway(PaymentIntentService service)
            {
                _service = service;
            }

            public async Task ProcessAsync(PaymentIntentCreateOptions opts)
            {
                await _service.CreateAsync(opts);
            }
        }
        """;

        File.WriteAllText(Path.Combine(_tempDir, "PaymentGateway.cs"), code);

        var project = new DiscoveredProject(
            ProjectName: "CtorTestApp",
            ProjectFilePath: Path.Combine(_tempDir, "CtorTestApp.csproj"),
            ProjectDirectory: _tempDir,
            TargetFrameworks: new[] { "net8.0" },
            ProjectReferences: Array.Empty<string>()
        );

        var usages = await _analyzer.AnalyzeProjectSourcesAsync(project, Array.Empty<DependencyInfo>());

        var methodCall = usages.FirstOrDefault(u => u.EvidenceKind == EvidenceKind.MethodInvocation && u.MatchedSymbol == "PaymentIntentService.CreateAsync");
        Assert.NotNull(methodCall);
        Assert.Equal("stripe", methodCall.Provider);
        Assert.Equal("Stripe.net", methodCall.PackageId);
    }

    [Fact]
    public async Task AnalyzeProjectSources_PrimaryConstructor_ResolvesParameterInvocation()
    {
        var code = """
        using System.Threading.Tasks;
        using Stripe;

        public class ModernPaymentService(PaymentIntentService service)
        {
            public async Task ExecuteAsync(PaymentIntentCreateOptions opts)
            {
                await service.CreateAsync(opts);
            }
        }
        """;

        File.WriteAllText(Path.Combine(_tempDir, "ModernPaymentService.cs"), code);

        var project = new DiscoveredProject(
            ProjectName: "PrimaryCtorApp",
            ProjectFilePath: Path.Combine(_tempDir, "PrimaryCtorApp.csproj"),
            ProjectDirectory: _tempDir,
            TargetFrameworks: new[] { "net8.0" },
            ProjectReferences: Array.Empty<string>()
        );

        var usages = await _analyzer.AnalyzeProjectSourcesAsync(project, Array.Empty<DependencyInfo>());

        var methodCall = usages.FirstOrDefault(u => u.EvidenceKind == EvidenceKind.MethodInvocation && u.MatchedSymbol == "PaymentIntentService.CreateAsync");
        Assert.NotNull(methodCall);
        Assert.Equal("stripe", methodCall.Provider);
    }

    [Fact]
    public async Task AnalyzeProjectSources_InterProceduralCallChaining_DetectsDelegatedCallAndSynthesizesChain()
    {
        var gatewayCode = """
        using System.Threading.Tasks;
        using Stripe;

        namespace MyApp.Services;

        public class PaymentGateway
        {
            private readonly PaymentIntentService _intentService;

            public PaymentGateway(PaymentIntentService intentService)
            {
                _intentService = intentService;
            }

            public async Task<PaymentIntent> ProcessPaymentAsync(PaymentIntentCreateOptions options)
            {
                return await _intentService.CreateAsync(options);
            }
        }
        """;

        var controllerCode = """
        using System.Threading.Tasks;
        using MyApp.Services;
        using Stripe;

        namespace MyApp.Controllers;

        public class CheckoutController
        {
            private readonly PaymentGateway _gateway;

            public CheckoutController(PaymentGateway gateway)
            {
                _gateway = gateway;
            }

            public async Task CompleteCheckoutAsync(PaymentIntentCreateOptions order)
            {
                await _gateway.ProcessPaymentAsync(order);
            }
        }
        """;

        File.WriteAllText(Path.Combine(_tempDir, "PaymentGateway.cs"), gatewayCode);
        File.WriteAllText(Path.Combine(_tempDir, "CheckoutController.cs"), controllerCode);

        var project = new DiscoveredProject(
            ProjectName: "CallChainApp",
            ProjectFilePath: Path.Combine(_tempDir, "CallChainApp.csproj"),
            ProjectDirectory: _tempDir,
            TargetFrameworks: new[] { "net8.0" },
            ProjectReferences: Array.Empty<string>()
        );

        var usages = await _analyzer.AnalyzeProjectSourcesAsync(project, Array.Empty<DependencyInfo>());

        // 1. Direct call in PaymentGateway
        var directCall = usages.FirstOrDefault(u => u.EvidenceKind == EvidenceKind.MethodInvocation && u.MatchedSymbol == "PaymentIntentService.CreateAsync");
        Assert.NotNull(directCall);

        // 2. Delegated call in CheckoutController
        var delegated = usages.FirstOrDefault(u => u.EvidenceKind == EvidenceKind.DelegatedCall);
        Assert.NotNull(delegated);
        Assert.Equal("PaymentIntentService.CreateAsync", delegated.MatchedSymbol);
        Assert.Equal("stripe", delegated.Provider);
        Assert.Equal("Stripe.net", delegated.PackageId);
        Assert.NotNull(delegated.CallChain);
        Assert.Contains("CheckoutController.CompleteCheckoutAsync", delegated.CallChain);
        Assert.Contains("PaymentGateway.ProcessPaymentAsync", delegated.CallChain);
        Assert.Contains("PaymentIntentService.CreateAsync", delegated.CallChain);
    }

    [Fact]
    public async Task AnalyzeProjectSources_AwsS3PathStyleDeprecation_DetectsConfigurationAndCall()
    {
        var code = """
        using System.Threading.Tasks;
        using Amazon.S3;
        using Amazon.S3.Model;

        public class S3StorageService
        {
            public async Task UploadAsync(string bucketName, string key)
            {
                var config = new AmazonS3Config
                {
                    ForcePathStyle = true
                };

                var client = new AmazonS3Client(config);
                var request = new PutObjectRequest
                {
                    BucketName = bucketName,
                    Key = key
                };

                await client.PutObjectAsync(request);
            }
        }
        """;

        File.WriteAllText(Path.Combine(_tempDir, "S3StorageService.cs"), code);

        var project = new DiscoveredProject(
            ProjectName: "AwsTestApp",
            ProjectFilePath: Path.Combine(_tempDir, "AwsTestApp.csproj"),
            ProjectDirectory: _tempDir,
            TargetFrameworks: new[] { "net8.0" },
            ProjectReferences: Array.Empty<string>()
        );

        var usages = await _analyzer.AnalyzeProjectSourcesAsync(project, Array.Empty<DependencyInfo>());

        // Config property access: ForcePathStyle
        var configProp = usages.FirstOrDefault(u => u.EvidenceKind == EvidenceKind.MemberAccess && u.MatchedSymbol.Contains("ForcePathStyle"));
        Assert.NotNull(configProp);
        Assert.Equal("aws", configProp.Provider);
        Assert.Equal("AWSSDK.S3", configProp.PackageId);

        // Method invocation: AmazonS3Client.PutObjectAsync
        var methodCall = usages.FirstOrDefault(u => u.EvidenceKind == EvidenceKind.MethodInvocation && u.MatchedSymbol == "AmazonS3Client.PutObjectAsync");
        Assert.NotNull(methodCall);
        Assert.Equal("aws", methodCall.Provider);
    }

    [Fact]
    public async Task AnalyzeProjectSources_AzureStorageLegacyUpload_DetectsCloudBlockBlob()
    {
        var code = """
        using System.IO;
        using System.Threading.Tasks;
        using Microsoft.Azure.Storage.Blob;

        public class LegacyBlobService
        {
            public async Task SaveBlobAsync(CloudBlockBlob blob, Stream stream)
            {
                await blob.UploadFromStreamAsync(stream);
            }
        }
        """;

        File.WriteAllText(Path.Combine(_tempDir, "LegacyBlobService.cs"), code);

        var project = new DiscoveredProject(
            ProjectName: "AzureTestApp",
            ProjectFilePath: Path.Combine(_tempDir, "AzureTestApp.csproj"),
            ProjectDirectory: _tempDir,
            TargetFrameworks: new[] { "net8.0" },
            ProjectReferences: Array.Empty<string>()
        );

        var usages = await _analyzer.AnalyzeProjectSourcesAsync(project, Array.Empty<DependencyInfo>());

        var methodCall = usages.FirstOrDefault(u => u.EvidenceKind == EvidenceKind.MethodInvocation && u.MatchedSymbol == "CloudBlockBlob.UploadFromStreamAsync");
        Assert.NotNull(methodCall);
        Assert.Equal("azure", methodCall.Provider);
        Assert.Equal("Microsoft.Azure.Storage.Blob", methodCall.PackageId);
    }

    [Fact]
    public void CorrelateImpacts_InterProceduralDelegatedCall_ProducesLevel3FindingWithCallChain()
    {
        var correlationEngine = new ImpactCorrelationEngine();
        var registry = new ChangeRegistry();
        var changes = registry.GetAllChanges();

        var dep = new DependencyInfo(
            PackageId: "Stripe.net",
            RequestedVersion: "43.0.0",
            ResolvedVersion: "43.0.0",
            DependencyKind: DependencyKind.Direct,
            ResolutionStatus: ResolutionStatus.Resolved,
            TargetFramework: "net8.0",
            Provider: "stripe",
            ProjectPath: "/test/Test.csproj"
        );

        var delegatedUsage = new SdkUsageEvidence(
            Provider: "stripe",
            PackageId: "Stripe.net",
            MatchedSymbol: "PaymentIntentService.CreateAsync",
            Namespace: "MyApp.Services",
            TypeName: "PaymentGateway",
            MemberName: "ProcessPaymentAsync",
            EvidenceKind: EvidenceKind.DelegatedCall,
            Location: new SourceLocation("Controllers/CheckoutController.cs", 25, 12, 25, 45),
            CodeSnippet: "await _gateway.ProcessPaymentAsync(order)",
            Detail: "Delegated call to SDK symbol 'PaymentIntentService.CreateAsync'",
            CallChain: "CheckoutController.CompleteCheckoutAsync -> PaymentGateway.ProcessPaymentAsync -> PaymentIntentService.CreateAsync"
        );

        var findings = correlationEngine.CorrelateImpacts(new[] { dep }, new[] { delegatedUsage }, changes);

        var stripeFinding = findings.FirstOrDefault(f => f.Change.ChangeId == "STRIPE-2024-001");
        Assert.NotNull(stripeFinding);
        Assert.Equal(ConfidenceLevel.Level3StrongCompatibilityEvidence, stripeFinding.Confidence);
        Assert.Equal(delegatedUsage.CallChain, stripeFinding.CallChain);
        Assert.NotNull(delegatedUsage.CallChain);
        Assert.Contains("delegation call chain", stripeFinding.EvidenceExplanation);
        Assert.Contains(delegatedUsage.CallChain!, stripeFinding.EvidenceExplanation);
    }

    [Fact]
    public void FormatReports_DisplaysCallChain_InTerminalAndPrSummary()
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
            Summary: "PaymentMethodTypes manual array is deprecated.",
            OldBehavior: "Manual list passed directly.",
            NewBehavior: "Requires AutomaticPaymentMethods.",
            RecommendedAction: "Migrate to AutomaticPaymentMethods.",
            SourceUrl: "https://docs.stripe.com/upgrades",
            PublishedAt: "2024-04-10",
            EffectiveAt: "2024-04-10",
            VerifiedAt: "2024-11-01",
            Status: ChangeVerificationStatus.Verified
        );

        var dep = new DependencyInfo("Stripe.net", "43.0.0", "43.0.0", DependencyKind.Direct, ResolutionStatus.Resolved, "net8.0", "stripe", "/test/Test.csproj");
        var usage = new SdkUsageEvidence(
            "stripe", "Stripe.net", "PaymentIntentService.CreateAsync", "MyApp", "PaymentGateway", "ProcessAsync",
            EvidenceKind.DelegatedCall, new SourceLocation("Controllers/CheckoutController.cs", 25, 12, 25, 45),
            "await _gateway.ProcessAsync()", "Delegated",
            "CheckoutController.Checkout -> PaymentGateway.ProcessAsync -> PaymentIntentService.CreateAsync"
        );

        var finding = new ImpactFinding(
            FindingId: "FIND-TEST01",
            Change: change,
            InvolvedDependency: dep,
            UsageEvidence: usage,
            Confidence: ConfidenceLevel.Level3StrongCompatibilityEvidence,
            Severity: ChangeSeverity.High,
            Title: "STRIPE: PaymentMethodTypes manual array is deprecated.",
            WhyItMatters: "Manual list -> AutomaticPaymentMethods",
            Location: usage.Location,
            EvidenceExplanation: "Call chain traced to PaymentIntentService.CreateAsync",
            Uncertainties: "None",
            RecommendedAction: "Migrate to AutomaticPaymentMethods.",
            OfficialSourceUrl: "https://docs.stripe.com/upgrades",
            CallChain: usage.CallChain
        );

        var report = new CompatibilityReport(
            Metadata: new ScannerMetadata("ARGUS", "1.0.0", DateTimeOffset.UtcNow, 42, "."),
            Projects: new[] { new DiscoveredProject("TestApp", "/test/Test.csproj", "/test", new[] { "net8.0" }, Array.Empty<string>()) },
            Dependencies: new[] { dep },
            SdkUsages: new[] { usage },
            Findings: new[] { finding },
            Summary: new ScanSummary(1, 1, 1, 0, 1, 1, new Dictionary<string, int>(), new Dictionary<string, int>()),
            Warnings: Array.Empty<string>()
        );

        // 1. Verify Terminal Output contains Call Chain
        var terminalOutput = TerminalReportFormatter.Format(report);
        Assert.Contains("Call Chain:  CheckoutController.Checkout -> PaymentGateway.ProcessAsync -> PaymentIntentService.CreateAsync", terminalOutput);

        // 2. Verify PR Summary Output contains Call Chain
        var prSummaryOutput = PrSummaryFormatter.Format(report);
        Assert.Contains("⛓️ <code>CheckoutController.Checkout -> PaymentGateway.ProcessAsync -> PaymentIntentService.CreateAsync</code>", prSummaryOutput);
    }

    [Fact]
    public async Task AnalyzeProjectSources_MultiHopCallChaining_TracesThroughMultipleLayers()
    {
        var gatewayCode = """
        using System.Threading.Tasks;
        using Stripe;

        public class PaymentGateway
        {
            private readonly PaymentIntentService _service;
            public PaymentGateway(PaymentIntentService service) => _service = service;

            public async Task AuthorizeAsync(PaymentIntentCreateOptions opts)
            {
                await _service.CreateAsync(opts);
            }
        }
        """;

        var orderServiceCode = """
        using System.Threading.Tasks;
        using Stripe;

        public class OrderService
        {
            private readonly PaymentGateway _gateway;
            public OrderService(PaymentGateway gateway) => _gateway = gateway;

            public async Task ProcessOrderAsync(PaymentIntentCreateOptions opts)
            {
                await _gateway.AuthorizeAsync(opts);
            }
        }
        """;

        var controllerCode = """
        using System.Threading.Tasks;
        using Stripe;

        public class CheckoutController
        {
            private readonly OrderService _orderService;
            public CheckoutController(OrderService orderService) => _orderService = orderService;

            public async Task CheckoutAsync(PaymentIntentCreateOptions opts)
            {
                await _orderService.ProcessOrderAsync(opts);
            }
        }
        """;

        File.WriteAllText(Path.Combine(_tempDir, "PaymentGateway.cs"), gatewayCode);
        File.WriteAllText(Path.Combine(_tempDir, "OrderService.cs"), orderServiceCode);
        File.WriteAllText(Path.Combine(_tempDir, "CheckoutController.cs"), controllerCode);

        var project = new DiscoveredProject(
            ProjectName: "MultiHopApp",
            ProjectFilePath: Path.Combine(_tempDir, "MultiHopApp.csproj"),
            ProjectDirectory: _tempDir,
            TargetFrameworks: new[] { "net8.0" },
            ProjectReferences: Array.Empty<string>()
        );

        var usages = await _analyzer.AnalyzeProjectSourcesAsync(project, Array.Empty<DependencyInfo>());

        var topLevelDelegated = usages.FirstOrDefault(u =>
            u.EvidenceKind == EvidenceKind.DelegatedCall &&
            u.CallChain != null &&
            u.CallChain.Contains("CheckoutController.CheckoutAsync") &&
            u.CallChain.Contains("OrderService.ProcessOrderAsync") &&
            u.CallChain.Contains("PaymentGateway.AuthorizeAsync") &&
            u.CallChain.Contains("PaymentIntentService.CreateAsync"));

        Assert.NotNull(topLevelDelegated);
        Assert.Equal("PaymentIntentService.CreateAsync", topLevelDelegated.MatchedSymbol);
        Assert.Equal("stripe", topLevelDelegated.Provider);
        Assert.Equal(
            "CheckoutController.CheckoutAsync -> OrderService.ProcessOrderAsync -> PaymentGateway.AuthorizeAsync -> PaymentIntentService.CreateAsync",
            topLevelDelegated.CallChain);
    }
}
