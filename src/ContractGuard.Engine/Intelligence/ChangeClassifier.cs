using System.Text.RegularExpressions;
using ContractGuard.Core.Models;
using ContractGuard.Core.Versioning;
using NuGet.Versioning;

namespace ContractGuard.Engine.Intelligence;

public interface IChangeClassifier
{
    ChangeCategory ClassifyCategory(string title, string body);
    ChangeSeverity ClassifySeverity(ChangeCategory category, string title, string body);
    string? ExtractAffectedVersionRange(string title, string body, string? releaseTag = null);
    (string? Symbol, string? Field, string? Endpoint) ExtractAffectedTargets(string provider, string title, string body);
    string GenerateRecommendedAction(ChangeCategory category, string? symbol, string? field, string? newTarget = null);
}

public class ChangeClassifier : IChangeClassifier
{
    private static readonly Regex VersionRegex = new(@"\b(?:v|version\s*)?(\d+\.\d+(?:\.\d+)?)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex SymbolRegex = new(@"\b([A-Z][a-zA-Z0-9_]+\.[A-Z][a-zA-Z0-9_]+)\b", RegexOptions.Compiled);
    private static readonly Regex EndpointRegex = new(@"(?:https?://[^\s""'>]+|/(?:v\d+|[a-zA-Z0-9_-]+)/[a-zA-Z0-9_/-]+)", RegexOptions.Compiled);

    public ChangeCategory ClassifyCategory(string title, string body)
    {
        var text = $"{title} {body}";

        if (ContainsAny(text, "sunset", "retired", "retirement", "shut down", "end of life", "eol"))
        {
            return ChangeCategory.ServiceRetirement;
        }

        if (ContainsAny(text, "breaking change", "breaking", "incompatible change", "backward incompatible", "backwards incompatible"))
        {
            return ChangeCategory.BreakingChange;
        }

        if (ContainsAny(text, "deprecated", "deprecation", "obsolete", "phasing out", "will be removed"))
        {
            return ChangeCategory.Deprecation;
        }

        if (ContainsAny(text, "removed parameter", "removed field", "field removed", "parameter removed", "dropping support for field"))
        {
            return ChangeCategory.RequestParameterChanged;
        }

        if (ContainsAny(text, "authentication", "api key", "oauth", "credential", "10dlc", "authorization header"))
        {
            return ChangeCategory.AuthenticationChange;
        }

        if (ContainsAny(text, "endpoint retired", "endpoint removed", "path removed", "route removed"))
        {
            return ChangeCategory.EndpointRetired;
        }

        if (ContainsAny(text, "upgrade to", "migration guide", "migrating from", "major release", "redesign", "v2.0", "v12.0"))
        {
            return ChangeCategory.SdkVersionMigration;
        }

        if (ContainsAny(text, "behavior change", "behaviour change", "changed default", "default value changed", "new behavior"))
        {
            return ChangeCategory.BehaviorChange;
        }

        if (ContainsAny(text, "security update", "cve-", "vulnerability", "patch"))
        {
            return ChangeCategory.SecurityRelatedChange;
        }

        return ChangeCategory.Informational;
    }

    public ChangeSeverity ClassifySeverity(ChangeCategory category, string title, string body)
    {
        var text = $"{title} {body}";

        if (category == ChangeCategory.ServiceRetirement ||
            (category == ChangeCategory.BreakingChange && ContainsAny(text, "major", "completely replaced", "rewrite", "removed")))
        {
            return ChangeSeverity.Critical;
        }

        if (category is ChangeCategory.Deprecation or ChangeCategory.EndpointRetired or ChangeCategory.RequestParameterChanged)
        {
            return ChangeSeverity.High;
        }

        if (category is ChangeCategory.BehaviorChange or ChangeCategory.AuthenticationChange or ChangeCategory.SdkVersionMigration)
        {
            return ChangeSeverity.Medium;
        }

        return ChangeSeverity.Low;
    }

    public string? ExtractAffectedVersionRange(string title, string body, string? releaseTag = null)
    {
        // 1. If release tag is provided (e.g. "v2.0.0", "44.0.0", "v12.0.0"), the affected legacy range is < NewVersion
        if (!string.IsNullOrEmpty(releaseTag))
        {
            var match = VersionRegex.Match(releaseTag);
            if (match.Success && NuGetVersion.TryParse(match.Groups[1].Value, out var parsedVersion))
            {
                return $"< {parsedVersion}";
            }
        }

        // 2. Look for explicit version mentions in text like "prior to 44.0.0", "before 2.0.0", "versions < 12.0.0"
        var text = $"{title} {body}";
        var rangePattern = new Regex(@"(?:prior to|before|less than|<|versions?\s*earlier than)\s*(?:v)?(\d+\.\d+(?:\.\d+)?)", RegexOptions.IgnoreCase);
        var rangeMatch = rangePattern.Match(text);
        if (rangeMatch.Success && NuGetVersion.TryParse(rangeMatch.Groups[1].Value, out var ver))
        {
            return $"< {ver}";
        }

        return null;
    }

    public (string? Symbol, string? Field, string? Endpoint) ExtractAffectedTargets(string provider, string title, string body)
    {
        var text = $"{title} {body}";
        string? matchedSymbol = null;
        string? matchedField = null;
        string? matchedEndpoint = null;

        // Extract endpoints
        var endpointMatch = EndpointRegex.Match(text);
        if (endpointMatch.Success)
        {
            matchedEndpoint = endpointMatch.Value;
        }

        // Extract known symbol by provider
        switch (provider.ToLowerInvariant())
        {
            case "stripe":
                if (text.Contains("PaymentIntent", StringComparison.OrdinalIgnoreCase))
                {
                    matchedSymbol = "PaymentIntentService.CreateAsync";
                }
                else if (text.Contains("Charge", StringComparison.OrdinalIgnoreCase))
                {
                    matchedSymbol = "ChargeService.Create";
                }

                if (text.Contains("PaymentMethodTypes", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("payment_method_types", StringComparison.OrdinalIgnoreCase))
                {
                    matchedField = "PaymentMethodTypes";
                }
                break;

            case "openai":
                if (text.Contains("OpenAIClient", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("GetChatCompletions", StringComparison.OrdinalIgnoreCase))
                {
                    matchedSymbol = "OpenAIClient.GetChatCompletions";
                }
                else if (text.Contains("ChatClient", StringComparison.OrdinalIgnoreCase))
                {
                    matchedSymbol = "ChatClient.CompleteChatAsync";
                }
                break;

            case "twilio":
                if (text.Contains("MessageResource", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("Messages", StringComparison.OrdinalIgnoreCase))
                {
                    matchedSymbol = "MessageResource.Create";
                }

                if (text.Contains("MessagingServiceSid", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("10dlc", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("messaging_service_sid", StringComparison.OrdinalIgnoreCase))
                {
                    matchedField = "messagingServiceSid";
                }
                break;

            case "aws":
                if (text.Contains("PutObject", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("S3", StringComparison.OrdinalIgnoreCase))
                {
                    matchedSymbol = "AmazonS3Client.PutObjectAsync";
                }

                if (text.Contains("ForcePathStyle", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("path-style", StringComparison.OrdinalIgnoreCase))
                {
                    matchedField = "ForcePathStyle";
                }
                break;

            case "azure":
                if (text.Contains("CloudBlockBlob", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("UploadFromStream", StringComparison.OrdinalIgnoreCase))
                {
                    matchedSymbol = "CloudBlockBlob.UploadFromStreamAsync";
                }
                else if (text.Contains("BlobClient", StringComparison.OrdinalIgnoreCase))
                {
                    matchedSymbol = "BlobClient.UploadAsync";
                }
                break;
        }

        // Fallback symbol extraction from regex
        if (matchedSymbol == null)
        {
            var symbolMatch = SymbolRegex.Match(text);
            if (symbolMatch.Success)
            {
                matchedSymbol = symbolMatch.Value;
            }
        }

        return (matchedSymbol, matchedField, matchedEndpoint);
    }

    public string GenerateRecommendedAction(ChangeCategory category, string? symbol, string? field, string? newTarget = null)
    {
        if (!string.IsNullOrEmpty(newTarget))
        {
            return $"Migrate invocations to use '{newTarget}'.";
        }

        return category switch
        {
            ChangeCategory.Deprecation => !string.IsNullOrEmpty(field)
                ? $"Remove deprecated field '{field}' and migrate to the modern configuration property."
                : $"Migrate invocations of deprecated symbol '{symbol ?? "API"}' to the recommended successor.",
            ChangeCategory.BreakingChange => $"Update client code to match new signature or instantiate modern specialized client for '{symbol ?? "target"}'.",
            ChangeCategory.ServiceRetirement => $"Immediately migrate all dependencies relying on '{symbol ?? "service"}' prior to service shutdown.",
            ChangeCategory.RequestParameterChanged => $"Update request payload to remove deprecated parameter '{field ?? "field"}'.",
            ChangeCategory.AuthenticationChange => "Update authentication credentials to adhere to new provider security requirements.",
            _ => $"Review official provider documentation for '{symbol ?? "integration"}' compatibility guidance."
        };
    }

    private static bool ContainsAny(string text, params string[] phrases)
    {
        foreach (var p in phrases)
        {
            if (text.Contains(p, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }
}
