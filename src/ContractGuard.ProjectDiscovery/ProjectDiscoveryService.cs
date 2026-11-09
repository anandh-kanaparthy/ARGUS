using System.Text.RegularExpressions;
using System.Xml.Linq;
using ContractGuard.Core.Models;

namespace ContractGuard.ProjectDiscovery;

public interface IProjectDiscoveryService
{
    Task<IReadOnlyList<DiscoveredProject>> DiscoverProjectsAsync(string targetPath, CancellationToken cancellationToken = default);
}

public class ProjectDiscoveryService : IProjectDiscoveryService
{
    private static readonly HashSet<string> ExcludedDirectoryNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "bin",
        "obj",
        ".git",
        ".vs",
        ".idea",
        "node_modules",
        "packages",
        "artifacts",
        "TestResults"
    };

    public Task<IReadOnlyList<DiscoveredProject>> DiscoverProjectsAsync(string targetPath, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(targetPath))
        {
            throw new ArgumentException("Target path cannot be empty.", nameof(targetPath));
        }

        var fullPath = Path.GetFullPath(targetPath);

        if (!File.Exists(fullPath) && !Directory.Exists(fullPath))
        {
            throw new FileNotFoundException($"The specified target path does not exist: '{fullPath}'");
        }

        var projects = new List<DiscoveredProject>();

        // Scenario 1: Target is a direct .csproj file
        if (File.Exists(fullPath) && fullPath.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
        {
            var project = ParseProjectFile(fullPath);
            if (project != null)
            {
                projects.Add(project);
            }
            return Task.FromResult<IReadOnlyList<DiscoveredProject>>(projects);
        }

        // Scenario 2: Target is a .sln file
        if (File.Exists(fullPath) && fullPath.EndsWith(".sln", StringComparison.OrdinalIgnoreCase))
        {
            var slnProjects = ParseSolutionFile(fullPath);
            return Task.FromResult<IReadOnlyList<DiscoveredProject>>(slnProjects);
        }

        // Scenario 3: Target is a directory
        if (Directory.Exists(fullPath))
        {
            // Look for .sln files first in the root directory
            var slnFiles = Directory.GetFiles(fullPath, "*.sln", SearchOption.TopDirectoryOnly);
            if (slnFiles.Length == 1)
            {
                var slnProjects = ParseSolutionFile(slnFiles[0]);
                if (slnProjects.Count > 0)
                {
                    return Task.FromResult<IReadOnlyList<DiscoveredProject>>(slnProjects);
                }
            }

            // Fallback: Crawl directory recursively for .csproj files safely
            var discoveredCsproj = FindCsprojFilesSafely(new DirectoryInfo(fullPath));
            foreach (var csprojPath in discoveredCsproj)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var p = ParseProjectFile(csprojPath);
                if (p != null)
                {
                    projects.Add(p);
                }
            }

            return Task.FromResult<IReadOnlyList<DiscoveredProject>>(projects);
        }

        return Task.FromResult<IReadOnlyList<DiscoveredProject>>(projects);
    }

    private static List<DiscoveredProject> ParseSolutionFile(string slnPath)
    {
        var result = new List<DiscoveredProject>();
        var slnDir = Path.GetDirectoryName(slnPath) ?? Directory.GetCurrentDirectory();

        // Regex for .sln project references: Project("{...}") = "Name", "RelativePath.csproj", "{...}"
        var projectRegex = new Regex(@"Project\(""\{[A-F0-9\-]+\}""\)\s*=\s*""(?<name>[^""]+)""\s*,\s*""(?<path>[^""]+\.csproj)""", RegexOptions.IgnoreCase);

        var lines = File.ReadAllLines(slnPath);
        foreach (var line in lines)
        {
            var match = projectRegex.Match(line);
            if (match.Success)
            {
                var relativePath = match.Groups["path"].Value.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
                var fullProjectPath = Path.GetFullPath(Path.Combine(slnDir, relativePath));

                if (File.Exists(fullProjectPath))
                {
                    var proj = ParseProjectFile(fullProjectPath);
                    if (proj != null)
                    {
                        result.Add(proj);
                    }
                }
            }
        }

        return result;
    }

    private static DiscoveredProject? ParseProjectFile(string csprojPath)
    {
        try
        {
            var doc = XDocument.Load(csprojPath);
            var projectName = Path.GetFileNameWithoutExtension(csprojPath);
            var projectDir = Path.GetDirectoryName(csprojPath) ?? Directory.GetCurrentDirectory();

            var targetFrameworks = new List<string>();

            // Parse TargetFramework
            foreach (var elem in doc.Descendants("TargetFramework"))
            {
                var val = elem.Value?.Trim();
                if (!string.IsNullOrEmpty(val))
                {
                    targetFrameworks.Add(val);
                }
            }

            // Parse TargetFrameworks (plural, multi-targeting)
            foreach (var elem in doc.Descendants("TargetFrameworks"))
            {
                var val = elem.Value?.Trim();
                if (!string.IsNullOrEmpty(val))
                {
                    var split = val.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    targetFrameworks.AddRange(split);
                }
            }

            // Parse ProjectReference
            var projectRefs = new List<string>();
            foreach (var elem in doc.Descendants("ProjectReference"))
            {
                var include = elem.Attribute("Include")?.Value;
                if (!string.IsNullOrEmpty(include))
                {
                    var fullRefPath = Path.GetFullPath(Path.Combine(projectDir, include));
                    projectRefs.Add(fullRefPath);
                }
            }

            return new DiscoveredProject(
                ProjectName: projectName,
                ProjectFilePath: csprojPath,
                ProjectDirectory: projectDir,
                TargetFrameworks: targetFrameworks.Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                ProjectReferences: projectRefs
            );
        }
        catch
        {
            // If project file is corrupt or unparseable, return null rather than crashing discovery
            return null;
        }
    }

    private static List<string> FindCsprojFilesSafely(DirectoryInfo dir)
    {
        var found = new List<string>();
        var queue = new Queue<DirectoryInfo>();
        queue.Enqueue(dir);

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();

            // Skip excluded directories
            if (ExcludedDirectoryNames.Contains(current.Name))
            {
                continue;
            }

            // Skip symlinks pointing outside root
            if (current.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                continue;
            }

            try
            {
                foreach (var file in current.GetFiles("*.csproj"))
                {
                    found.Add(file.FullName);
                }

                foreach (var subDir in current.GetDirectories())
                {
                    if (!ExcludedDirectoryNames.Contains(subDir.Name))
                    {
                        queue.Enqueue(subDir);
                    }
                }
            }
            catch (UnauthorizedAccessException)
            {
                // Inaccessible directory, skip safely
            }
            catch (DirectoryNotFoundException)
            {
                // Concurrently deleted, skip safely
            }
        }

        return found;
    }
}
