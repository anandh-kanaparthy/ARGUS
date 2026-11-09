using ContractGuard.ProjectDiscovery;
using Xunit;

namespace ContractGuard.Tests.Discovery;

public class ProjectDiscoveryServiceTests
{
    private readonly ProjectDiscoveryService _discoveryService = new();

    [Fact]
    public async Task DiscoverProjects_FromSolutionFile_DiscoversAllProjects()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../.."));
        var slnPath = Path.Combine(rootDir, "ContractGuard.sln");

        Assert.True(File.Exists(slnPath), $"Solution file not found at: {slnPath}");

        var projects = await _discoveryService.DiscoverProjectsAsync(slnPath);

        Assert.NotEmpty(projects);
        Assert.Contains(projects, p => p.ProjectName == "ContractGuard.Core");
        Assert.Contains(projects, p => p.ProjectName == "ContractGuard.ProjectDiscovery");
        Assert.Contains(projects, p => p.ProjectName == "ContractGuard.DependencyScanner");
        Assert.Contains(projects, p => p.ProjectName == "ContractGuard.RoslynAnalyzer");
        Assert.Contains(projects, p => p.ProjectName == "ContractGuard.Cli");
    }

    [Fact]
    public async Task DiscoverProjects_FromDirectCsproj_DiscoversSingleProject()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../.."));
        var csprojPath = Path.Combine(rootDir, "samples", "PaymentApplication", "PaymentApplication.csproj");

        Assert.True(File.Exists(csprojPath), $"Sample project not found at: {csprojPath}");

        var projects = await _discoveryService.DiscoverProjectsAsync(csprojPath);

        Assert.Single(projects);
        var proj = projects[0];
        Assert.Equal("PaymentApplication", proj.ProjectName);
        Assert.Contains("net8.0", proj.TargetFrameworks);
    }

    [Fact]
    public async Task DiscoverProjects_NonExistentPath_ThrowsFileNotFoundException()
    {
        await Assert.ThrowsAsync<FileNotFoundException>(async () =>
        {
            await _discoveryService.DiscoverProjectsAsync("C:/NonExistentPath/FakeProject.csproj");
        });
    }

    [Fact]
    public async Task DiscoverProjects_EmptyPath_ThrowsArgumentException()
    {
        await Assert.ThrowsAsync<ArgumentException>(async () =>
        {
            await _discoveryService.DiscoverProjectsAsync("");
        });
    }
}
