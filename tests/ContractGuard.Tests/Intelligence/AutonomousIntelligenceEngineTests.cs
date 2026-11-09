using System.Text.Json;
using ContractGuard.Core.Models;
using ContractGuard.Engine.Intelligence;
using ContractGuard.Engine.Intelligence.Adapters;
using Xunit;

namespace ContractGuard.Tests.Intelligence;

public class AutonomousIntelligenceEngineTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _candidateDir;
    private readonly string _productionDir;
    private readonly string _stateFilePath;

    private static readonly JsonSerializerOptions IndentedJsonOptions = new() { WriteIndented = true };

    public AutonomousIntelligenceEngineTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "ArgusSyncTests_" + Guid.NewGuid().ToString("N"));
        _candidateDir = Path.Combine(_tempDir, "candidates");
        _productionDir = Path.Combine(_tempDir, "changes");
        _stateFilePath = Path.Combine(_tempDir, "sources.json");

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

    private static string CreateSampleStripeGitHubReleasesJson()
    {
        var releases = new[]
        {
            new
            {
                tag_name = "v44.0.0",
                name = "Stripe.net 44.0.0 Breaking Changes",
                body = "Breaking change: PaymentMethodTypes manual array is deprecated in favor of automatic payment methods on PaymentIntentService.CreateAsync. Please migrate to AutomaticPaymentMethods.",
                published_at = "2024-04-10T12:00:00Z",
                html_url = "https://github.com/stripe/stripe-dotnet/releases/tag/v44.0.0"
            }
        };

        return JsonSerializer.Serialize(releases);
    }

    [Fact]
    public async Task SyncAsync_WithMockFixtures_DiscoversAndWritesCandidates()
    {
        var fetcher = new OfflineFixtureEvidenceFetcher();
        fetcher.RegisterFixture("stripe-dotnet-releases", CreateSampleStripeGitHubReleasesJson());

        var engine = new AutonomousIntelligenceEngine(
            adapters: new[] { new StripeSourceAdapter() },
            fetcher: fetcher,
            candidateDir: _candidateDir,
            productionDir: _productionDir,
            stateFilePath: _stateFilePath
        );

        var options = new IntelligenceSyncOptions(
            DryRun: false,
            ProviderFilter: "stripe",
            CandidateDir: _candidateDir,
            ProductionDir: _productionDir,
            StateFilePath: _stateFilePath
        );

        var report = await engine.SyncAsync(options);

        Assert.True(report.SourcesChecked >= 1);
        Assert.True(report.CandidatesDiscovered >= 1);
        Assert.True(report.CandidatesWritten >= 1);
        Assert.True(File.Exists(Path.Combine(_candidateDir, "stripe.json")));
        Assert.True(File.Exists(_stateFilePath));
    }

    [Fact]
    public async Task SyncAsync_SubsequentExecution_IdenticalHash_SkipsDuplicates()
    {
        var fetcher = new OfflineFixtureEvidenceFetcher();
        var jsonContent = CreateSampleStripeGitHubReleasesJson();
        fetcher.RegisterFixture("stripe-dotnet-releases", jsonContent);

        var engine = new AutonomousIntelligenceEngine(
            adapters: new[] { new StripeSourceAdapter() },
            fetcher: fetcher,
            candidateDir: _candidateDir,
            productionDir: _productionDir,
            stateFilePath: _stateFilePath
        );

        var options = new IntelligenceSyncOptions(
            DryRun: false,
            ProviderFilter: "stripe",
            CandidateDir: _candidateDir,
            ProductionDir: _productionDir,
            StateFilePath: _stateFilePath
        );

        // Run 1: Ingests new candidates
        var report1 = await engine.SyncAsync(options);
        Assert.True(report1.CandidatesWritten >= 1);

        // Run 2: Content is identical, should skip duplicates
        var report2 = await engine.SyncAsync(options);
        Assert.Equal(0, report2.CandidatesWritten);
        Assert.True(report2.DuplicatesSkipped >= 1);
    }

    [Fact]
    public async Task SyncAsync_DryRunMode_DoesNotWriteFilesToDisk()
    {
        var fetcher = new OfflineFixtureEvidenceFetcher();
        fetcher.RegisterFixture("stripe-dotnet-releases", CreateSampleStripeGitHubReleasesJson());

        var emptyCandidateDir = Path.Combine(_tempDir, "dryrun-candidates");
        var emptyStatePath = Path.Combine(_tempDir, "dryrun-sources.json");

        var engine = new AutonomousIntelligenceEngine(
            adapters: new[] { new StripeSourceAdapter() },
            fetcher: fetcher,
            candidateDir: emptyCandidateDir,
            productionDir: _productionDir,
            stateFilePath: emptyStatePath
        );

        var options = new IntelligenceSyncOptions(
            DryRun: true,
            ProviderFilter: "stripe",
            CandidateDir: emptyCandidateDir,
            ProductionDir: _productionDir,
            StateFilePath: emptyStatePath
        );

        var report = await engine.SyncAsync(options);

        Assert.True(report.CandidatesDiscovered >= 1);
        Assert.False(Directory.Exists(emptyCandidateDir));
        Assert.False(File.Exists(emptyStatePath));
    }

    [Fact]
    public void CandidateManager_PromoteCandidateToVerified_TransfersToProduction()
    {
        // Seed candidate file
        var candidate = new UpstreamChange(
            ChangeId: "STRIPE-2024-CAND01",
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
            SourceUrl: "https://docs.stripe.com/upgrades",
            PublishedAt: "2024-04-10",
            EffectiveAt: null,
            VerifiedAt: null,
            Status: ChangeVerificationStatus.Candidate,
            PackageId: "Stripe.net"
        );

        var candidateFile = Path.Combine(_candidateDir, "stripe.json");
        File.WriteAllText(candidateFile, JsonSerializer.Serialize(new[] { candidate }, IndentedJsonOptions));

        var manager = new CandidateManager(_candidateDir, _productionDir);

        // 1. Inspect candidate
        var found = manager.InspectCandidate("STRIPE-2024-CAND01");
        Assert.NotNull(found);
        Assert.Equal(ChangeVerificationStatus.Candidate, found.Status);

        // 2. Promote to verified
        var promoted = manager.VerifyCandidate("STRIPE-2024-CAND01", "Manual human review verified against docs.stripe.com");
        Assert.True(promoted);

        // 3. Verify removed from candidate store
        var candidateCheck = manager.InspectCandidate("STRIPE-2024-CAND01");
        Assert.Null(candidateCheck);

        // 4. Verify present in production store with Verified status
        var prodFile = Path.Combine(_productionDir, "stripe.json");
        Assert.True(File.Exists(prodFile));
        var prodJson = File.ReadAllText(prodFile);
        var prodChanges = JsonSerializer.Deserialize<List<UpstreamChange>>(prodJson);
        Assert.NotNull(prodChanges);
        var verifiedChange = prodChanges.FirstOrDefault(c => c.ChangeId == "STRIPE-2024-CAND01");
        Assert.NotNull(verifiedChange);
        Assert.Equal(ChangeVerificationStatus.Verified, verifiedChange.Status);
        Assert.NotNull(verifiedChange.VerifiedAt);
        Assert.Contains("Manual human review verified", verifiedChange.VerificationNotes);
    }
}
