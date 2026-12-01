using ContractGuard.Core.Models;

namespace ContractGuard.Engine.Licensing;

public interface IEntitlementGate
{
    void Require(FeatureEntitlement feature);
    bool IsAllowed(FeatureEntitlement feature);
    PlanTier CurrentPlan { get; }
    string GetUpgradeAdvice(FeatureEntitlement feature);
}

/// <summary>
/// Central entitlement gate. Enforces whether a feature is authorized
/// under the active license. All premium feature invocations must check here
/// before proceeding. This is the core commercial control point.
/// </summary>
public class EntitlementGate : IEntitlementGate
{
    private static readonly Dictionary<FeatureEntitlement, (PlanTier MinPlan, string Description)> FeatureRequirements =
        new()
        {
            [FeatureEntitlement.BasicScan] = (PlanTier.Community, "Basic dependency and change impact scan"),
            [FeatureEntitlement.CallChainingAnalysis] = (PlanTier.Professional, "Multi-hop inter-procedural call chain tracing"),
            [FeatureEntitlement.DependencyInjectionResolution] = (PlanTier.Professional, "DI container registration resolution"),
            [FeatureEntitlement.SarifExport] = (PlanTier.Professional, "SARIF 2.1.0 export for CI/CD integration"),
            [FeatureEntitlement.PrSummary] = (PlanTier.Professional, "PR intelligence summary and annotation"),
            [FeatureEntitlement.RegistrySync] = (PlanTier.Professional, "Continuous provider change feed synchronization"),
            [FeatureEntitlement.CandidateManagement] = (PlanTier.Business, "Provider change candidate review workflow"),
            [FeatureEntitlement.MultiRepoMonitoring] = (PlanTier.Business, "Multi-repository continuous monitoring"),
            [FeatureEntitlement.CustomRegistry] = (PlanTier.Enterprise, "Custom private provider registry feeds"),
            [FeatureEntitlement.UnlimitedScans] = (PlanTier.Enterprise, "Unlimited monthly scan quota"),
        };

    private static readonly Dictionary<PlanTier, string> PlanUpgradeUrls = new()
    {
        [PlanTier.Community] = "https://github.com/anandh-kanaparthy/ARGUS/blob/master/docs/commercial-licensing.md#professional",
        [PlanTier.Professional] = "https://github.com/anandh-kanaparthy/ARGUS/blob/master/docs/commercial-licensing.md#business",
        [PlanTier.Business] = "https://github.com/anandh-kanaparthy/ARGUS/blob/master/docs/commercial-licensing.md#enterprise",
        [PlanTier.Enterprise] = "https://github.com/anandh-kanaparthy/ARGUS/blob/master/docs/commercial-licensing.md"
    };

    private readonly LicenseValidationResult _licenseResult;

    public EntitlementGate(LicenseValidationResult licenseResult)
    {
        _licenseResult = licenseResult;
    }

    public PlanTier CurrentPlan => _licenseResult.Plan;

    public bool IsAllowed(FeatureEntitlement feature)
    {
        // Community always gets BasicScan
        if (feature == FeatureEntitlement.BasicScan)
        {
            return true;
        }

        // Invalid / tampered / expired licenses get Community access only
        if (!_licenseResult.IsValid)
        {
            return feature == FeatureEntitlement.BasicScan;
        }

        // Grace period: preserve access but warn user
        if (_licenseResult.Status == LicenseStatus.GracePeriod)
        {
            return _licenseResult.License?.AllowedFeatures.Contains(feature) == true;
        }

        return _licenseResult.License?.AllowedFeatures.Contains(feature) == true
            || _licenseResult.Plan == PlanTier.Enterprise;
    }

    public void Require(FeatureEntitlement feature)
    {
        if (!IsAllowed(feature))
        {
            var requirement = FeatureRequirements.TryGetValue(feature, out var req)
                ? req
                : (MinPlan: PlanTier.Professional, Description: feature.ToString());

            throw new EntitlementException(
                feature,
                requirement.MinPlan,
                $"Feature '{requirement.Description}' requires the {requirement.MinPlan} plan or higher.\n" +
                $"Your current plan: {CurrentPlan}.\n" +
                $"Upgrade at: {PlanUpgradeUrls[requirement.MinPlan]}\n\n" +
                $"Use 'argus account status' to review your license, or 'argus plan' to compare plans.");
        }
    }

    public string GetUpgradeAdvice(FeatureEntitlement feature)
    {
        if (FeatureRequirements.TryGetValue(feature, out var req))
        {
            return $"  ⟶  Requires: {req.MinPlan}+ — {req.Description}\n" +
                   $"     Upgrade: {PlanUpgradeUrls[req.MinPlan]}";
        }
        return $"  ⟶  Requires a higher plan. Run 'argus plan' to compare.";
    }
}
