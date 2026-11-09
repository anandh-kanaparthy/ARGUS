using ContractGuard.Core.Models;

namespace ContractGuard.Engine.Intelligence;

public interface IProviderSourceAdapter
{
    string ProviderId { get; }
    IReadOnlyList<ProviderSourceDefinition> GetSources();
    Task<IReadOnlyList<UpstreamChange>> ParseEvidenceAsync(
        RawSourceEvidence evidence,
        IChangeClassifier classifier,
        CancellationToken cancellationToken = default);
}
