using System.Text.RegularExpressions;
using ContractGuard.Core.Models;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ContractGuard.RoslynAnalyzer;

public interface ISourceAnalyzer
{
    Task<IReadOnlyList<SdkUsageEvidence>> AnalyzeProjectSourcesAsync(
        DiscoveredProject project,
        IReadOnlyList<DependencyInfo> dependencies,
        CancellationToken cancellationToken = default);
}

public class RoslynSourceAnalyzer : ISourceAnalyzer
{
    // Well-known provider type names and namespaces for symbol correlation
    private static readonly Dictionary<string, (string Provider, string PackageId)> KnownTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        // Stripe
        ["PaymentIntentService"] = ("stripe", "Stripe.net"),
        ["PaymentIntentCreateOptions"] = ("stripe", "Stripe.net"),
        ["PaymentIntentUpdateOptions"] = ("stripe", "Stripe.net"),
        ["ChargeService"] = ("stripe", "Stripe.net"),
        ["CustomerService"] = ("stripe", "Stripe.net"),
        ["SubscriptionService"] = ("stripe", "Stripe.net"),
        ["StripeClient"] = ("stripe", "Stripe.net"),
        ["StripeConfiguration"] = ("stripe", "Stripe.net"),
        ["TokenService"] = ("stripe", "Stripe.net"),

        // OpenAI
        ["ChatClient"] = ("openai", "OpenAI"),
        ["OpenAIClient"] = ("openai", "OpenAI"),
        ["EmbeddingClient"] = ("openai", "OpenAI"),
        ["AudioClient"] = ("openai", "OpenAI"),
        ["AssistantClient"] = ("openai", "OpenAI"),

        // Twilio
        ["MessageResource"] = ("twilio", "Twilio"),
        ["CallResource"] = ("twilio", "Twilio"),
        ["TwilioClient"] = ("twilio", "Twilio")
    };

    private static readonly Dictionary<string, (string Provider, string PackageId)> KnownNamespaces = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Stripe"] = ("stripe", "Stripe.net"),
        ["Stripe.Checkout"] = ("stripe", "Stripe.net"),
        ["Stripe.BillingPortal"] = ("stripe", "Stripe.net"),
        ["OpenAI"] = ("openai", "OpenAI"),
        ["OpenAI.Chat"] = ("openai", "OpenAI"),
        ["OpenAI.Embeddings"] = ("openai", "OpenAI"),
        ["Azure.AI.OpenAI"] = ("openai", "Azure.AI.OpenAI"),
        ["Twilio"] = ("twilio", "Twilio"),
        ["Twilio.Rest.Api.V2010.Account"] = ("twilio", "Twilio")
    };

    public Task<IReadOnlyList<SdkUsageEvidence>> AnalyzeProjectSourcesAsync(
        DiscoveredProject project,
        IReadOnlyList<DependencyInfo> dependencies,
        CancellationToken cancellationToken = default)
    {
        var evidenceList = new List<SdkUsageEvidence>();
        var sourceFiles = FindSourceFiles(project.ProjectDirectory);

        foreach (var file in sourceFiles)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                var sourceText = File.ReadAllText(file);
                var syntaxTree = CSharpSyntaxTree.ParseText(sourceText, path: file, cancellationToken: cancellationToken);
                var root = syntaxTree.GetRoot(cancellationToken);

                var relativeFilePath = Path.GetRelativePath(project.ProjectDirectory, file)
                    .Replace('\\', '/');

                AnalyzeSyntaxRoot(root, relativeFilePath, evidenceList);
            }
            catch
            {
                // Unparseable source files are skipped gracefully without crashing scan
            }
        }

        return Task.FromResult<IReadOnlyList<SdkUsageEvidence>>(evidenceList);
    }

    private static List<string> FindSourceFiles(string projectDir)
    {
        var files = new List<string>();
        var queue = new Queue<DirectoryInfo>();
        queue.Enqueue(new DirectoryInfo(projectDir));

        var excludedDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "bin", "obj", ".git", ".vs", "Generated"
        };

        while (queue.Count > 0)
        {
            var dir = queue.Dequeue();
            if (excludedDirs.Contains(dir.Name) || dir.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                continue;
            }

            try
            {
                foreach (var file in dir.GetFiles("*.cs"))
                {
                    // Exclude auto-generated files
                    if (file.Name.EndsWith(".g.cs", StringComparison.OrdinalIgnoreCase) ||
                        file.Name.EndsWith(".Designer.cs", StringComparison.OrdinalIgnoreCase) ||
                        file.Name.Equals("AssemblyInfo.cs", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    files.Add(file.FullName);
                }

                foreach (var sub in dir.GetDirectories())
                {
                    if (!excludedDirs.Contains(sub.Name))
                    {
                        queue.Enqueue(sub);
                    }
                }
            }
            catch
            {
                // Inaccessible subfolder
            }
        }

        return files;
    }

    private static void AnalyzeSyntaxRoot(SyntaxNode root, string relativeFilePath, List<SdkUsageEvidence> evidenceList)
    {
        // 1. Check using directives
        var activeNamespaces = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var usingDirective in root.DescendantNodes().OfType<UsingDirectiveSyntax>())
        {
            var ns = usingDirective.Name?.ToString();
            if (!string.IsNullOrEmpty(ns))
            {
                activeNamespaces.Add(ns);
                if (KnownNamespaces.TryGetValue(ns, out var provMapping))
                {
                    var span = usingDirective.GetLocation().GetLineSpan();
                    evidenceList.Add(new SdkUsageEvidence(
                        Provider: provMapping.Provider,
                        PackageId: provMapping.PackageId,
                        MatchedSymbol: ns,
                        Namespace: ns,
                        TypeName: null,
                        MemberName: null,
                        EvidenceKind: EvidenceKind.UsingDirective,
                        Location: new SourceLocation(relativeFilePath, span.StartLinePosition.Line + 1, span.StartLinePosition.Character + 1, span.EndLinePosition.Line + 1, span.EndLinePosition.Character + 1),
                        CodeSnippet: usingDirective.ToString().Trim(),
                        Detail: $"Imported provider namespace '{ns}'"
                    ));
                }
            }
        }

        // Variable and field type tracking for accurate receiver resolution
        var variableTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var variable in root.DescendantNodes().OfType<VariableDeclaratorSyntax>())
        {
            if (variable.Parent is VariableDeclarationSyntax varDecl)
            {
                var typeName = varDecl.Type.ToString();
                if (KnownTypes.ContainsKey(typeName))
                {
                    variableTypes[variable.Identifier.Text] = typeName;
                }
            }
        }

        foreach (var field in root.DescendantNodes().OfType<FieldDeclarationSyntax>())
        {
            var typeName = field.Declaration.Type.ToString();
            if (KnownTypes.ContainsKey(typeName))
            {
                foreach (var v in field.Declaration.Variables)
                {
                    variableTypes[v.Identifier.Text] = typeName;
                }
            }
        }

        // 2. Object creation expressions (e.g. new PaymentIntentService(), new PaymentIntentCreateOptions { ... })
        foreach (var objCreation in root.DescendantNodes().OfType<ObjectCreationExpressionSyntax>())
        {
            var typeName = objCreation.Type.ToString();
            if (KnownTypes.TryGetValue(typeName, out var provMapping))
            {
                var span = objCreation.GetLocation().GetLineSpan();
                evidenceList.Add(new SdkUsageEvidence(
                    Provider: provMapping.Provider,
                    PackageId: provMapping.PackageId,
                    MatchedSymbol: typeName,
                    Namespace: null,
                    TypeName: typeName,
                    MemberName: ".ctor",
                    EvidenceKind: EvidenceKind.ObjectCreation,
                    Location: new SourceLocation(relativeFilePath, span.StartLinePosition.Line + 1, span.StartLinePosition.Character + 1, span.EndLinePosition.Line + 1, span.EndLinePosition.Character + 1),
                    CodeSnippet: TruncateSnippet(objCreation.ToString()),
                    Detail: $"Instantiated SDK type '{typeName}'"
                ));

                // Check object initializers for parameter/field usage (e.g. PaymentMethodTypes = ...)
                if (objCreation.Initializer != null)
                {
                    foreach (var expr in objCreation.Initializer.Expressions)
                    {
                        if (expr is AssignmentExpressionSyntax assign)
                        {
                            var memberName = assign.Left.ToString();
                            var assignSpan = assign.GetLocation().GetLineSpan();
                            evidenceList.Add(new SdkUsageEvidence(
                                Provider: provMapping.Provider,
                                PackageId: provMapping.PackageId,
                                MatchedSymbol: $"{typeName}.{memberName}",
                                Namespace: null,
                                TypeName: typeName,
                                MemberName: memberName,
                                EvidenceKind: EvidenceKind.MemberAccess,
                                Location: new SourceLocation(relativeFilePath, assignSpan.StartLinePosition.Line + 1, assignSpan.StartLinePosition.Character + 1, assignSpan.EndLinePosition.Line + 1, assignSpan.EndLinePosition.Character + 1),
                                CodeSnippet: TruncateSnippet(assign.ToString()),
                                Detail: $"Configured SDK property '{typeName}.{memberName}'"
                            ));
                        }
                    }
                }
            }
        }

        // 3. Invocation expressions (e.g. _intentService.CreateAsync(options))
        foreach (var invocation in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (invocation.Expression is MemberAccessExpressionSyntax memberAccess)
            {
                var receiver = memberAccess.Expression.ToString();
                var methodName = memberAccess.Name.Identifier.Text;

                string? resolvedType = null;
                if (KnownTypes.ContainsKey(receiver))
                {
                    resolvedType = receiver;
                }
                else if (variableTypes.TryGetValue(receiver, out var varType))
                {
                    resolvedType = varType;
                }

                if (resolvedType != null && KnownTypes.TryGetValue(resolvedType, out var provMapping))
                {
                    var span = invocation.GetLocation().GetLineSpan();
                    evidenceList.Add(new SdkUsageEvidence(
                        Provider: provMapping.Provider,
                        PackageId: provMapping.PackageId,
                        MatchedSymbol: $"{resolvedType}.{methodName}",
                        Namespace: null,
                        TypeName: resolvedType,
                        MemberName: methodName,
                        EvidenceKind: EvidenceKind.MethodInvocation,
                        Location: new SourceLocation(relativeFilePath, span.StartLinePosition.Line + 1, span.StartLinePosition.Character + 1, span.EndLinePosition.Line + 1, span.EndLinePosition.Character + 1),
                        CodeSnippet: TruncateSnippet(invocation.ToString()),
                        Detail: $"Invoked SDK method '{resolvedType}.{methodName}'"
                    ));
                }
            }
        }

        // 4. HTTP client endpoint calls and BaseAddress inspection
        foreach (var literal in root.DescendantNodes().OfType<LiteralExpressionSyntax>())
        {
            var text = literal.Token.ValueText;
            if (string.IsNullOrWhiteSpace(text)) continue;

            if (text.Contains("api.stripe.com", StringComparison.OrdinalIgnoreCase))
            {
                var span = literal.GetLocation().GetLineSpan();
                evidenceList.Add(new SdkUsageEvidence(
                    Provider: "stripe",
                    PackageId: "Stripe.net",
                    MatchedSymbol: text,
                    Namespace: null,
                    TypeName: "HttpClient",
                    MemberName: null,
                    EvidenceKind: EvidenceKind.HttpClientEndpoint,
                    Location: new SourceLocation(relativeFilePath, span.StartLinePosition.Line + 1, span.StartLinePosition.Character + 1, span.EndLinePosition.Line + 1, span.EndLinePosition.Character + 1),
                    CodeSnippet: TruncateSnippet(literal.ToString()),
                    Detail: $"Direct HTTP endpoint reference to Stripe API: '{text}'"
                ));
            }
            else if (text.Contains("api.openai.com", StringComparison.OrdinalIgnoreCase))
            {
                var span = literal.GetLocation().GetLineSpan();
                evidenceList.Add(new SdkUsageEvidence(
                    Provider: "openai",
                    PackageId: "OpenAI",
                    MatchedSymbol: text,
                    Namespace: null,
                    TypeName: "HttpClient",
                    MemberName: null,
                    EvidenceKind: EvidenceKind.HttpClientEndpoint,
                    Location: new SourceLocation(relativeFilePath, span.StartLinePosition.Line + 1, span.StartLinePosition.Character + 1, span.EndLinePosition.Line + 1, span.EndLinePosition.Character + 1),
                    CodeSnippet: TruncateSnippet(literal.ToString()),
                    Detail: $"Direct HTTP endpoint reference to OpenAI API: '{text}'"
                ));
            }
            else if (text.Contains("api.twilio.com", StringComparison.OrdinalIgnoreCase))
            {
                var span = literal.GetLocation().GetLineSpan();
                evidenceList.Add(new SdkUsageEvidence(
                    Provider: "twilio",
                    PackageId: "Twilio",
                    MatchedSymbol: text,
                    Namespace: null,
                    TypeName: "HttpClient",
                    MemberName: null,
                    EvidenceKind: EvidenceKind.HttpClientEndpoint,
                    Location: new SourceLocation(relativeFilePath, span.StartLinePosition.Line + 1, span.StartLinePosition.Character + 1, span.EndLinePosition.Line + 1, span.EndLinePosition.Character + 1),
                    CodeSnippet: TruncateSnippet(literal.ToString()),
                    Detail: $"Direct HTTP endpoint reference to Twilio API: '{text}'"
                ));
            }
        }
    }

    private static string TruncateSnippet(string snippet)
    {
        var singleLine = Regex.Replace(snippet.Trim(), @"\s+", " ");
        return singleLine.Length > 80 ? singleLine[..77] + "..." : singleLine;
    }
}
