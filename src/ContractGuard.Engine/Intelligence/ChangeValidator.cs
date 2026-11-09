using ContractGuard.Core.Models;
using ContractGuard.Core.Versioning;
using NuGet.Versioning;

namespace ContractGuard.Engine.Intelligence;

public interface IChangeValidator
{
    RecordValidationDetails ValidateChange(UpstreamChange change);
}

public class ChangeValidator : IChangeValidator
{
    private static readonly HashSet<string> RecognizedProviders = new(StringComparer.OrdinalIgnoreCase)
    {
        "stripe", "openai", "twilio", "aws", "azure"
    };

    private static readonly Dictionary<string, string[]> AuthoritativeDomains = new(StringComparer.OrdinalIgnoreCase)
    {
        ["stripe"] = new[] { "stripe.com", "docs.stripe.com", "github.com/stripe/" },
        ["openai"] = new[] { "openai.com", "platform.openai.com", "github.com/openai/" },
        ["twilio"] = new[] { "twilio.com", "help.twilio.com", "github.com/twilio/" },
        ["aws"] = new[] { "aws.amazon.com", "amazon.com", "github.com/aws/" },
        ["azure"] = new[] { "learn.microsoft.com", "azure.microsoft.com", "microsoft.com", "github.com/Azure/" }
    };

    private static readonly Dictionary<string, string[]> RecognizedProviderPackages = new(StringComparer.OrdinalIgnoreCase)
    {
        ["stripe"] = new[] { "Stripe.net" },
        ["openai"] = new[] { "OpenAI", "Azure.AI.OpenAI" },
        ["twilio"] = new[] { "Twilio" },
        ["aws"] = new[] { "AWSSDK.Core", "AWSSDK.S3" },
        ["azure"] = new[] { "Azure.Storage.Blobs", "Microsoft.Azure.Storage.Blob", "WindowsAzure.Storage" }
    };

    public RecordValidationDetails ValidateChange(UpstreamChange change)
    {
        var errors = new List<string>();
        var warnings = new List<string>();

        // 1. Check Provider
        if (string.IsNullOrWhiteSpace(change.Provider) || !RecognizedProviders.Contains(change.Provider))
        {
            errors.Add($"Unrecognized or missing provider: '{change.Provider}'. Supported providers: stripe, openai, twilio, aws, azure.");
        }

        // 2. Authoritative Source Check
        bool isAuthoritative = false;
        if (string.IsNullOrWhiteSpace(change.SourceUrl) || !Uri.TryCreate(change.SourceUrl, UriKind.Absolute, out var sourceUri))
        {
            errors.Add($"Invalid or missing SourceUrl: '{change.SourceUrl}'.");
        }
        else
        {
            if (AuthoritativeDomains.TryGetValue(change.Provider, out var allowedDomains))
            {
                isAuthoritative = allowedDomains.Any(domain =>
                    sourceUri.Host.EndsWith(domain, StringComparison.OrdinalIgnoreCase) ||
                    sourceUri.AbsoluteUri.Contains(domain, StringComparison.OrdinalIgnoreCase));

                if (!isAuthoritative)
                {
                    errors.Add($"Source URL '{change.SourceUrl}' is not from an authoritative domain for provider '{change.Provider}'. Allowed domains: {string.Join(", ", allowedDomains)}.");
                }
            }
            else
            {
                isAuthoritative = true;
            }
        }

        // 3. Recognized Package Check
        bool hasRecognizedPackage = false;
        if (!string.IsNullOrEmpty(change.PackageId))
        {
            if (RecognizedProviderPackages.TryGetValue(change.Provider, out var validPackages))
            {
                hasRecognizedPackage = validPackages.Any(p => p.Equals(change.PackageId, StringComparison.OrdinalIgnoreCase));
                if (!hasRecognizedPackage)
                {
                    warnings.Add($"PackageId '{change.PackageId}' is not in the recognized packages list for provider '{change.Provider}'.");
                }
            }
        }
        else
        {
            warnings.Add("Change record has no explicit PackageId assigned.");
        }

        // 4. Resolvable Symbol or Endpoint Check
        bool hasSymbolOrEndpoint = !string.IsNullOrWhiteSpace(change.AffectedSymbol) || !string.IsNullOrWhiteSpace(change.AffectedEndpoint);
        if (!hasSymbolOrEndpoint)
        {
            errors.Add("Record must specify at least one resolvable AffectedSymbol or AffectedEndpoint.");
        }

        // 5. Version Range Validation
        bool hasValidVersionRange = false;
        if (string.IsNullOrWhiteSpace(change.AffectedVersionRange))
        {
            errors.Add("Record has empty or missing AffectedVersionRange.");
        }
        else
        {
            // Verify with NuGet.Versioning
            var testRange = change.AffectedVersionRange.Trim();
            var normalizedRange = VersionRangeMatcher.NormalizeRange(testRange);
            if (testRange.StartsWith('<') || testRange.StartsWith('>') || testRange.StartsWith('[') || testRange.StartsWith('('))
            {
                hasValidVersionRange = VersionRange.TryParse(normalizedRange, out _) || VersionRange.TryParse(testRange, out _);
                if (!hasValidVersionRange)
                {
                    errors.Add($"AffectedVersionRange '{change.AffectedVersionRange}' is not a valid NuGet SemVer range.");
                }
            }
            else
            {
                // Exact version
                hasValidVersionRange = NuGetVersion.TryParse(testRange, out _);
                if (!hasValidVersionRange)
                {
                    errors.Add($"AffectedVersionRange '{change.AffectedVersionRange}' is not a valid NuGet version.");
                }
            }
        }

        // 6. Mandatory Descriptive Fields
        if (string.IsNullOrWhiteSpace(change.ChangeId))
        {
            errors.Add("Record has missing or empty ChangeId.");
        }

        if (string.IsNullOrWhiteSpace(change.Summary))
        {
            errors.Add("Record has missing or empty Summary.");
        }

        if (string.IsNullOrWhiteSpace(change.RecommendedAction))
        {
            errors.Add("Record has missing or empty RecommendedAction.");
        }

        return new RecordValidationDetails(
            IsValid: errors.Count == 0,
            IsAuthoritativeSource: isAuthoritative,
            HasRecognizedPackage: hasRecognizedPackage,
            HasResolvableSymbol: hasSymbolOrEndpoint,
            HasValidVersionRange: hasValidVersionRange,
            Errors: errors,
            Warnings: warnings
        );
    }
}
