namespace ContractGuard.Core.Models;

public record ScannerMetadata(
    string ScannerName,
    string ScannerVersion,
    DateTimeOffset ScanTimestampUtc,
    long ScanDurationMs,
    string TargetPath
);

public record ScanSummary(
    int TotalProjects,
    int TotalDependencies,
    int TotalDirectDependencies,
    int TotalTransitiveDependencies,
    int TotalSdkUsagesFound,
    int TotalFindings,
    IReadOnlyDictionary<string, int> FindingsByConfidence,
    IReadOnlyDictionary<string, int> FindingsBySeverity
);

public record CompatibilityReport(
    ScannerMetadata Metadata,
    IReadOnlyList<DiscoveredProject> Projects,
    IReadOnlyList<DependencyInfo> Dependencies,
    IReadOnlyList<SdkUsageEvidence> SdkUsages,
    IReadOnlyList<ImpactFinding> Findings,
    ScanSummary Summary,
    IReadOnlyList<string> Warnings
);
