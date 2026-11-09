using System.Text.Json;
using ContractGuard.Core.Models;

namespace ContractGuard.Engine.Intelligence;

public interface ICandidateManager
{
    IReadOnlyList<UpstreamChange> GetCandidates(string? provider = null);
    UpstreamChange? InspectCandidate(string changeId);
    bool VerifyCandidate(string changeId, string? reviewerNotes = null);
    bool RejectCandidate(string changeId, string reason);
}

public class CandidateManager : ICandidateManager
{
    private readonly string _candidateDir;
    private readonly string _productionDir;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    public CandidateManager(string? candidateDir = null, string? productionDir = null)
    {
        _candidateDir = candidateDir ?? Path.Combine(Directory.GetCurrentDirectory(), "registry", "candidates");
        _productionDir = productionDir ?? Path.Combine(Directory.GetCurrentDirectory(), "registry", "changes");
    }

    public IReadOnlyList<UpstreamChange> GetCandidates(string? provider = null)
    {
        var list = new List<UpstreamChange>();
        if (!Directory.Exists(_candidateDir)) return list;

        var files = Directory.GetFiles(_candidateDir, "*.json");
        foreach (var file in files)
        {
            var fileName = Path.GetFileNameWithoutExtension(file);
            if (!string.IsNullOrEmpty(provider) && !fileName.Equals(provider, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            try
            {
                var json = File.ReadAllText(file);
                var items = JsonSerializer.Deserialize<List<UpstreamChange>>(json, JsonOptions);
                if (items != null) list.AddRange(items);
            }
            catch
            {
            }
        }

        return list;
    }

    public UpstreamChange? InspectCandidate(string changeId)
    {
        return GetCandidates().FirstOrDefault(c => c.ChangeId.Equals(changeId, StringComparison.OrdinalIgnoreCase));
    }

    public bool VerifyCandidate(string changeId, string? reviewerNotes = null)
    {
        var candidate = InspectCandidate(changeId);
        if (candidate == null) return false;

        Directory.CreateDirectory(_productionDir);
        var prodFile = Path.Combine(_productionDir, $"{candidate.Provider.ToLowerInvariant()}.json");

        var productionList = new List<UpstreamChange>();
        if (File.Exists(prodFile))
        {
            try
            {
                var json = File.ReadAllText(prodFile);
                var existing = JsonSerializer.Deserialize<List<UpstreamChange>>(json, JsonOptions);
                if (existing != null) productionList.AddRange(existing);
            }
            catch
            {
            }
        }

        // Remove previous instance if already in production
        productionList.RemoveAll(c => c.ChangeId.Equals(changeId, StringComparison.OrdinalIgnoreCase));

        // Create verified record
        var verifiedRecord = candidate with
        {
            Status = ChangeVerificationStatus.Verified,
            VerifiedAt = DateTimeOffset.UtcNow.ToString("yyyy-MM-dd"),
            VerificationNotes = !string.IsNullOrEmpty(reviewerNotes)
                ? $"Verified by human reviewer: {reviewerNotes}"
                : "Verified and approved for production intelligence."
        };

        productionList.Add(verifiedRecord);
        File.WriteAllText(prodFile, JsonSerializer.Serialize(productionList, JsonOptions));

        // Remove from candidate file
        RemoveCandidate(candidate.Provider, changeId);
        return true;
    }

    public bool RejectCandidate(string changeId, string reason)
    {
        var candidate = InspectCandidate(changeId);
        if (candidate == null) return false;

        var candidateFile = Path.Combine(_candidateDir, $"{candidate.Provider.ToLowerInvariant()}.json");
        if (!File.Exists(candidateFile)) return false;

        try
        {
            var json = File.ReadAllText(candidateFile);
            var items = JsonSerializer.Deserialize<List<UpstreamChange>>(json, JsonOptions) ?? new List<UpstreamChange>();
            var index = items.FindIndex(c => c.ChangeId.Equals(changeId, StringComparison.OrdinalIgnoreCase));
            if (index >= 0)
            {
                items[index] = items[index] with
                {
                    Status = ChangeVerificationStatus.Rejected,
                    VerificationNotes = $"Rejected: {reason}"
                };
                File.WriteAllText(candidateFile, JsonSerializer.Serialize(items, JsonOptions));
                return true;
            }
        }
        catch
        {
        }

        return false;
    }

    private void RemoveCandidate(string provider, string changeId)
    {
        var candidateFile = Path.Combine(_candidateDir, $"{provider.ToLowerInvariant()}.json");
        if (!File.Exists(candidateFile)) return;

        try
        {
            var json = File.ReadAllText(candidateFile);
            var items = JsonSerializer.Deserialize<List<UpstreamChange>>(json, JsonOptions);
            if (items != null)
            {
                items.RemoveAll(c => c.ChangeId.Equals(changeId, StringComparison.OrdinalIgnoreCase));
                if (items.Count == 0)
                {
                    File.Delete(candidateFile);
                }
                else
                {
                    File.WriteAllText(candidateFile, JsonSerializer.Serialize(items, JsonOptions));
                }
            }
        }
        catch
        {
        }
    }
}
