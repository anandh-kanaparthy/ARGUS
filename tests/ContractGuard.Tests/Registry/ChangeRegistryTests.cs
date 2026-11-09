using ContractGuard.Core.Models;
using ContractGuard.Engine.Registry;
using Xunit;

namespace ContractGuard.Tests.Registry;

public class ChangeRegistryTests
{
    [Fact]
    public void GetAllChanges_LoadsBuiltInVerifiedChanges()
    {
        var registry = new ChangeRegistry();
        var changes = registry.GetAllChanges();

        Assert.NotEmpty(changes);
        Assert.Contains(changes, c => c.Provider == "stripe" && c.ChangeId == "STRIPE-2024-001");
        Assert.Contains(changes, c => c.Provider == "openai" && c.ChangeId == "OPENAI-2024-001");
        Assert.Contains(changes, c => c.Provider == "twilio" && c.ChangeId == "TWILIO-2024-001");
        Assert.Contains(changes, c => c.Provider == "aws" && c.ChangeId == "AWS-2024-001");
        Assert.Contains(changes, c => c.Provider == "azure" && c.ChangeId == "AZURE-2024-001");
    }

    [Fact]
    public void ValidateRegistry_ValidBuiltInChanges_ReturnsValid()
    {
        var registry = new ChangeRegistry();
        var validation = registry.ValidateRegistry();

        Assert.True(validation.IsValid);
        Assert.Empty(validation.Errors);
        Assert.True(validation.LoadedCount > 0);
    }

    [Fact]
    public void ValidateRegistry_ExternalDirectory_ValidatesJsonFiles()
    {
        var rootDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../.."));
        var registryDir = Path.Combine(rootDir, "registry", "changes");

        var registry = new ChangeRegistry();
        var validation = registry.ValidateRegistry(registryDir);

        Assert.True(validation.IsValid);
        Assert.Empty(validation.Errors);
        Assert.True(validation.LoadedCount >= 5);
    }
}
