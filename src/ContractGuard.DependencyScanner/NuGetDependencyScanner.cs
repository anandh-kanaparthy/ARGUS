using System.Text.Json;
using System.Xml.Linq;
using ContractGuard.Core.Models;

namespace ContractGuard.DependencyScanner;

public interface IDependencyScanner
{
    Task<ProjectDependencyInventory> ScanDependenciesAsync(DiscoveredProject project, CancellationToken cancellationToken = default);
}

public class NuGetDependencyScanner : IDependencyScanner
{
    // Mapping of well-known package IDs to provider identities
    private static readonly Dictionary<string, string> WellKnownProviderPackages = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Stripe.net"] = "stripe",
        ["OpenAI"] = "openai",
        ["Azure.AI.OpenAI"] = "openai",
        ["Twilio"] = "twilio",
        ["SendGrid"] = "sendgrid",
        ["AWSSDK.Core"] = "aws",
        ["AWSSDK.S3"] = "aws",
        ["Azure.Storage.Blobs"] = "azure",
        ["Microsoft.Azure.Storage.Blob"] = "azure",
        ["WindowsAzure.Storage"] = "azure"
    };

    public Task<ProjectDependencyInventory> ScanDependenciesAsync(DiscoveredProject project, CancellationToken cancellationToken = default)
    {
        var dependencies = new List<DependencyInfo>();
        var warnings = new List<string>();

        // 1. Read direct references from .csproj
        var directCsprojRefs = ParseDirectCsprojReferences(project.ProjectFilePath, warnings);

        // 2. Check for Central Package Management (Directory.Packages.props)
        var centralPackageVersions = FindAndParseCentralPackageVersions(project.ProjectDirectory);

        // 3. Inspect obj/project.assets.json
        var assetsPath = Path.Combine(project.ProjectDirectory, "obj", "project.assets.json");

        if (File.Exists(assetsPath))
        {
            try
            {
                ParseAssetsJson(
                    assetsPath: assetsPath,
                    project: project,
                    directCsprojRefs: directCsprojRefs,
                    centralPackageVersions: centralPackageVersions,
                    dependencies: dependencies,
                    warnings: warnings
                );
            }
            catch (Exception ex)
            {
                warnings.Add($"Failed to parse 'obj/project.assets.json': {ex.Message}. Falling back to direct .csproj references.");
                AddFallbackCsprojDependencies(project, directCsprojRefs, centralPackageVersions, dependencies);
            }
        }
        else
        {
            warnings.Add($"Assets file '{assetsPath}' was not found. Resolved versions and transitive dependencies require 'dotnet restore'. Reporting direct requested versions.");
            AddFallbackCsprojDependencies(project, directCsprojRefs, centralPackageVersions, dependencies);
        }

        // Deduplicate and finalize
        var distinctDependencies = dependencies
            .GroupBy(d => $"{d.PackageId}::{d.TargetFramework}::{d.DependencyKind}", StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .ToList();

        var primaryTfm = project.TargetFrameworks.Count > 0 ? project.TargetFrameworks[0] : null;

        return Task.FromResult(new ProjectDependencyInventory(
            ProjectName: project.ProjectName,
            ProjectPath: project.ProjectFilePath,
            TargetFramework: primaryTfm,
            Dependencies: distinctDependencies,
            Warnings: warnings
        ));
    }

    private static Dictionary<string, string?> ParseDirectCsprojReferences(string csprojPath, List<string> warnings)
    {
        var directRefs = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

        try
        {
            var doc = XDocument.Load(csprojPath);
            foreach (var elem in doc.Descendants("PackageReference"))
            {
                var packageId = elem.Attribute("Include")?.Value?.Trim() ?? elem.Attribute("Update")?.Value?.Trim();
                if (string.IsNullOrEmpty(packageId))
                {
                    continue;
                }

                var version = elem.Attribute("Version")?.Value?.Trim() 
                           ?? elem.Attribute("VersionOverride")?.Value?.Trim()
                           ?? elem.Element("Version")?.Value?.Trim();

                directRefs[packageId] = version;
            }
        }
        catch (Exception ex)
        {
            warnings.Add($"Could not read PackageReference elements from {csprojPath}: {ex.Message}");
        }

        return directRefs;
    }

    private static Dictionary<string, string> FindAndParseCentralPackageVersions(string startDir)
    {
        var versions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var current = new DirectoryInfo(startDir);

        while (current != null)
        {
            var propsPath = Path.Combine(current.FullName, "Directory.Packages.props");
            if (File.Exists(propsPath))
            {
                try
                {
                    var doc = XDocument.Load(propsPath);
                    foreach (var elem in doc.Descendants("PackageVersion"))
                    {
                        var id = elem.Attribute("Include")?.Value?.Trim();
                        var ver = elem.Attribute("Version")?.Value?.Trim();
                        if (!string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(ver))
                        {
                            versions[id] = ver;
                        }
                    }
                }
                catch
                {
                    // Ignore malformed Directory.Packages.props
                }
                break;
            }
            current = current.Parent;
        }

        return versions;
    }

    private static void AddFallbackCsprojDependencies(
        DiscoveredProject project,
        Dictionary<string, string?> directCsprojRefs,
        Dictionary<string, string> centralPackageVersions,
        List<DependencyInfo> dependencies)
    {
        var tfm = project.TargetFrameworks.Count > 0 ? project.TargetFrameworks[0] : "unknown";

        foreach (var (pkgId, reqVer) in directCsprojRefs)
        {
            var effectiveReqVer = reqVer;
            var status = ResolutionStatus.Unresolved;

            if (string.IsNullOrEmpty(effectiveReqVer) && centralPackageVersions.TryGetValue(pkgId, out var cpmVer))
            {
                effectiveReqVer = cpmVer;
                status = ResolutionStatus.CentralPackageManagement;
            }

            var provider = ResolveProvider(pkgId);

            dependencies.Add(new DependencyInfo(
                PackageId: pkgId,
                RequestedVersion: effectiveReqVer,
                ResolvedVersion: null, // Unknown without restore assets
                DependencyKind: DependencyKind.Direct,
                ResolutionStatus: status,
                TargetFramework: tfm,
                Provider: provider,
                ProjectPath: project.ProjectFilePath
            ));
        }
    }

    private static void ParseAssetsJson(
        string assetsPath,
        DiscoveredProject project,
        Dictionary<string, string?> directCsprojRefs,
        Dictionary<string, string> centralPackageVersions,
        List<DependencyInfo> dependencies,
        List<string> warnings)
    {
        using var stream = File.OpenRead(assetsPath);
        using var jsonDoc = JsonDocument.Parse(stream);
        var root = jsonDoc.RootElement;

        // Map of package IDs requested in project.frameworks[tfm].dependencies
        var directProjectDependencies = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (root.TryGetProperty("project", out var projectElem) &&
            projectElem.TryGetProperty("frameworks", out var frameworksElem))
        {
            foreach (var fwProp in frameworksElem.EnumerateObject())
            {
                if (fwProp.Value.TryGetProperty("dependencies", out var depObj))
                {
                    foreach (var depProp in depObj.EnumerateObject())
                    {
                        var reqVer = "";
                        if (depProp.Value.TryGetProperty("version", out var v))
                        {
                            reqVer = v.GetString() ?? "";
                        }
                        directProjectDependencies[depProp.Name] = reqVer;
                    }
                }
            }
        }

        // Merge with csproj direct refs
        foreach (var (pkg, ver) in directCsprojRefs)
        {
            if (!directProjectDependencies.ContainsKey(pkg))
            {
                directProjectDependencies[pkg] = ver ?? "";
            }
        }

        // Targets contain resolved package graphs per target framework
        if (root.TryGetProperty("targets", out var targetsElem))
        {
            foreach (var targetFrameworkProp in targetsElem.EnumerateObject())
            {
                var tfmName = targetFrameworkProp.Name;

                foreach (var pkgProp in targetFrameworkProp.Value.EnumerateObject())
                {
                    // Name is typically "PackageId/ResolvedVersion" e.g. "Stripe.net/43.0.0"
                    var slashIdx = pkgProp.Name.IndexOf('/');
                    if (slashIdx <= 0)
                    {
                        continue;
                    }

                    var pkgId = pkgProp.Name[..slashIdx];
                    var resolvedVer = pkgProp.Name[(slashIdx + 1)..];

                    // Check if package is project reference or nuget package
                    if (pkgProp.Value.TryGetProperty("type", out var typeElem) &&
                        typeElem.GetString() == "project")
                    {
                        continue;
                    }

                    var isDirect = directProjectDependencies.ContainsKey(pkgId) || directCsprojRefs.ContainsKey(pkgId);
                    var requestedVer = directProjectDependencies.GetValueOrDefault(pkgId)
                                       ?? directCsprojRefs.GetValueOrDefault(pkgId);

                    if (string.IsNullOrEmpty(requestedVer) && centralPackageVersions.TryGetValue(pkgId, out var cpmVer))
                    {
                        requestedVer = cpmVer;
                    }

                    // Clean requested version brackets if NuGet formatted e.g. "[43.0.0, )" -> "43.0.0"
                    if (!string.IsNullOrEmpty(requestedVer) && requestedVer.StartsWith('[') && requestedVer.EndsWith(", )", StringComparison.Ordinal))
                    {
                        // ", )" is 3 characters: comma, space, closing parenthesis
                        requestedVer = requestedVer[1..^3].Trim();
                    }

                    var provider = ResolveProvider(pkgId);

                    dependencies.Add(new DependencyInfo(
                        PackageId: pkgId,
                        RequestedVersion: !string.IsNullOrEmpty(requestedVer) ? requestedVer : null,
                        ResolvedVersion: resolvedVer,
                        DependencyKind: isDirect ? DependencyKind.Direct : DependencyKind.Transitive,
                        ResolutionStatus: ResolutionStatus.Resolved,
                        TargetFramework: tfmName,
                        Provider: provider,
                        ProjectPath: project.ProjectFilePath
                    ));
                }
            }
        }
        else
        {
            warnings.Add($"No 'targets' section found in '{assetsPath}'.");
            AddFallbackCsprojDependencies(project, directCsprojRefs, centralPackageVersions, dependencies);
        }
    }

    private static string? ResolveProvider(string packageId)
    {
        if (WellKnownProviderPackages.TryGetValue(packageId, out var provider))
        {
            return provider;
        }

        // Prefix heuristics e.g. "Stripe.*"
        if (packageId.StartsWith("Stripe.", StringComparison.OrdinalIgnoreCase)) return "stripe";
        if (packageId.StartsWith("OpenAI", StringComparison.OrdinalIgnoreCase)) return "openai";
        if (packageId.StartsWith("Azure.AI.OpenAI", StringComparison.OrdinalIgnoreCase)) return "openai";
        if (packageId.StartsWith("Twilio", StringComparison.OrdinalIgnoreCase)) return "twilio";
        if (packageId.StartsWith("AWSSDK.", StringComparison.OrdinalIgnoreCase)) return "aws";
        if (packageId.StartsWith("Azure.", StringComparison.OrdinalIgnoreCase)) return "azure";
        if (packageId.StartsWith("Microsoft.Azure.", StringComparison.OrdinalIgnoreCase)) return "azure";
        if (packageId.StartsWith("WindowsAzure.", StringComparison.OrdinalIgnoreCase)) return "azure";

        return null;
    }
}
