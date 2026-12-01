using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ContractGuard.Core.Models;

namespace ContractGuard.Engine.Licensing;

public interface ILicenseService
{
    Task<LicenseValidationResult> ValidateInstalledLicenseAsync(CancellationToken cancellationToken = default);
    LicenseValidationResult ValidateToken(string rawToken);
    Task InstallLicenseTokenAsync(string rawToken, CancellationToken cancellationToken = default);
    Task RemoveInstalledLicenseAsync(CancellationToken cancellationToken = default);
    string GenerateSignedToken(
        string customerEmail,
        string organizationName,
        PlanTier plan,
        int validityDays,
        int maxMonthlyScans,
        IEnumerable<FeatureEntitlement>? customFeatures = null);
}

public class LicenseService : ILicenseService
{
    // Default founder master verification key (can be overridden by ARGUS_FOUNDER_KEY environment variable)
    private static readonly byte[] DefaultFounderKey = Encoding.UTF8.GetBytes("ARGUS_MASTER_FOUNDER_COMMERCIAL_CONTROL_PLANE_SECRET_KEY_2026");
    private static readonly JsonSerializerOptions s_jsonOptions = new() { PropertyNameCaseInsensitive = true };
    private static readonly JsonSerializerOptions s_jsonWriteOptions = new() { WriteIndented = false };

    private readonly byte[] _signingKey;
    private readonly string _configDirectory;
    private readonly string _licenseFilePath;

    public LicenseService(string? customConfigDir = null, byte[]? customSigningKey = null)
    {
        _signingKey = customSigningKey ?? GetMasterKey();
        _configDirectory = customConfigDir ?? GetDefaultConfigDirectory();
        _licenseFilePath = Path.Combine(_configDirectory, "license.token");
    }

    private static byte[] GetMasterKey()
    {
        var envKey = Environment.GetEnvironmentVariable("ARGUS_FOUNDER_KEY");
        return !string.IsNullOrWhiteSpace(envKey)
            ? Encoding.UTF8.GetBytes(envKey)
            : DefaultFounderKey;
    }

    private static string GetDefaultConfigDirectory()
    {
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrEmpty(userProfile) && Directory.Exists(userProfile))
        {
            return Path.Combine(userProfile, ".argus");
        }
        return Path.Combine(Directory.GetCurrentDirectory(), ".argus");
    }

    public async Task<LicenseValidationResult> ValidateInstalledLicenseAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(_licenseFilePath))
        {
            return new LicenseValidationResult(
                IsValid: true,
                Status: LicenseStatus.UnlicensedCommunity,
                Plan: PlanTier.Community,
                License: null,
                Message: "Running under Community Plan (Free). Upgrade to Professional or Business for continuous feed sync, PR intelligence, and SARIF exports.",
                DaysRemaining: int.MaxValue);
        }

        try
        {
            var rawToken = await File.ReadAllTextAsync(_licenseFilePath, cancellationToken);
            return ValidateToken(rawToken);
        }
        catch (Exception ex)
        {
            return new LicenseValidationResult(
                IsValid: false,
                Status: LicenseStatus.InvalidFormat,
                Plan: PlanTier.Community,
                License: null,
                Message: $"Failed to read installed license token: {ex.Message}",
                DaysRemaining: 0);
        }
    }

    public LicenseValidationResult ValidateToken(string rawToken)
    {
        if (string.IsNullOrWhiteSpace(rawToken))
        {
            return new LicenseValidationResult(
                IsValid: false,
                Status: LicenseStatus.InvalidFormat,
                Plan: PlanTier.Community,
                License: null,
                Message: "License token is empty.",
                DaysRemaining: 0);
        }

        LicenseToken? token;
        try
        {
            var json = Encoding.UTF8.GetString(Convert.FromBase64String(rawToken.Trim()));
            token = JsonSerializer.Deserialize<LicenseToken>(json, s_jsonOptions);
        }
        catch
        {
            return new LicenseValidationResult(
                IsValid: false,
                Status: LicenseStatus.InvalidFormat,
                Plan: PlanTier.Community,
                License: null,
                Message: "License token is not a valid base64 encoded token.",
                DaysRemaining: 0);
        }

        if (token == null)
        {
            return new LicenseValidationResult(
                IsValid: false,
                Status: LicenseStatus.InvalidFormat,
                Plan: PlanTier.Community,
                License: null,
                Message: "Failed to deserialize license token payload.",
                DaysRemaining: 0);
        }

        // Verify cryptographic signature
        var expectedSignature = ComputeSignature(token, _signingKey);
        if (!CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(expectedSignature),
            Encoding.UTF8.GetBytes(token.Signature)))
        {
            return new LicenseValidationResult(
                IsValid: false,
                Status: LicenseStatus.Tampered,
                Plan: PlanTier.Community,
                License: token,
                Message: "License cryptographic signature verification failed. Token has been modified or tampered with.",
                DaysRemaining: 0);
        }

        // Check expiration and grace period (7 days)
        var now = DateTimeOffset.UtcNow;
        var daysRemaining = (int)Math.Ceiling((token.ExpiresAtUtc - now).TotalDays);

        if (now > token.ExpiresAtUtc)
        {
            var graceDaysPast = (now - token.ExpiresAtUtc).TotalDays;
            if (graceDaysPast <= 7)
            {
                return new LicenseValidationResult(
                    IsValid: true,
                    Status: LicenseStatus.GracePeriod,
                    Plan: token.Plan,
                    License: token,
                    Message: $"License expired on {token.ExpiresAtUtc:yyyy-MM-dd}. Currently in 7-day grace period ({7 - (int)graceDaysPast} days remaining). Please renew your subscription.",
                    DaysRemaining: 0);
            }

            return new LicenseValidationResult(
                IsValid: false,
                Status: LicenseStatus.Expired,
                Plan: PlanTier.Community,
                License: token,
                Message: $"License expired on {token.ExpiresAtUtc:yyyy-MM-dd}. Please renew at https://argus.dev/pricing to restore {token.Plan} capabilities.",
                DaysRemaining: 0);
        }

        return new LicenseValidationResult(
            IsValid: true,
            Status: LicenseStatus.Active,
            Plan: token.Plan,
            License: token,
            Message: $"License active for {token.OrganizationName} ({token.CustomerEmail}). Tier: {token.Plan}. Valid until {token.ExpiresAtUtc:yyyy-MM-dd}.",
            DaysRemaining: Math.Max(0, daysRemaining));
    }

    public async Task InstallLicenseTokenAsync(string rawToken, CancellationToken cancellationToken = default)
    {
        var validation = ValidateToken(rawToken);
        if (!validation.IsValid && validation.Status != LicenseStatus.GracePeriod)
        {
            throw new InvalidOperationException($"Cannot install invalid license token: {validation.Message}");
        }

        Directory.CreateDirectory(_configDirectory);
        await File.WriteAllTextAsync(_licenseFilePath, rawToken.Trim(), cancellationToken);
    }

    public Task RemoveInstalledLicenseAsync(CancellationToken cancellationToken = default)
    {
        if (File.Exists(_licenseFilePath))
        {
            File.Delete(_licenseFilePath);
        }
        return Task.CompletedTask;
    }

    public string GenerateSignedToken(
        string customerEmail,
        string organizationName,
        PlanTier plan,
        int validityDays,
        int maxMonthlyScans,
        IEnumerable<FeatureEntitlement>? customFeatures = null)
    {
        var now = DateTimeOffset.UtcNow;
        var expires = now.AddDays(validityDays);

        var features = customFeatures?.Distinct().ToList() ?? GetDefaultFeaturesForPlan(plan);

        var partialToken = new LicenseToken(
            LicenseId: Guid.NewGuid().ToString("N"),
            CustomerEmail: customerEmail,
            OrganizationName: organizationName,
            Plan: plan,
            AllowedFeatures: features,
            IssuedAtUtc: now,
            ExpiresAtUtc: expires,
            MaxMonthlyScans: maxMonthlyScans,
            Signature: string.Empty);

        var signature = ComputeSignature(partialToken, _signingKey);
        var finalToken = partialToken with { Signature = signature };

        var json = JsonSerializer.Serialize(finalToken, s_jsonWriteOptions);
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(json));
    }

    public static List<FeatureEntitlement> GetDefaultFeaturesForPlan(PlanTier plan)
    {
        return plan switch
        {
            PlanTier.Community => new List<FeatureEntitlement>
            {
                FeatureEntitlement.BasicScan
            },
            PlanTier.Professional => new List<FeatureEntitlement>
            {
                FeatureEntitlement.BasicScan,
                FeatureEntitlement.CallChainingAnalysis,
                FeatureEntitlement.DependencyInjectionResolution,
                FeatureEntitlement.SarifExport,
                FeatureEntitlement.PrSummary,
                FeatureEntitlement.RegistrySync
            },
            PlanTier.Business => new List<FeatureEntitlement>
            {
                FeatureEntitlement.BasicScan,
                FeatureEntitlement.CallChainingAnalysis,
                FeatureEntitlement.DependencyInjectionResolution,
                FeatureEntitlement.SarifExport,
                FeatureEntitlement.PrSummary,
                FeatureEntitlement.RegistrySync,
                FeatureEntitlement.CandidateManagement,
                FeatureEntitlement.MultiRepoMonitoring
            },
            PlanTier.Enterprise => new List<FeatureEntitlement>
            {
                FeatureEntitlement.BasicScan,
                FeatureEntitlement.CallChainingAnalysis,
                FeatureEntitlement.DependencyInjectionResolution,
                FeatureEntitlement.SarifExport,
                FeatureEntitlement.PrSummary,
                FeatureEntitlement.RegistrySync,
                FeatureEntitlement.CandidateManagement,
                FeatureEntitlement.MultiRepoMonitoring,
                FeatureEntitlement.CustomRegistry,
                FeatureEntitlement.UnlimitedScans
            },
            _ => new List<FeatureEntitlement> { FeatureEntitlement.BasicScan }
        };
    }

    private static string ComputeSignature(LicenseToken token, byte[] key)
    {
        var sortedFeatures = string.Join(",", token.AllowedFeatures.OrderBy(f => f.ToString()));
        var payload = $"{token.LicenseId}|{token.CustomerEmail}|{token.OrganizationName}|{token.Plan}|{token.ExpiresAtUtc.ToUnixTimeSeconds()}|{token.MaxMonthlyScans}|{sortedFeatures}";

        using var hmac = new HMACSHA256(key);
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(payload));
        return Convert.ToBase64String(hash);
    }
}
