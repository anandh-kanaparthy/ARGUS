using System.Text.Json.Serialization;

namespace ContractGuard.Core.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PlanTier
{
    Community,
    Professional,
    Business,
    Enterprise
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum FeatureEntitlement
{
    BasicScan,
    CallChainingAnalysis,
    DependencyInjectionResolution,
    SarifExport,
    PrSummary,
    RegistrySync,
    CandidateManagement,
    MultiRepoMonitoring,
    CustomRegistry,
    UnlimitedScans
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum LicenseStatus
{
    Active,
    GracePeriod,
    Expired,
    Revoked,
    Tampered,
    InvalidFormat,
    UnlicensedCommunity
}

public sealed record LicenseToken(
    string LicenseId,
    string CustomerEmail,
    string OrganizationName,
    PlanTier Plan,
    IReadOnlyList<FeatureEntitlement> AllowedFeatures,
    DateTimeOffset IssuedAtUtc,
    DateTimeOffset ExpiresAtUtc,
    int MaxMonthlyScans,
    string Signature);

public sealed record LicenseValidationResult(
    bool IsValid,
    LicenseStatus Status,
    PlanTier Plan,
    LicenseToken? License,
    string Message,
    int DaysRemaining);

public sealed record UsageReport(
    string PeriodYearMonth,
    int ScansUsed,
    int ScanLimit,
    int RemainingScans,
    DateTimeOffset ResetDateUtc,
    bool IsLimitExceeded);

public class EntitlementException : Exception
{
    public FeatureEntitlement RequiredFeature { get; }
    public PlanTier RequiredPlan { get; }

    public EntitlementException(FeatureEntitlement feature, PlanTier requiredPlan, string message)
        : base(message)
    {
        RequiredFeature = feature;
        RequiredPlan = requiredPlan;
    }
}
