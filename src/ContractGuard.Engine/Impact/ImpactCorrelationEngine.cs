using ContractGuard.Core.Models;
using ContractGuard.Core.Versioning;

namespace ContractGuard.Engine.Impact;

public interface IImpactCorrelationEngine
{
    IReadOnlyList<ImpactFinding> CorrelateImpacts(
        IReadOnlyList<DependencyInfo> dependencies,
        IReadOnlyList<SdkUsageEvidence> usages,
        IReadOnlyList<UpstreamChange> changes);
}

public class ImpactCorrelationEngine : IImpactCorrelationEngine
{
    public IReadOnlyList<ImpactFinding> CorrelateImpacts(
        IReadOnlyList<DependencyInfo> dependencies,
        IReadOnlyList<SdkUsageEvidence> usages,
        IReadOnlyList<UpstreamChange> changes)
    {
        var findings = new List<ImpactFinding>();
        var seenFindings = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Group dependencies by provider
        var providerDeps = dependencies
            .Where(d => !string.IsNullOrEmpty(d.Provider))
            .GroupBy(d => d.Provider!, StringComparer.OrdinalIgnoreCase);

        foreach (var depGroup in providerDeps)
        {
            var provider = depGroup.Key;
            var providerChanges = changes
                .Where(c => c.Provider.Equals(provider, StringComparison.OrdinalIgnoreCase))
                .ToList();

            var providerUsages = usages
                .Where(u => u.Provider.Equals(provider, StringComparison.OrdinalIgnoreCase))
                .ToList();

            foreach (var dep in depGroup)
            {
                var effectiveVersion = dep.ResolvedVersion ?? dep.RequestedVersion;

                foreach (var change in providerChanges)
                {
                    // 1. Evaluate version applicability
                    bool isVersionApplicable = false;
                    bool isVersionCertain = dep.ResolvedVersion != null;

                    if (dep.ResolvedVersion != null)
                    {
                        isVersionApplicable = VersionRangeMatcher.IsVersionAffected(dep.ResolvedVersion, change.AffectedVersionRange);
                    }
                    else if (!string.IsNullOrEmpty(dep.RequestedVersion) && NuGet.Versioning.NuGetVersion.TryParse(dep.RequestedVersion, out _))
                    {
                        isVersionApplicable = VersionRangeMatcher.IsVersionAffected(dep.RequestedVersion, change.AffectedVersionRange);
                        isVersionCertain = false;
                    }
                    else
                    {
                        // Without concrete version info (unresolved / floating version), we cannot rule out impact
                        isVersionApplicable = true;
                        isVersionCertain = false;
                    }

                    if (!isVersionApplicable)
                    {
                        // Installed version is outside the affected range, no impact
                        continue;
                    }

                    // 2. Search for matching source usage evidence
                    var delegatedMatch = providerUsages.FirstOrDefault(u =>
                        u.EvidenceKind == EvidenceKind.DelegatedCall &&
                        IsSymbolMatch(u.MatchedSymbol, change.AffectedSymbol));

                    var directSymbolMatch = providerUsages.FirstOrDefault(u =>
                        IsSymbolMatch(u.MatchedSymbol, change.AffectedSymbol));

                    var fieldMatch = !string.IsNullOrEmpty(change.AffectedField)
                        ? providerUsages.FirstOrDefault(u =>
                            u.MatchedSymbol.Contains(change.AffectedField, StringComparison.OrdinalIgnoreCase) ||
                            u.Detail.Contains(change.AffectedField, StringComparison.OrdinalIgnoreCase))
                        : null;

                    var endpointMatch = !string.IsNullOrEmpty(change.AffectedEndpoint)
                        ? providerUsages.FirstOrDefault(u =>
                            u.EvidenceKind == EvidenceKind.HttpClientEndpoint &&
                            u.MatchedSymbol.Contains(change.AffectedEndpoint, StringComparison.OrdinalIgnoreCase))
                        : null;

                    var diMatch = providerUsages.FirstOrDefault(u =>
                        u.EvidenceKind == EvidenceKind.DependencyInjectionRegistration &&
                        (IsSymbolMatch(u.MatchedSymbol, change.AffectedSymbol) ||
                         (!string.IsNullOrEmpty(change.AffectedSymbol) && u.MatchedSymbol.Contains(change.AffectedSymbol.Split('.')[0], StringComparison.OrdinalIgnoreCase))));

                    var anyProviderTypeUsage = providerUsages.FirstOrDefault(u =>
                        u.EvidenceKind is EvidenceKind.ObjectCreation or EvidenceKind.MethodInvocation or EvidenceKind.DelegatedCall or EvidenceKind.DependencyInjectionRegistration);

                    // 3. Determine Confidence Level
                    ConfidenceLevel confidence;
                    SdkUsageEvidence? bestEvidence = null;
                    string evidenceExplanation;
                    string uncertainties;

                    if (delegatedMatch != null && isVersionCertain)
                    {
                        confidence = ConfidenceLevel.Level3StrongCompatibilityEvidence;
                        bestEvidence = delegatedMatch;
                        evidenceExplanation = $"Installed dependency version '{effectiveVersion}' falls within affected range '{change.AffectedVersionRange}', and invocation was traced via delegation call chain: '{delegatedMatch.CallChain}' located at {delegatedMatch.Location}.";
                        uncertainties = "Inter-procedural static call chain observed; runtime branching or dynamic overrides are not evaluated.";
                    }
                    else if ((directSymbolMatch != null || fieldMatch != null || endpointMatch != null) && isVersionCertain)
                    {
                        confidence = ConfidenceLevel.Level3StrongCompatibilityEvidence;
                        bestEvidence = fieldMatch ?? directSymbolMatch ?? endpointMatch;
                        evidenceExplanation = $"Installed dependency version '{effectiveVersion}' falls within affected range '{change.AffectedVersionRange}', and source code usage was directly located at {bestEvidence?.Location}.";
                        uncertainties = "Static analysis verifies syntax invocation; dynamic runtime guards or server-side overrides are not evaluated.";
                    }
                    else if (delegatedMatch != null || directSymbolMatch != null || fieldMatch != null || endpointMatch != null)
                    {
                        confidence = ConfidenceLevel.Level2PotentiallyAffectedUsage;
                        bestEvidence = delegatedMatch ?? fieldMatch ?? directSymbolMatch ?? endpointMatch;
                        var chainNote = bestEvidence?.CallChain != null ? $" via call chain '{bestEvidence.CallChain}'" : "";
                        evidenceExplanation = $"Source code at {bestEvidence?.Location} invokes affected symbol{chainNote}, but dependency version '{effectiveVersion ?? "unknown"}' could not be definitively resolved from lock/assets files.";
                        uncertainties = "Dependency resolved version is unverified. Run 'dotnet restore' to verify exact installed package version.";
                    }
                    else if (diMatch != null)
                    {
                        confidence = ConfidenceLevel.Level2PotentiallyAffectedUsage;
                        bestEvidence = diMatch;
                        evidenceExplanation = $"Service type '{diMatch.MatchedSymbol}' affected by change '{change.ChangeId}' is registered in Dependency Injection container at {diMatch.Location}.";
                        uncertainties = "Dependency Injection registration indicates active service lifetime, but downstream execution call sites were not directly observed.";
                    }
                    else if (anyProviderTypeUsage != null)
                    {
                        confidence = ConfidenceLevel.Level1ProviderUsageDetected;
                        bestEvidence = anyProviderTypeUsage;
                        evidenceExplanation = $"Project uses provider '{provider}' SDK types (detected at {bestEvidence.Location}), but the specific affected symbol '{change.AffectedSymbol}' was not directly observed in static call paths.";
                        uncertainties = "The affected method may be called indirectly, dynamically, via reflection, or behind an internal abstraction.";
                    }
                    else
                    {
                        confidence = ConfidenceLevel.Level0DependencyDetected;
                        evidenceExplanation = $"Package '{dep.PackageId}' version '{effectiveVersion}' is installed, but no source code usage was detected in this project.";
                        uncertainties = "Dependency may be unused dead code, invoked transitively by other packages, or called in another referenced project.";
                    }

                    // Deduplicate findings per change and location
                    var dedupKey = $"{change.ChangeId}::{dep.PackageId}::{bestEvidence?.Location?.ToString() ?? "none"}::{bestEvidence?.CallChain ?? ""}";
                    if (!seenFindings.Add(dedupKey))
                    {
                        continue;
                    }

                    var finding = new ImpactFinding(
                        FindingId: $"FIND-{Guid.NewGuid():N}"[..13].ToUpperInvariant(),
                        Change: change,
                        InvolvedDependency: dep,
                        UsageEvidence: bestEvidence,
                        Confidence: confidence,
                        Severity: change.Severity,
                        Title: $"{change.Provider.ToUpperInvariant()}: {change.Summary}",
                        WhyItMatters: $"{change.OldBehavior} -> {change.NewBehavior}",
                        Location: bestEvidence?.Location,
                        EvidenceExplanation: evidenceExplanation,
                        Uncertainties: uncertainties,
                        RecommendedAction: change.RecommendedAction,
                        OfficialSourceUrl: change.SourceUrl,
                        CallChain: bestEvidence?.CallChain
                    );

                    findings.Add(finding);
                }
            }
        }

        // Sort findings by Severity (Critical -> Low) and Confidence (Level 3 -> Level 0)
        return findings
            .OrderByDescending(f => f.Confidence)
            .ThenByDescending(f => f.Severity)
            .ToList();
    }

    private static bool IsSymbolMatch(string usageSymbol, string changeSymbol)
    {
        if (string.IsNullOrEmpty(usageSymbol) || string.IsNullOrEmpty(changeSymbol))
        {
            return false;
        }

        if (usageSymbol.Equals(changeSymbol, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // Prevent bare type instantiation (e.g. "PaymentIntentService") from matching
        // a specific member change (e.g. "PaymentIntentService.CreateAsync") as Level 3 evidence.
        if (changeSymbol.Contains('.') && !usageSymbol.Contains('.'))
        {
            return false;
        }

        // Member prefix matching e.g. "ChargeService.CreateAsync" matches "ChargeService.Create"
        if (usageSymbol.StartsWith(changeSymbol, StringComparison.OrdinalIgnoreCase) ||
            (usageSymbol.Contains('.') && changeSymbol.StartsWith(usageSymbol, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        return false;
    }
}
