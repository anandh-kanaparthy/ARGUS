using ContractGuard.Core.Models;
using ContractGuard.DependencyScanner;
using ContractGuard.ProjectDiscovery;
using Xunit;

namespace ContractGuard.Tests.DependencyScanner;

public class NuGetDependencyScannerTests
{
    private readonly NuGetDependencyScanner _scanner = new();

    [Fact]
    public async Task ScanDependencies_PaymentApplication_ExtractsDirectAndTransitiveDependencies()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../.."));
        var csprojPath = Path.Combine(rootDir, "samples", "PaymentApplication", "PaymentApplication.csproj");

        var project = new DiscoveredProject(
            ProjectName: "PaymentApplication",
            ProjectFilePath: csprojPath,
            ProjectDirectory: Path.GetDirectoryName(csprojPath)!,
            TargetFrameworks: new[] { "net8.0" },
            ProjectReferences: Array.Empty<string>()
        );

        var inventory = await _scanner.ScanDependenciesAsync(project);

        Assert.NotNull(inventory);
        Assert.Equal("PaymentApplication", inventory.ProjectName);
        Assert.NotEmpty(inventory.Dependencies);

        // Verify Direct Stripe.net package
        var stripeDep = inventory.Dependencies.FirstOrDefault(d => d.PackageId.Equals("Stripe.net", StringComparison.OrdinalIgnoreCase));
        Assert.NotNull(stripeDep);
        Assert.Equal(DependencyKind.Direct, stripeDep.DependencyKind);
        Assert.Equal("43.0.0", stripeDep.ResolvedVersion);
        Assert.Equal("43.0.0", stripeDep.RequestedVersion);
        Assert.Equal("stripe", stripeDep.Provider);
        Assert.Equal(ResolutionStatus.Resolved, stripeDep.ResolutionStatus);

        // Verify Transitive dependencies (e.g. Newtonsoft.Json)
        var transitiveDeps = inventory.Dependencies.Where(d => d.DependencyKind == DependencyKind.Transitive).ToList();
        Assert.NotEmpty(transitiveDeps);
        Assert.Contains(transitiveDeps, d => d.PackageId.Contains("Newtonsoft.Json", StringComparison.OrdinalIgnoreCase) ||
                                            d.PackageId.Contains("System.Configuration.ConfigurationManager", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task ScanDependencies_MissingAssetsFile_HandlesHonestlyWithoutFailing()
    {
        // Create an un-restored dummy project in a temporary location
        var tempDir = Path.Combine(Path.GetTempPath(), "ContractGuard_Test_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var tempCsproj = Path.Combine(tempDir, "UnrestoredProject.csproj");
            await File.WriteAllTextAsync(tempCsproj, """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net8.0</TargetFramework>
              </PropertyGroup>
              <ItemGroup>
                <PackageReference Include="OpenAI" Version="2.0.0" />
              </ItemGroup>
            </Project>
            """);

            var project = new DiscoveredProject(
                ProjectName: "UnrestoredProject",
                ProjectFilePath: tempCsproj,
                ProjectDirectory: tempDir,
                TargetFrameworks: new[] { "net8.0" },
                ProjectReferences: Array.Empty<string>()
            );

            var inventory = await _scanner.ScanDependenciesAsync(project);

            Assert.NotNull(inventory);
            Assert.NotEmpty(inventory.Warnings);
            Assert.Contains(inventory.Warnings, w => w.Contains("not found"));

            var openAiDep = Assert.Single(inventory.Dependencies);
            Assert.Equal("OpenAI", openAiDep.PackageId);
            Assert.Equal("2.0.0", openAiDep.RequestedVersion);
            Assert.Null(openAiDep.ResolvedVersion); // Honestly null
            Assert.Equal(ResolutionStatus.Unresolved, openAiDep.ResolutionStatus);
            Assert.Equal(DependencyKind.Direct, openAiDep.DependencyKind);
            Assert.Equal("openai", openAiDep.Provider);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, true);
            }
        }
    }
}
