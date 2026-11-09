using System.Security.Cryptography;
using System.Text;
using ContractGuard.Core.Models;

namespace ContractGuard.Engine.Intelligence;

public interface ISourceEvidenceFetcher
{
    Task<RawSourceEvidence?> FetchEvidenceAsync(
        ProviderSourceDefinition source,
        string? previousHash = null,
        CancellationToken cancellationToken = default);
}

public class HttpSourceEvidenceFetcher : ISourceEvidenceFetcher
{
    private readonly HttpClient _httpClient;

    public HttpSourceEvidenceFetcher(HttpClient? httpClient = null)
    {
        _httpClient = httpClient ?? new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(30)
        };

        if (!_httpClient.DefaultRequestHeaders.Contains("User-Agent"))
        {
            _httpClient.DefaultRequestHeaders.Add("User-Agent", "ARGUS-Intelligence-Engine/1.1 (+https://github.com/argus-dev/argus)");
        }
    }

    public async Task<RawSourceEvidence?> FetchEvidenceAsync(
        ProviderSourceDefinition source,
        string? previousHash = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await _httpClient.GetAsync(source.SourceUrl, HttpCompletionOption.ResponseContentRead, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            var content = await response.Content.ReadAsStringAsync(cancellationToken);
            var hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(content));
            var currentHash = Convert.ToHexString(hashBytes).ToLowerInvariant();

            string? etag = response.Headers.ETag?.Tag;
            string? lastModified = response.Content.Headers.LastModified?.ToString("R");

            return new RawSourceEvidence(
                SourceId: source.SourceId,
                ProviderId: source.ProviderId,
                SourceUrl: source.SourceUrl,
                Content: content,
                ContentSha256: currentHash,
                RetrievedAtUtc: DateTimeOffset.UtcNow,
                ETag: etag,
                LastModified: lastModified,
                DocumentTitle: source.SourceName
            );
        }
        catch
        {
            return null;
        }
    }
}

public class OfflineFixtureEvidenceFetcher : ISourceEvidenceFetcher
{
    private readonly Dictionary<string, string> _fixtures = new(StringComparer.OrdinalIgnoreCase);

    public void RegisterFixture(string sourceId, string content)
    {
        _fixtures[sourceId] = content;
    }

    public Task<RawSourceEvidence?> FetchEvidenceAsync(
        ProviderSourceDefinition source,
        string? previousHash = null,
        CancellationToken cancellationToken = default)
    {
        if (!_fixtures.TryGetValue(source.SourceId, out var content))
        {
            return Task.FromResult<RawSourceEvidence?>(null);
        }

        var hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(content));
        var currentHash = Convert.ToHexString(hashBytes).ToLowerInvariant();

        var evidence = new RawSourceEvidence(
            SourceId: source.SourceId,
            ProviderId: source.ProviderId,
            SourceUrl: source.SourceUrl,
            Content: content,
            ContentSha256: currentHash,
            RetrievedAtUtc: DateTimeOffset.UtcNow,
            DocumentTitle: source.SourceName
        );

        return Task.FromResult<RawSourceEvidence?>(evidence);
    }
}
