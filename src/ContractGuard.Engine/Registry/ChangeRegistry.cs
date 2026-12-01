using System.Text.Json;
using ContractGuard.Core.Models;
using ContractGuard.Core.Versioning;
using NuGet.Versioning;

namespace ContractGuard.Engine.Registry;

public record RegistryValidationResult(
    bool IsValid,
    int LoadedCount,
    IReadOnlyList<string> Errors
);

public interface IChangeRegistry
{
    IReadOnlyList<UpstreamChange> GetChangesForProvider(string provider);
    IReadOnlyList<UpstreamChange> GetAllChanges();
    UpstreamChange? GetChangeById(string changeId);
    RegistryValidationResult ValidateRegistry(string? directoryPath = null);
}

public class ChangeRegistry : IChangeRegistry
{
    private readonly List<UpstreamChange> _changes = new();

    public ChangeRegistry(string? customDirectory = null)
    {
        LoadDefaultOrCustomChanges(customDirectory);
    }

    public IReadOnlyList<UpstreamChange> GetChangesForProvider(string provider)
    {
        return _changes.Where(c => c.Provider.Equals(provider, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    public IReadOnlyList<UpstreamChange> GetAllChanges() => _changes.AsReadOnly();

    public UpstreamChange? GetChangeById(string changeId)
    {
        return _changes.FirstOrDefault(c => c.ChangeId.Equals(changeId, StringComparison.OrdinalIgnoreCase));
    }

    public RegistryValidationResult ValidateRegistry(string? directoryPath = null)
    {
        var errors = new List<string>();
        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var changesToValidate = new List<UpstreamChange>(_changes);

        if (!string.IsNullOrEmpty(directoryPath) && Directory.Exists(directoryPath))
        {
            changesToValidate = LoadFromDirectory(directoryPath, errors);
        }

        foreach (var change in changesToValidate)
        {
            if (string.IsNullOrWhiteSpace(change.ChangeId))
            {
                errors.Add("Encountered record with missing or empty 'ChangeId'.");
            }
            else if (!seenIds.Add(change.ChangeId))
            {
                errors.Add($"Duplicate ChangeId detected: '{change.ChangeId}'.");
            }

            if (string.IsNullOrWhiteSpace(change.Provider))
            {
                errors.Add($"Change '{change.ChangeId}' is missing 'Provider'.");
            }

            if (string.IsNullOrWhiteSpace(change.AffectedSymbol) && string.IsNullOrWhiteSpace(change.AffectedEndpoint))
            {
                errors.Add($"Change '{change.ChangeId}' must specify either 'AffectedSymbol' or 'AffectedEndpoint'.");
            }

            if (string.IsNullOrWhiteSpace(change.SourceUrl))
            {
                errors.Add($"Change '{change.ChangeId}' is missing mandatory 'SourceUrl'.");
            }
            else if (!Uri.TryCreate(change.SourceUrl, UriKind.Absolute, out _))
            {
                errors.Add($"Change '{change.ChangeId}' has invalid SourceUrl: '{change.SourceUrl}'.");
            }

            if (string.IsNullOrWhiteSpace(change.AffectedVersionRange))
            {
                errors.Add($"Change '{change.ChangeId}' has empty 'AffectedVersionRange'.");
            }
            else
            {
                var normalizedRange = VersionRangeMatcher.NormalizeRange(change.AffectedVersionRange);
                if (!VersionRange.TryParse(normalizedRange, out _))
                {
                    errors.Add($"Change '{change.ChangeId}' has invalid SemVer AffectedVersionRange: '{change.AffectedVersionRange}'.");
                }
            }

            if (change.Status != ChangeVerificationStatus.Verified)
            {
                errors.Add($"Change '{change.ChangeId}' must have Status 'Verified' to be included in production registry (actual: '{change.Status}').");
            }
        }

        return new RegistryValidationResult(
            IsValid: errors.Count == 0,
            LoadedCount: changesToValidate.Count,
            Errors: errors
        );
    }

    private void LoadDefaultOrCustomChanges(string? customDirectory)
    {
        if (!string.IsNullOrEmpty(customDirectory) && Directory.Exists(customDirectory))
        {
            var errors = new List<string>();
            var loaded = LoadFromDirectory(customDirectory, errors);
            _changes.AddRange(loaded.Where(c => c.Status == ChangeVerificationStatus.Verified));
            return;
        }

        // Built-in verified upstream changes
        var byId = new Dictionary<string, UpstreamChange>(StringComparer.OrdinalIgnoreCase);
        foreach (var builtIn in GetBuiltInChanges())
        {
            byId[builtIn.ChangeId] = builtIn;
        }

        // Also merge verified records from local registry/changes if present
        var localChangesDir = Path.Combine(Directory.GetCurrentDirectory(), "registry", "changes");
        if (Directory.Exists(localChangesDir))
        {
            var errors = new List<string>();
            var localChanges = LoadFromDirectory(localChangesDir, errors);
            foreach (var local in localChanges.Where(c => c.Status == ChangeVerificationStatus.Verified))
            {
                byId[local.ChangeId] = local;
            }
        }

        _changes.AddRange(byId.Values);
    }

    private static List<UpstreamChange> LoadFromDirectory(string directory, List<string> errors)
    {
        var list = new List<UpstreamChange>();
        var files = Directory.GetFiles(directory, "*.json", SearchOption.AllDirectories);

        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };

        foreach (var file in files)
        {
            try
            {
                var json = File.ReadAllText(file);
                if (json.TrimStart().StartsWith('['))
                {
                    var items = JsonSerializer.Deserialize<List<UpstreamChange>>(json, options);
                    if (items != null) list.AddRange(items);
                }
                else
                {
                    var single = JsonSerializer.Deserialize<UpstreamChange>(json, options);
                    if (single != null) list.Add(single);
                }
            }
            catch (Exception ex)
            {
                errors.Add($"Error parsing registry file '{file}': {ex.Message}");
            }
        }

        return list;
    }

    public static IReadOnlyList<UpstreamChange> GetBuiltInChanges()
    {
        return new List<UpstreamChange>
        {
            // 1. Stripe.net v44 / API upgrade: PaymentMethodTypes deprecation & PaymentIntentService updates
            new(
                ChangeId: "STRIPE-2024-001",
                Provider: "stripe",
                ProductOrApi: "PaymentIntents",
                Category: ChangeCategory.Deprecation,
                AffectedSymbol: "PaymentIntentService.CreateAsync",
                AffectedField: "PaymentMethodTypes",
                AffectedEndpoint: "/v1/payment_intents",
                AffectedVersionRange: "< 44.0.0",
                Severity: ChangeSeverity.High,
                Summary: "PaymentMethodTypes manual array is deprecated in favor of automatic payment methods and new Stripe.net v44 contract requirements.",
                OldBehavior: "Manual list of payment method strings was passed directly in PaymentIntentCreateOptions.PaymentMethodTypes.",
                NewBehavior: "Stripe API requires AutomaticPaymentMethods configuration or modern PaymentMethodConfiguration IDs.",
                RecommendedAction: "Migrate PaymentIntentCreateOptions to AutomaticPaymentMethods = new PaymentIntentAutomaticPaymentMethodsOptions { Enabled = true }.",
                SourceUrl: "https://docs.stripe.com/upgrades#2024-04-10",
                PublishedAt: "2024-04-10",
                EffectiveAt: "2024-04-10",
                VerifiedAt: "2024-11-01",
                Status: ChangeVerificationStatus.Verified
            ),

            // 2. Stripe.net: ChargeService creation migration
            new(
                ChangeId: "STRIPE-2024-002",
                Provider: "stripe",
                ProductOrApi: "Charges",
                Category: ChangeCategory.BreakingChange,
                AffectedSymbol: "ChargeService.Create",
                AffectedField: null,
                AffectedEndpoint: "/v1/charges",
                AffectedVersionRange: "< 44.0.0",
                Severity: ChangeSeverity.Medium,
                Summary: "Charges API direct card creation is discouraged and strictly restricted in favor of PaymentIntents for 3DS compliance.",
                OldBehavior: "Direct charges created via ChargeService.Create with card tokens.",
                NewBehavior: "PaymentIntentService must be used to handle asynchronous authorization and Strong Customer Authentication (SCA).",
                RecommendedAction: "Replace ChargeService.Create invocations with PaymentIntentService.Create.",
                SourceUrl: "https://docs.stripe.com/payments/payment-intents/migration/charges",
                PublishedAt: "2024-01-15",
                EffectiveAt: "2024-01-15",
                VerifiedAt: "2024-11-01",
                Status: ChangeVerificationStatus.Verified
            ),

            // 3. OpenAI SDK 2.0 Breaking Architectural Redesign
            new(
                ChangeId: "OPENAI-2024-001",
                Provider: "openai",
                ProductOrApi: "Chat",
                Category: ChangeCategory.BreakingChange,
                AffectedSymbol: "OpenAIClient.GetChatCompletions",
                AffectedField: null,
                AffectedEndpoint: "https://api.openai.com/v1/chat/completions",
                AffectedVersionRange: "< 2.0.0",
                Severity: ChangeSeverity.Critical,
                Summary: "OpenAI .NET SDK 2.0 completely replaced OpenAIClient monolithic methods with specialized clients (ChatClient, EmbeddingClient).",
                OldBehavior: "Client called openAiClient.GetChatClient().GetChatCompletionsAsync().",
                NewBehavior: "Instantiate ChatClient directly or use openAiClient.GetChatClient(model).CompleteChatAsync().",
                RecommendedAction: "Update code to instantiate ChatClient and invoke CompleteChatAsync.",
                SourceUrl: "https://github.com/openai/openai-dotnet/releases/tag/v2.0.0",
                PublishedAt: "2024-09-27",
                EffectiveAt: "2024-09-27",
                VerifiedAt: "2024-11-01",
                Status: ChangeVerificationStatus.Verified
            ),

            // 4. Twilio SDK MessageResource.Create signature updates
            new(
                ChangeId: "TWILIO-2024-001",
                Provider: "twilio",
                ProductOrApi: "Messaging",
                Category: ChangeCategory.BehaviorChange,
                AffectedSymbol: "MessageResource.Create",
                AffectedField: "messagingServiceSid",
                AffectedEndpoint: "https://api.twilio.com/2010-04-01/Accounts/{AccountSid}/Messages.json",
                AffectedVersionRange: "< 6.0.0",
                Severity: ChangeSeverity.Medium,
                Summary: "Twilio legacy messaging endpoint requires alphanumeric sender ID registration or MessagingServiceSid in major regions.",
                OldBehavior: "Unregistered raw from phone numbers allowed without campaign registration.",
                NewBehavior: "Unregistered messages receive 30008 / 30034 delivery filtering errors.",
                RecommendedAction: "Specify MessagingServiceSid or register Brand & Campaign with A2P 10DLC.",
                SourceUrl: "https://help.twilio.com/articles/1260800720410",
                PublishedAt: "2023-08-31",
                EffectiveAt: "2023-08-31",
                VerifiedAt: "2024-11-01",
                Status: ChangeVerificationStatus.Verified
            ),

            // 5. AWS SDK Amazon S3 Path-Style Deprecation
            new(
                ChangeId: "AWS-2024-001",
                Provider: "aws",
                ProductOrApi: "AmazonS3",
                Category: ChangeCategory.Deprecation,
                AffectedSymbol: "AmazonS3Client.PutObjectAsync",
                AffectedField: "ForcePathStyle",
                AffectedEndpoint: null,
                AffectedVersionRange: "< 3.7.400.0",
                Severity: ChangeSeverity.High,
                Summary: "Path-style addressing (ForcePathStyle) is deprecated in favor of virtual-hosted-style addressing for Amazon S3 endpoints.",
                OldBehavior: "AmazonS3Config.ForcePathStyle = true allowed bucket access via https://s3.amazonaws.com/{bucket}/key.",
                NewBehavior: "Amazon S3 buckets require virtual-hosted style (https://{bucket}.s3.amazonaws.com/key); path-style addressing is phased out.",
                RecommendedAction: "Remove ForcePathStyle = true or configure AmazonS3Config to use virtual-hosted style addressing.",
                SourceUrl: "https://aws.amazon.com/blogs/aws/amazon-s3-path-deprecation-plan-the-rest-of-the-story/",
                PublishedAt: "2020-09-23",
                EffectiveAt: "2024-04-01",
                VerifiedAt: "2024-11-01",
                Status: ChangeVerificationStatus.Verified
            ),

            // 6. Azure Storage Legacy v11 SDK Deprecation & Modern v12 Migration
            new(
                ChangeId: "AZURE-2024-001",
                Provider: "azure",
                ProductOrApi: "StorageBlobs",
                Category: ChangeCategory.BreakingChange,
                AffectedSymbol: "CloudBlockBlob.UploadFromStreamAsync",
                AffectedField: null,
                AffectedEndpoint: null,
                AffectedVersionRange: "< 12.0.0",
                Severity: ChangeSeverity.Critical,
                Summary: "Legacy WindowsAzure.Storage / Microsoft.Azure.Storage.Blob v11 SDK is retired in favor of Azure.Storage.Blobs v12.",
                OldBehavior: "CloudStorageAccount.CreateCloudBlobClient() and CloudBlockBlob.UploadFromStreamAsync() used for blob uploads.",
                NewBehavior: "Modern Azure Blob service requires Azure.Storage.Blobs BlobServiceClient and BlobClient.UploadAsync().",
                RecommendedAction: "Upgrade package to Azure.Storage.Blobs v12+ and migrate CloudBlockBlob to BlobClient.",
                SourceUrl: "https://learn.microsoft.com/en-us/azure/storage/blobs/storage-quickstart-blobs-dotnet",
                PublishedAt: "2023-03-31",
                EffectiveAt: "2024-03-31",
                VerifiedAt: "2024-11-01",
                Status: ChangeVerificationStatus.Verified
            )
        };
    }
}
