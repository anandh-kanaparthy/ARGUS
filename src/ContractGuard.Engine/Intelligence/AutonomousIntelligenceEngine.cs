using System.Diagnostics;
using System.Text.Json;
using ContractGuard.Core.Models;
using ContractGuard.Engine.Intelligence.Adapters;

namespace ContractGuard.Engine.Intelligence;

public interface IAutonomousIntelligenceEngine
{
    IReadOnlyList<ProviderSourceDefinition> GetAllSources(string? providerFilter = null);
    SourceTrackingState GetSourceTrackingState();
    Task<IntelligenceSyncReport> SyncAsync(IntelligenceSyncOptions options, CancellationToken cancellationToken = default);
}

public class AutonomousIntelligenceEngine : IAutonomousIntelligenceEngine
{
    private readonly List<IProviderSourceAdapter> _adapters;
    private readonly ISourceEvidenceFetcher _fetcher;
    private readonly IChangeClassifier _classifier;
    private readonly IChangeValidator _validator;
    private readonly string _candidateDir;
    private readonly string _productionDir;
    private readonly string _stateFilePath;

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    public AutonomousIntelligenceEngine(
        IEnumerable<IProviderSourceAdapter>? adapters = null,
        ISourceEvidenceFetcher? fetcher = null,
        IChangeClassifier? classifier = null,
        IChangeValidator? validator = null,
        string? candidateDir = null,
        string? productionDir = null,
        string? stateFilePath = null)
    {
        _adapters = adapters?.ToList() ?? new List<IProviderSourceAdapter>
        {
            new StripeSourceAdapter(),
            new OpenAiSourceAdapter(),
            new TwilioSourceAdapter(),
            new AwsSourceAdapter(),
            new AzureSourceAdapter()
        };

        _fetcher = fetcher ?? new HttpSourceEvidenceFetcher();
        _classifier = classifier ?? new ChangeClassifier();
        _validator = validator ?? new ChangeValidator();

        _candidateDir = candidateDir ?? Path.Combine(Directory.GetCurrentDirectory(), "registry", "candidates");
        _productionDir = productionDir ?? Path.Combine(Directory.GetCurrentDirectory(), "registry", "changes");
        _stateFilePath = stateFilePath ?? Path.Combine(Directory.GetCurrentDirectory(), "registry", "sources.json");
    }

    public IReadOnlyList<ProviderSourceDefinition> GetAllSources(string? providerFilter = null)
    {
        return _adapters
            .Where(a => string.IsNullOrEmpty(providerFilter) || a.ProviderId.Equals(providerFilter, StringComparison.OrdinalIgnoreCase))
            .SelectMany(a => a.GetSources())
            .ToList();
    }

    public SourceTrackingState GetSourceTrackingState()
    {
        if (File.Exists(_stateFilePath))
        {
            try
            {
                var json = File.ReadAllText(_stateFilePath);
                var state = JsonSerializer.Deserialize<SourceTrackingState>(json, JsonOptions);
                if (state != null) return state;
            }
            catch
            {
            }
        }

        return new SourceTrackingState(DateTimeOffset.MinValue, Array.Empty<SourceTrackingRecord>());
    }

    public async Task<IntelligenceSyncReport> SyncAsync(IntelligenceSyncOptions options, CancellationToken cancellationToken = default)
    {
        var stopwatch = Stopwatch.StartNew();
        var startTime = DateTimeOffset.UtcNow;

        var sources = GetAllSources(options.ProviderFilter);
        if (!string.IsNullOrEmpty(options.SourceFilter))
        {
            sources = sources.Where(s => s.SourceId.Equals(options.SourceFilter, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        var currentState = GetSourceTrackingState();
        var stateMap = currentState.Sources.ToDictionary(s => s.SourceId, StringComparer.OrdinalIgnoreCase);

        var existingProductionChanges = LoadChangesFromDirectory(_productionDir);
        var existingCandidateChanges = LoadChangesFromDirectory(_candidateDir);

        var existingIds = new HashSet<string>(existingProductionChanges.Select(c => c.ChangeId)
            .Concat(existingCandidateChanges.Select(c => c.ChangeId)), StringComparer.OrdinalIgnoreCase);

        var existingSummaries = new HashSet<string>(existingProductionChanges.Select(c => $"{c.Provider}::{c.Summary}")
            .Concat(existingCandidateChanges.Select(c => $"{c.Provider}::{c.Summary}")), StringComparer.OrdinalIgnoreCase);

        var updatedTrackingRecords = new List<SourceTrackingRecord>();
        var newCandidatesByProvider = new Dictionary<string, List<UpstreamChange>>(StringComparer.OrdinalIgnoreCase);

        int sourcesSucceeded = 0;
        int sourcesFailed = 0;
        int candidatesDiscovered = 0;
        int candidatesWritten = 0;
        int duplicatesSkipped = 0;

        var errors = new List<string>();
        var warnings = new List<string>();

        foreach (var source in sources)
        {
            cancellationToken.ThrowIfCancellationRequested();

            stateMap.TryGetValue(source.SourceId, out var prevRecord);
            string? prevHash = prevRecord?.LastContentSha256;

            var adapter = _adapters.FirstOrDefault(a => a.ProviderId.Equals(source.ProviderId, StringComparison.OrdinalIgnoreCase));
            if (adapter == null)
            {
                warnings.Add($"No adapter registered for provider '{source.ProviderId}'.");
                continue;
            }

            RawSourceEvidence? evidence;
            try
            {
                evidence = await _fetcher.FetchEvidenceAsync(source, prevHash, cancellationToken);
            }
            catch (Exception ex)
            {
                sourcesFailed++;
                errors.Add($"Failed fetching source '{source.SourceId}': {ex.Message}");
                if (prevRecord != null) updatedTrackingRecords.Add(prevRecord with { LastErrorMessage = ex.Message });
                continue;
            }

            if (evidence == null)
            {
                // Content not changed or remote unavailable
                sourcesSucceeded++;
                if (prevRecord != null)
                {
                    updatedTrackingRecords.Add(prevRecord with { LastCheckedAtUtc = DateTimeOffset.UtcNow });
                    duplicatesSkipped += prevRecord.DiscoveredRecordCount;
                }
                continue;
            }

            // Check if content hash matches previous
            if (!string.IsNullOrEmpty(prevHash) && prevHash.Equals(evidence.ContentSha256, StringComparison.OrdinalIgnoreCase))
            {
                sourcesSucceeded++;
                duplicatesSkipped += prevRecord?.DiscoveredRecordCount ?? 0;
                if (prevRecord != null)
                {
                    updatedTrackingRecords.Add(prevRecord with { LastCheckedAtUtc = DateTimeOffset.UtcNow });
                }
                continue;
            }

            // Parse evidence
            IReadOnlyList<UpstreamChange> parsedChanges;
            try
            {
                parsedChanges = await adapter.ParseEvidenceAsync(evidence, _classifier, cancellationToken);
                sourcesSucceeded++;
            }
            catch (Exception ex)
            {
                sourcesFailed++;
                errors.Add($"Failed parsing evidence for source '{source.SourceId}': {ex.Message}");
                continue;
            }

            candidatesDiscovered += parsedChanges.Count;
            int sourceNewCandidates = 0;

            foreach (var change in parsedChanges)
            {
                // Duplicate detection
                var summaryKey = $"{change.Provider}::{change.Summary}";
                if (existingIds.Contains(change.ChangeId) || existingSummaries.Contains(summaryKey))
                {
                    duplicatesSkipped++;
                    continue;
                }

                // Validate change
                var validation = _validator.ValidateChange(change);
                if (!validation.IsValid)
                {
                    warnings.Add($"Candidate '{change.ChangeId}' from '{source.SourceId}' has validation errors: {string.Join("; ", validation.Errors)}");
                    continue;
                }

                if (!newCandidatesByProvider.TryGetValue(change.Provider, out var list))
                {
                    list = new List<UpstreamChange>();
                    newCandidatesByProvider[change.Provider] = list;
                }

                list.Add(change);
                existingIds.Add(change.ChangeId);
                existingSummaries.Add(summaryKey);
                sourceNewCandidates++;
            }

            updatedTrackingRecords.Add(new SourceTrackingRecord(
                SourceId: source.SourceId,
                ProviderId: source.ProviderId,
                SourceUrl: source.SourceUrl,
                LastContentSha256: evidence.ContentSha256,
                LastCheckedAtUtc: DateTimeOffset.UtcNow,
                LastModifiedAtUtc: DateTimeOffset.UtcNow,
                DiscoveredRecordCount: sourceNewCandidates
            ));
        }

        // Write new candidates to candidate directory (unless DryRun)
        if (!options.DryRun && newCandidatesByProvider.Count > 0)
        {
            Directory.CreateDirectory(_candidateDir);
            foreach (var (provider, newChanges) in newCandidatesByProvider)
            {
                var candidateFile = Path.Combine(_candidateDir, $"{provider.ToLowerInvariant()}.json");
                var merged = new List<UpstreamChange>();

                if (File.Exists(candidateFile))
                {
                    try
                    {
                        var json = File.ReadAllText(candidateFile);
                        var existing = JsonSerializer.Deserialize<List<UpstreamChange>>(json, JsonOptions);
                        if (existing != null) merged.AddRange(existing);
                    }
                    catch
                    {
                    }
                }

                merged.AddRange(newChanges);
                File.WriteAllText(candidateFile, JsonSerializer.Serialize(merged, JsonOptions));
                candidatesWritten += newChanges.Count;
            }
        }
        else
        {
            candidatesWritten = newCandidatesByProvider.Values.Sum(v => v.Count);
        }

        // Save updated tracking state (unless DryRun)
        if (!options.DryRun)
        {
            var newState = new SourceTrackingState(DateTimeOffset.UtcNow, updatedTrackingRecords);
            var stateDir = Path.GetDirectoryName(_stateFilePath);
            if (!string.IsNullOrEmpty(stateDir)) Directory.CreateDirectory(stateDir);
            File.WriteAllText(_stateFilePath, JsonSerializer.Serialize(newState, JsonOptions));
        }

        stopwatch.Stop();
        int awaitingReviewCount = Directory.Exists(_candidateDir)
            ? LoadChangesFromDirectory(_candidateDir).Count
            : (options.DryRun ? candidatesWritten : 0);

        return new IntelligenceSyncReport(
            StartedAtUtc: startTime,
            CompletedAtUtc: DateTimeOffset.UtcNow,
            DurationMs: stopwatch.ElapsedMilliseconds,
            SourcesChecked: sources.Count,
            SourcesSucceeded: sourcesSucceeded,
            SourcesFailed: sourcesFailed,
            CandidatesDiscovered: candidatesDiscovered,
            CandidatesWritten: candidatesWritten,
            DuplicatesSkipped: duplicatesSkipped,
            RecordsAwaitingReview: awaitingReviewCount,
            Errors: errors,
            Warnings: warnings
        );
    }

    private static List<UpstreamChange> LoadChangesFromDirectory(string dir)
    {
        var list = new List<UpstreamChange>();
        if (!Directory.Exists(dir)) return list;

        foreach (var file in Directory.GetFiles(dir, "*.json", SearchOption.AllDirectories))
        {
            if (Path.GetFileName(file).Equals("sources.json", StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                var json = File.ReadAllText(file);
                if (json.TrimStart().StartsWith('['))
                {
                    var items = JsonSerializer.Deserialize<List<UpstreamChange>>(json, JsonOptions);
                    if (items != null) list.AddRange(items);
                }
                else
                {
                    var single = JsonSerializer.Deserialize<UpstreamChange>(json, JsonOptions);
                    if (single != null) list.Add(single);
                }
            }
            catch
            {
            }
        }

        return list;
    }
}
