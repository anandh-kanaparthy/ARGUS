using System.Text.Json.Serialization;

namespace ContractGuard.Core.Models;

public record SourceLocation(
    string FilePath,
    int StartLine,
    int StartColumn,
    int EndLine,
    int EndColumn
)
{
    public override string ToString() => $"{FilePath}:{StartLine}";
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum EvidenceKind
{
    MethodInvocation,
    ObjectCreation,
    MemberAccess,
    UsingDirective,
    HttpClientEndpoint,
    ConfigurationKey,
    DependencyInjectionRegistration,
    DelegatedCall
}

public record SdkUsageEvidence(
    string Provider,
    string? PackageId,
    string MatchedSymbol,
    string? Namespace,
    string? TypeName,
    string? MemberName,
    EvidenceKind EvidenceKind,
    SourceLocation Location,
    string CodeSnippet,
    string Detail,
    string? CallChain = null
);
