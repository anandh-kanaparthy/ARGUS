using System.Text.Json;
using ContractGuard.Core.Models;
using ContractGuard.Engine.Impact;
using ContractGuard.Engine.Intelligence;
using ContractGuard.Engine.Intelligence.Adapters;
using ContractGuard.RoslynAnalyzer;
using Xunit;

namespace ContractGuard.Tests.Intelligence;

public class ProviderAdaptersAndPipelineTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _candidateDir;
    private readonly string _productionDir;
    private readonly ChangeClassifier _classifier = new();
    private readonly ChangeValidator _validator = new();

    public ProviderAdaptersAndPipelineTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "ArgusPipelineTests_" + Guid.NewGuid().ToString("N"));
        _candidateDir = Path.Combine(_tempDir, "candidates");
        _productionDir = Path.Combine(_tempDir, "changes");

        Directory.CreateDirectory(_candidateDir);
        Directory.CreateDirectory(_productionDir);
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
        }
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task OpenAiSourceAdapter_ParsesBreakingV2Releases()
    {
        var adapter = new OpenAiSourceAdapter();
        var releases = new[]
        {
            new
            {
                tag_name = "v2.0.0",
                name = "OpenAI .NET SDK 2.0.0 Breaking Rewrite",
                body = "Major breaking change: OpenAIClient monolithic client is completely replaced. Use specialized ChatClient for chat completions.",
                published_at = "2024-09-27T10:00:00Z",
                html_url = "https://github.com/openai/openai-dotnet/releases/tag/v2.0.0"
            }
        };

        var evidence = new RawSourceEvidence(
            SourceId: "openai-dotnet-releases",
            ProviderId: "openai",
            SourceUrl: "https://api.github.com/repos/openai/openai-dotnet/releases",
            Content: JsonSerializer.Serialize(releases),
            ContentSha256: "aabbcc112233",
            RetrievedAtUtc: DateTimeOffset.UtcNow,
            DocumentTitle: "OpenAI Releases"
        );

        var changes = await adapter.ParseEvidenceAsync(evidence, _classifier);

        Assert.NotEmpty(changes);
        var change = changes[0];
        Assert.Equal("openai", change.Provider);
        Assert.Equal(ChangeCategory.BreakingChange, change.Category);
        Assert.Equal(ChangeSeverity.Critical, change.Severity);
        Assert.Equal("< 2.0.0", change.AffectedVersionRange);
        Assert.Equal("OpenAIClient.GetChatCompletions", change.AffectedSymbol);

        var val = _validator.ValidateChange(change);
        Assert.True(val.IsValid);
    }

    [Fact]
    public async Task TwilioSourceAdapter_ParsesMessagingComplianceReleases()
    {
        var adapter = new TwilioSourceAdapter();
        var releases = new[]
        {
            new
            {
                tag_name = "v6.0.0",
                name = "Twilio C# 6.0.0 Messaging Service Registration Notice",
                body = "Behavior change: MessageResource.Create now requires messagingServiceSid for 10DLC campaign registration compliance.",
                published_at = "2023-08-31T10:00:00Z",
                html_url = "https://help.twilio.com/articles/1260800720410"
            }
        };

        var evidence = new RawSourceEvidence(
            SourceId: "twilio-csharp-releases",
            ProviderId: "twilio",
            SourceUrl: "https://help.twilio.com/articles/1260800720410",
            Content: JsonSerializer.Serialize(releases),
            ContentSha256: "112233445566",
            RetrievedAtUtc: DateTimeOffset.UtcNow,
            DocumentTitle: "Twilio Notice"
        );

        var changes = await adapter.ParseEvidenceAsync(evidence, _classifier);

        Assert.NotEmpty(changes);
        var change = changes[0];
        Assert.Equal("twilio", change.Provider);
        Assert.Equal(ChangeCategory.AuthenticationChange, change.Category);
        Assert.Equal("MessageResource.Create", change.AffectedSymbol);
        Assert.Equal("messagingServiceSid", change.AffectedField);

        var val = _validator.ValidateChange(change);
        Assert.True(val.IsValid);
    }

    [Fact]
    public async Task AwsSourceAdapter_ParsesS3PathStyleDeprecation()
    {
        var adapter = new AwsSourceAdapter();
        var releases = new[]
        {
            new
            {
                tag_name = "3.7.400.0",
                name = "Amazon S3 Path-Style Deprecation Announcement",
                body = "Deprecation notice: ForcePathStyle on AmazonS3Config and path-style addressing for AmazonS3Client.PutObjectAsync are deprecated in favor of virtual-hosted style.",
                published_at = "2020-09-23T10:00:00Z",
                html_url = "https://aws.amazon.com/blogs/aws/amazon-s3-path-deprecation-plan-the-rest-of-the-story/"
            }
        };

        var evidence = new RawSourceEvidence(
            SourceId: "aws-s3-path-deprecation",
            ProviderId: "aws",
            SourceUrl: "https://aws.amazon.com/blogs/aws/amazon-s3-path-deprecation-plan-the-rest-of-the-story/",
            Content: JsonSerializer.Serialize(releases),
            ContentSha256: "ffaabb112233",
            RetrievedAtUtc: DateTimeOffset.UtcNow,
            DocumentTitle: "AWS S3 Path Deprecation"
        );

        var changes = await adapter.ParseEvidenceAsync(evidence, _classifier);

        Assert.NotEmpty(changes);
        var change = changes[0];
        Assert.Equal("aws", change.Provider);
        Assert.Equal(ChangeCategory.Deprecation, change.Category);
        Assert.Equal("AmazonS3Client.PutObjectAsync", change.AffectedSymbol);
        Assert.Equal("ForcePathStyle", change.AffectedField);

        var val = _validator.ValidateChange(change);
        Assert.True(val.IsValid);
    }

    [Fact]
    public async Task AzureSourceAdapter_ParsesStorageV11Retirement()
    {
        var adapter = new AzureSourceAdapter();
        var releases = new[]
        {
            new
            {
                tag_name = "v12.0.0",
                name = "Azure Storage Legacy SDK Retirement Notice",
                body = "Service retirement: WindowsAzure.Storage and CloudBlockBlob.UploadFromStreamAsync are retired. Migrate to Azure.Storage.Blobs v12.",
                published_at = "2023-03-31T10:00:00Z",
                html_url = "https://learn.microsoft.com/en-us/azure/storage/blobs/storage-quickstart-blobs-dotnet"
            }
        };

        var evidence = new RawSourceEvidence(
            SourceId: "azure-storage-retirement",
            ProviderId: "azure",
            SourceUrl: "https://learn.microsoft.com/en-us/azure/storage/blobs/storage-quickstart-blobs-dotnet",
            Content: JsonSerializer.Serialize(releases),
            ContentSha256: "ccddeeff1122",
            RetrievedAtUtc: DateTimeOffset.UtcNow,
            DocumentTitle: "Azure Storage Retirement"
        );

        var changes = await adapter.ParseEvidenceAsync(evidence, _classifier);

        Assert.NotEmpty(changes);
        var change = changes[0];
        Assert.Equal("azure", change.Provider);
        Assert.Equal(ChangeCategory.ServiceRetirement, change.Category);
        Assert.Equal(ChangeSeverity.Critical, change.Severity);
        Assert.Equal("CloudBlockBlob.UploadFromStreamAsync", change.AffectedSymbol);

        var val = _validator.ValidateChange(change);
        Assert.True(val.IsValid);
    }

    [Fact]
    public async Task EndToEndProviderPipeline_IngestionToImpactCorrelation_ChainValidated()
    {
        // 1. Upstream Evidence Ingestion
        var stripeAdapter = new StripeSourceAdapter();
        var releaseJson = JsonSerializer.Serialize(new[]
        {
            new
            {
                tag_name = "v44.0.0",
                name = "Stripe.net v44.0.0 PaymentMethodTypes Deprecation",
                body = "Breaking deprecation: PaymentMethodTypes on PaymentIntentCreateOptions is deprecated for PaymentIntentService.CreateAsync.",
                published_at = "2024-04-10T00:00:00Z",
                html_url = "https://docs.stripe.com/upgrades#2024-04-10"
            }
        });

        var evidence = new RawSourceEvidence(
            SourceId: "stripe-dotnet-releases",
            ProviderId: "stripe",
            SourceUrl: "https://docs.stripe.com/upgrades#2024-04-10",
            Content: releaseJson,
            ContentSha256: "beef1234cafe",
            RetrievedAtUtc: DateTimeOffset.UtcNow,
            DocumentTitle: "Stripe Upgrades"
        );

        var parsedChanges = await stripeAdapter.ParseEvidenceAsync(evidence, _classifier);
        Assert.Single(parsedChanges);
        var rawChange = parsedChanges[0];

        // 2. Verification
        var val = _validator.ValidateChange(rawChange);
        Assert.True(val.IsValid);

        // 3. Promotion to Production Registry
        var candidateManager = new CandidateManager(_candidateDir, _productionDir);
        var candidateFile = Path.Combine(_candidateDir, "stripe.json");
        File.WriteAllText(candidateFile, JsonSerializer.Serialize(new[] { rawChange }));

        var verified = candidateManager.VerifyCandidate(rawChange.ChangeId, "Automated CI verification");
        Assert.True(verified);

        // 4. Source Code Analysis on Application Code
        var appCode = """
        using System.Collections.Generic;
        using System.Threading.Tasks;
        using Stripe;

        public class OrderCheckoutService
        {
            private readonly PaymentIntentService _service;
            public OrderCheckoutService(PaymentIntentService service) => _service = service;

            public async Task CheckoutAsync()
            {
                var opts = new PaymentIntentCreateOptions
                {
                    Amount = 5000,
                    PaymentMethodTypes = new List<string> { "card" }
                };
                await _service.CreateAsync(opts);
            }
        }
        """;

        var projectDir = Path.Combine(_tempDir, "SampleApp");
        Directory.CreateDirectory(projectDir);
        File.WriteAllText(Path.Combine(projectDir, "OrderCheckoutService.cs"), appCode);

        var project = new DiscoveredProject(
            ProjectName: "SampleApp",
            ProjectFilePath: Path.Combine(projectDir, "SampleApp.csproj"),
            ProjectDirectory: projectDir,
            TargetFrameworks: new[] { "net8.0" },
            ProjectReferences: Array.Empty<string>()
        );

        var dependencies = new List<DependencyInfo>
        {
            new("Stripe.net", "43.0.0", "43.0.0", DependencyKind.Direct, ResolutionStatus.Resolved, "net8.0", "stripe", Path.Combine(projectDir, "SampleApp.csproj"))
        };

        var analyzer = new RoslynSourceAnalyzer();
        var usages = await analyzer.AnalyzeProjectSourcesAsync(project, dependencies);

        // 5. Impact Correlation
        var correlationEngine = new ImpactCorrelationEngine();
        var prodChangeJson = File.ReadAllText(Path.Combine(_productionDir, "stripe.json"));
        var prodChanges = JsonSerializer.Deserialize<List<UpstreamChange>>(prodChangeJson)!;

        var findings = correlationEngine.CorrelateImpacts(dependencies, usages, prodChanges);

        // 6. Verification of End-to-End Result
        Assert.NotEmpty(findings);
        var finding = findings.FirstOrDefault(f => f.Change.ChangeId == rawChange.ChangeId);
        Assert.NotNull(finding);
        Assert.Equal(ConfidenceLevel.Level3StrongCompatibilityEvidence, finding.Confidence);
        Assert.Equal("stripe", finding.InvolvedDependency.Provider);
        Assert.Equal("Stripe.net", finding.InvolvedDependency.PackageId);
        Assert.NotNull(finding.Location);
        Assert.Equal("OrderCheckoutService.cs", Path.GetFileName(finding.Location.FilePath));
    }
}
