using ContractGuard.Core.Models;
using ContractGuard.Engine.Licensing;
using Xunit;

namespace ContractGuard.Tests.Licensing;

public class EntitlementGateTests
{
    private static LicenseValidationResult CommunityResult() =>
        new(IsValid: true, Status: LicenseStatus.UnlicensedCommunity,
            Plan: PlanTier.Community, License: null,
            Message: "Community Plan", DaysRemaining: int.MaxValue);

    private static LicenseValidationResult ProfessionalResult()
    {
        var features = LicenseService.GetDefaultFeaturesForPlan(PlanTier.Professional);
        var token = new LicenseToken("LIC001", "dev@co.com", "DevCo", PlanTier.Professional,
            features, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(365), 500, "sig");
        return new(IsValid: true, Status: LicenseStatus.Active,
            Plan: PlanTier.Professional, License: token,
            Message: "Active", DaysRemaining: 365);
    }

    private static LicenseValidationResult ExpiredResult()
    {
        var token = new LicenseToken("LIC002", "ex@co.com", "ExCo", PlanTier.Professional,
            LicenseService.GetDefaultFeaturesForPlan(PlanTier.Professional),
            DateTimeOffset.UtcNow.AddDays(-400), DateTimeOffset.UtcNow.AddDays(-30), 500, "sig");
        return new(IsValid: false, Status: LicenseStatus.Expired,
            Plan: PlanTier.Community, License: token,
            Message: "Expired", DaysRemaining: 0);
    }

    [Fact]
    public void Community_BasicScan_IsAllowed()
    {
        var gate = new EntitlementGate(CommunityResult());
        Assert.True(gate.IsAllowed(FeatureEntitlement.BasicScan));
    }

    [Fact]
    public void Community_SarifExport_IsBlocked()
    {
        var gate = new EntitlementGate(CommunityResult());
        Assert.False(gate.IsAllowed(FeatureEntitlement.SarifExport));
    }

    [Fact]
    public void Community_CallChaining_IsBlocked()
    {
        var gate = new EntitlementGate(CommunityResult());
        Assert.False(gate.IsAllowed(FeatureEntitlement.CallChainingAnalysis));
    }

    [Fact]
    public void Community_Require_SarifExport_Throws()
    {
        var gate = new EntitlementGate(CommunityResult());
        var ex = Assert.Throws<EntitlementException>(() => gate.Require(FeatureEntitlement.SarifExport));
        Assert.Equal(FeatureEntitlement.SarifExport, ex.RequiredFeature);
        Assert.Equal(PlanTier.Professional, ex.RequiredPlan);
        Assert.Contains("Professional", ex.Message);
    }

    [Fact]
    public void Professional_SarifExport_IsAllowed()
    {
        var gate = new EntitlementGate(ProfessionalResult());
        Assert.True(gate.IsAllowed(FeatureEntitlement.SarifExport));
    }

    [Fact]
    public void Professional_CallChaining_IsAllowed()
    {
        var gate = new EntitlementGate(ProfessionalResult());
        Assert.True(gate.IsAllowed(FeatureEntitlement.CallChainingAnalysis));
    }

    [Fact]
    public void Professional_RegistrySync_IsAllowed()
    {
        var gate = new EntitlementGate(ProfessionalResult());
        Assert.True(gate.IsAllowed(FeatureEntitlement.RegistrySync));
    }

    [Fact]
    public void Professional_MultiRepoMonitoring_IsBlocked()
    {
        var gate = new EntitlementGate(ProfessionalResult());
        Assert.False(gate.IsAllowed(FeatureEntitlement.MultiRepoMonitoring));
    }

    [Fact]
    public void Professional_CustomRegistry_IsBlocked()
    {
        var gate = new EntitlementGate(ProfessionalResult());
        Assert.False(gate.IsAllowed(FeatureEntitlement.CustomRegistry));
    }

    [Fact]
    public void Expired_OnlyBasicScan_Allowed()
    {
        var gate = new EntitlementGate(ExpiredResult());
        Assert.True(gate.IsAllowed(FeatureEntitlement.BasicScan));
        Assert.False(gate.IsAllowed(FeatureEntitlement.SarifExport));
        Assert.False(gate.IsAllowed(FeatureEntitlement.CallChainingAnalysis));
    }

    [Fact]
    public void CurrentPlan_ReflectsLicenseResult()
    {
        var gate = new EntitlementGate(ProfessionalResult());
        Assert.Equal(PlanTier.Professional, gate.CurrentPlan);

        var communityGate = new EntitlementGate(CommunityResult());
        Assert.Equal(PlanTier.Community, communityGate.CurrentPlan);
    }

    [Fact]
    public void GetUpgradeAdvice_ContainsPlanName()
    {
        var gate = new EntitlementGate(CommunityResult());
        var advice = gate.GetUpgradeAdvice(FeatureEntitlement.SarifExport);
        Assert.Contains("Professional", advice);
    }
}
