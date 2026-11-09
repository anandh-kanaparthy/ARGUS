using System.Text.Json.Serialization;

namespace ContractGuard.Core.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum DependencyKind
{
    Direct,
    Transitive
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ResolutionStatus
{
    Resolved,
    Unresolved,
    CentralPackageManagement
}

public record DependencyInfo(
    string PackageId,
    string? RequestedVersion,
    string? ResolvedVersion,
    DependencyKind DependencyKind,
    ResolutionStatus ResolutionStatus,
    string? TargetFramework,
    string? Provider,
    string ProjectPath
);

public record ProjectDependencyInventory(
    string ProjectName,
    string ProjectPath,
    string? TargetFramework,
    IReadOnlyList<DependencyInfo> Dependencies,
    IReadOnlyList<string> Warnings
);
