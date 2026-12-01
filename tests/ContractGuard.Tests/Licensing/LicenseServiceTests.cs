using ContractGuard.Core.Models;
using ContractGuard.Engine.Licensing;
using Xunit;

namespace ContractGuard.Tests.Licensing;

public class LicenseServiceTests
{
    private readonly string _testConfigDir;

    public LicenseServiceTests()
    {
        _testConfigDir = Path.Combine(Path.GetTempPath(), "Argus_LicenseTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_testConfigDir);
    }

    private LicenseService CreateService(byte[]? key = null)
    {
        return new LicenseService(_testConfigDir, key);
    }

    [Fact]
    public async Task NoLicense_ReturnsCommunityPlan()
    {
        var service = CreateService();
        var result = await service.ValidateInstalledLicenseAsync();

        Assert.True(result.IsValid);
        Assert.Equal(LicenseStatus.UnlicensedCommunity, result.Status);
        Assert.Equal(PlanTier.Community, result.Plan);
        Assert.Null(result.License);
        Assert.Contains("Community", result.Message);

        CleanUp();
    }

    [Fact]
    public async Task GenerateAndInstall_ValidProfessionalToken_ReturnsActive()
    {
        var service = CreateService();
        var rawToken = service.GenerateSignedToken(
            "dev@example.com",
            "Acme Corp",
            PlanTier.Professional,
            validityDays: 365,
            maxMonthlyScans: 500);

        await service.InstallLicenseTokenAsync(rawToken);
        var result = await service.ValidateInstalledLicenseAsync();

        Assert.True(result.IsValid);
        Assert.Equal(LicenseStatus.Active, result.Status);
        Assert.Equal(PlanTier.Professional, result.Plan);
        Assert.NotNull(result.License);
        Assert.Equal("dev@example.com", result.License.CustomerEmail);
        Assert.Equal("Acme Corp", result.License.OrganizationName);
        Assert.True(result.DaysRemaining > 360);
        Assert.Contains(FeatureEntitlement.SarifExport, result.License.AllowedFeatures);
        Assert.Contains(FeatureEntitlement.CallChainingAnalysis, result.License.AllowedFeatures);

        CleanUp();
    }

    [Fact]
    public async Task GenerateAndInstall_BusinessToken_IncludesMultiRepoAndCandidateManagement()
    {
        var service = CreateService();
        var rawToken = service.GenerateSignedToken(
            "team@enterprise.io",
            "BigCorp",
            PlanTier.Business,
            validityDays: 30,
            maxMonthlyScans: 2000);

        await service.InstallLicenseTokenAsync(rawToken);
        var result = await service.ValidateInstalledLicenseAsync();

        Assert.True(result.IsValid);
        Assert.Equal(PlanTier.Business, result.Plan);
        Assert.Contains(FeatureEntitlement.MultiRepoMonitoring, result.License!.AllowedFeatures);
        Assert.Contains(FeatureEntitlement.CandidateManagement, result.License.AllowedFeatures);

        CleanUp();
    }

    [Fact]
    public void TamperedSignature_RejectsTampered()
    {
        var service = CreateService();
        var rawToken = service.GenerateSignedToken(
            "hacker@evil.com",
            "EvilCorp",
            PlanTier.Enterprise,
            validityDays: 365,
            maxMonthlyScans: int.MaxValue);

        // Tamper with the token by flipping a character
        var chars = rawToken.ToCharArray();
        chars[10] = chars[10] == 'A' ? 'B' : 'A';
        var tamperedToken = new string(chars);

        var result = service.ValidateToken(tamperedToken);

        // The result should either be Tampered (bad signature) or InvalidFormat (corrupted base64/JSON)
        Assert.False(result.IsValid);
        Assert.True(result.Status is LicenseStatus.Tampered or LicenseStatus.InvalidFormat);

        CleanUp();
    }

    [Fact]
    public void WrongSigningKey_RejectsTampered()
    {
        var founderKey = System.Text.Encoding.UTF8.GetBytes("REAL_FOUNDER_KEY_SECRET_12345");
        var attackerKey = System.Text.Encoding.UTF8.GetBytes("ATTACKER_FORGED_KEY_99999");

        var attackerService = CreateService(attackerKey);
        var forgedToken = attackerService.GenerateSignedToken(
            "attacker@evil.com",
            "ForgedOrg",
            PlanTier.Enterprise,
            validityDays: 9999,
            maxMonthlyScans: int.MaxValue);

        var founderService = CreateService(founderKey);
        var result = founderService.ValidateToken(forgedToken);

        Assert.False(result.IsValid);
        Assert.Equal(LicenseStatus.Tampered, result.Status);
        Assert.Contains("tampered", result.Message, StringComparison.OrdinalIgnoreCase);

        CleanUp();
    }

    [Fact]
    public void ExpiredToken_ReturnsExpired()
    {
        var service = CreateService();
        var rawToken = service.GenerateSignedToken(
            "expired@example.com",
            "ExpiredOrg",
            PlanTier.Professional,
            validityDays: -30, // Expired 30 days ago
            maxMonthlyScans: 500);

        var result = service.ValidateToken(rawToken);

        Assert.False(result.IsValid);
        Assert.Equal(LicenseStatus.Expired, result.Status);
        Assert.Contains("expired", result.Message, StringComparison.OrdinalIgnoreCase);

        CleanUp();
    }

    [Fact]
    public void GracePeriodToken_ReturnsGracePeriod()
    {
        var service = CreateService();
        // Expired 3 days ago (within 7-day grace window)
        var rawToken = service.GenerateSignedToken(
            "grace@example.com",
            "GraceOrg",
            PlanTier.Professional,
            validityDays: -3,
            maxMonthlyScans: 500);

        var result = service.ValidateToken(rawToken);

        Assert.True(result.IsValid);
        Assert.Equal(LicenseStatus.GracePeriod, result.Status);
        Assert.Equal(PlanTier.Professional, result.Plan);
        Assert.Contains("grace", result.Message, StringComparison.OrdinalIgnoreCase);

        CleanUp();
    }

    [Fact]
    public void EmptyToken_ReturnsInvalidFormat()
    {
        var service = CreateService();
        var result = service.ValidateToken("");
        Assert.False(result.IsValid);
        Assert.Equal(LicenseStatus.InvalidFormat, result.Status);

        CleanUp();
    }

    [Fact]
    public void GarbageToken_ReturnsInvalidFormat()
    {
        var service = CreateService();
        var result = service.ValidateToken("not-a-valid-base64-token!!!");
        Assert.False(result.IsValid);
        Assert.Equal(LicenseStatus.InvalidFormat, result.Status);

        CleanUp();
    }

    [Fact]
    public async Task RemoveLicense_RevertsToUnlicensed()
    {
        var service = CreateService();
        var rawToken = service.GenerateSignedToken("user@co.com", "Co", PlanTier.Professional, 365, 500);
        await service.InstallLicenseTokenAsync(rawToken);

        var before = await service.ValidateInstalledLicenseAsync();
        Assert.Equal(LicenseStatus.Active, before.Status);

        await service.RemoveInstalledLicenseAsync();
        var after = await service.ValidateInstalledLicenseAsync();
        Assert.Equal(LicenseStatus.UnlicensedCommunity, after.Status);
        Assert.Equal(PlanTier.Community, after.Plan);

        CleanUp();
    }

    [Fact]
    public void DefaultFeatures_CommunityHasOnlyBasicScan()
    {
        var features = LicenseService.GetDefaultFeaturesForPlan(PlanTier.Community);
        Assert.Single(features);
        Assert.Equal(FeatureEntitlement.BasicScan, features[0]);
    }

    [Fact]
    public void DefaultFeatures_EnterpriseHasAll()
    {
        var features = LicenseService.GetDefaultFeaturesForPlan(PlanTier.Enterprise);
        Assert.Contains(FeatureEntitlement.BasicScan, features);
        Assert.Contains(FeatureEntitlement.CustomRegistry, features);
        Assert.Contains(FeatureEntitlement.UnlimitedScans, features);
        Assert.Contains(FeatureEntitlement.MultiRepoMonitoring, features);
    }

    private void CleanUp()
    {
        try { Directory.Delete(_testConfigDir, true); } catch { /* best effort */ }
    }
}
