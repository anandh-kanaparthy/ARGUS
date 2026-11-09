using System.Diagnostics;
using System.Reflection;
using ContractGuard.Core.Models;
using ContractGuard.DependencyScanner;
using ContractGuard.Engine.Impact;
using ContractGuard.Engine.Intelligence;
using ContractGuard.Engine.Registry;
using ContractGuard.Engine.Reporting;
using ContractGuard.ProjectDiscovery;
using ContractGuard.RoslynAnalyzer;

namespace ContractGuard.Engine;

public class ContractGuardEngine
{
    private readonly IProjectDiscoveryService _projectDiscovery;
    private readonly IDependencyScanner _dependencyScanner;
    private readonly ISourceAnalyzer _sourceAnalyzer;
    private readonly IChangeRegistry _changeRegistry;
    private readonly IImpactCorrelationEngine _impactEngine;
    private readonly IAutonomousIntelligenceEngine _intelligenceEngine;
    private readonly ICandidateManager _candidateManager;

    public ContractGuardEngine(
        IProjectDiscoveryService? projectDiscovery = null,
        IDependencyScanner? dependencyScanner = null,
        ISourceAnalyzer? sourceAnalyzer = null,
        IChangeRegistry? changeRegistry = null,
        IImpactCorrelationEngine? impactEngine = null,
        IAutonomousIntelligenceEngine? intelligenceEngine = null,
        ICandidateManager? candidateManager = null)
    {
        _projectDiscovery = projectDiscovery ?? new ProjectDiscoveryService();
        _dependencyScanner = dependencyScanner ?? new NuGetDependencyScanner();
        _sourceAnalyzer = sourceAnalyzer ?? new RoslynSourceAnalyzer();
        _changeRegistry = changeRegistry ?? new ChangeRegistry();
        _impactEngine = impactEngine ?? new ImpactCorrelationEngine();
        _intelligenceEngine = intelligenceEngine ?? new AutonomousIntelligenceEngine();
        _candidateManager = candidateManager ?? new CandidateManager();
    }

    public IAutonomousIntelligenceEngine IntelligenceEngine => _intelligenceEngine;
    public ICandidateManager CandidateManager => _candidateManager;

    public Task<IntelligenceSyncReport> SyncRegistryAsync(IntelligenceSyncOptions options, CancellationToken cancellationToken = default)
    {
        return _intelligenceEngine.SyncAsync(options, cancellationToken);
    }

    public IReadOnlyList<ProviderSourceDefinition> GetRegistrySources(string? providerFilter = null)
    {
        return _intelligenceEngine.GetAllSources(providerFilter);
    }

    public SourceTrackingState GetSourceTrackingState()
    {
        return _intelligenceEngine.GetSourceTrackingState();
    }

    public UpstreamChange? InspectChange(string changeId)
    {
        return _changeRegistry.GetChangeById(changeId) ?? _candidateManager.InspectCandidate(changeId);
    }

    public bool VerifyCandidate(string changeId, string? notes = null)
    {
        return _candidateManager.VerifyCandidate(changeId, notes);
    }

    public async Task<CompatibilityReport> ExecuteScanAsync(string targetPath, CancellationToken cancellationToken = default)
    {
        var stopwatch = Stopwatch.StartNew();
        var allWarnings = new List<string>();

        // 1. Discover projects in target path
        var projects = await _projectDiscovery.DiscoverProjectsAsync(targetPath, cancellationToken);
        if (projects.Count == 0)
        {
            allWarnings.Add($"No .csproj or .sln projects found in '{targetPath}'.");
        }

        // 2. Scan dependencies across all projects
        var allDependencies = new List<DependencyInfo>();
        foreach (var project in projects)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var inventory = await _dependencyScanner.ScanDependenciesAsync(project, cancellationToken);
            allDependencies.AddRange(inventory.Dependencies);
            allWarnings.AddRange(inventory.Warnings);
        }

        // 3. Perform Roslyn source analysis
        var allUsages = new List<SdkUsageEvidence>();
        foreach (var project in projects)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var usages = await _sourceAnalyzer.AnalyzeProjectSourcesAsync(project, allDependencies, cancellationToken);
            allUsages.AddRange(usages);
        }

        // 4. Retrieve upstream changes
        var changes = _changeRegistry.GetAllChanges();

        // 5. Correlate impacts and calculate confidence
        var findings = _impactEngine.CorrelateImpacts(allDependencies, allUsages, changes);

        stopwatch.Stop();

        // 6. Compute summary
        var directCount = allDependencies.Count(d => d.DependencyKind == DependencyKind.Direct);
        var transitiveCount = allDependencies.Count(d => d.DependencyKind == DependencyKind.Transitive);

        var findingsByConfidence = findings
            .GroupBy(f => f.Confidence.ToString())
            .ToDictionary(g => g.Key, g => g.Count());

        var findingsBySeverity = findings
            .GroupBy(f => f.Severity.ToString())
            .ToDictionary(g => g.Key, g => g.Count());

        var summary = new ScanSummary(
            TotalProjects: projects.Count,
            TotalDependencies: allDependencies.Count,
            TotalDirectDependencies: directCount,
            TotalTransitiveDependencies: transitiveCount,
            TotalSdkUsagesFound: allUsages.Count,
            TotalFindings: findings.Count,
            FindingsByConfidence: findingsByConfidence,
            FindingsBySeverity: findingsBySeverity
        );

        var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0";
        var metadata = new ScannerMetadata(
            ScannerName: "ARGUS",
            ScannerVersion: version,
            ScanTimestampUtc: DateTimeOffset.UtcNow,
            ScanDurationMs: stopwatch.ElapsedMilliseconds,
            TargetPath: Path.GetFullPath(targetPath)
        );

        return new CompatibilityReport(
            Metadata: metadata,
            Projects: projects,
            Dependencies: allDependencies,
            SdkUsages: allUsages,
            Findings: findings,
            Summary: summary,
            Warnings: allWarnings
        );
    }

    public RegistryValidationResult ValidateRegistry(string? directoryPath = null)
    {
        return _changeRegistry.ValidateRegistry(directoryPath);
    }

    public string FormatTerminalReport(CompatibilityReport report) => TerminalReportFormatter.Format(report);

    public string FormatJsonReport(CompatibilityReport report) => JsonReportFormatter.Format(report);

    public string FormatSarifReport(CompatibilityReport report) => SarifReportFormatter.Format(report);

    public string FormatPrSummary(CompatibilityReport report) => PrSummaryFormatter.Format(report);
}
