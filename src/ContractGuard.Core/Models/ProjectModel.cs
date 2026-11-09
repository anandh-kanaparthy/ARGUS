namespace ContractGuard.Core.Models;

public record DiscoveredSolution(
    string SolutionFilePath,
    string SolutionDirectory,
    IReadOnlyList<DiscoveredProject> Projects
);

public record DiscoveredProject(
    string ProjectName,
    string ProjectFilePath,
    string ProjectDirectory,
    IReadOnlyList<string> TargetFrameworks,
    IReadOnlyList<string> ProjectReferences
);
