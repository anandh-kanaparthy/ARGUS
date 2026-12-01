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
        ["ChargeCreateOptions"] = ("stripe", "Stripe.net"),
        ["CustomerService"] = ("stripe", "Stripe.net"),
        ["SubscriptionService"] = ("stripe", "Stripe.net"),
        ["StripeClient"] = ("stripe", "Stripe.net"),
        ["StripeConfiguration"] = ("stripe", "Stripe.net"),
        ["TokenService"] = ("stripe", "Stripe.net"),
        ["RefundService"] = ("stripe", "Stripe.net"),
        ["InvoiceService"] = ("stripe", "Stripe.net"),

        // OpenAI
        ["ChatClient"] = ("openai", "OpenAI"),
        ["OpenAIClient"] = ("openai", "OpenAI"),
        ["EmbeddingClient"] = ("openai", "OpenAI"),
        ["AudioClient"] = ("openai", "OpenAI"),
        ["AssistantClient"] = ("openai", "OpenAI"),
        ["AzureOpenAIClient"] = ("openai", "Azure.AI.OpenAI"),

        // Twilio
        ["MessageResource"] = ("twilio", "Twilio"),
        ["CallResource"] = ("twilio", "Twilio"),
        ["TwilioClient"] = ("twilio", "Twilio"),

        // AWS SDK (S3 & Core)
        ["AmazonS3Client"] = ("aws", "AWSSDK.S3"),
        ["IAmazonS3"] = ("aws", "AWSSDK.S3"),
        ["AmazonS3Config"] = ("aws", "AWSSDK.S3"),
        ["PutObjectRequest"] = ("aws", "AWSSDK.S3"),
        ["GetObjectRequest"] = ("aws", "AWSSDK.S3"),
        ["DeleteObjectRequest"] = ("aws", "AWSSDK.S3"),
        ["AmazonServiceClient"] = ("aws", "AWSSDK.Core"),
        ["AWSCredentials"] = ("aws", "AWSSDK.Core"),

        // Azure Storage SDK (Modern v12 & Legacy v11)
        ["BlobServiceClient"] = ("azure", "Azure.Storage.Blobs"),
        ["BlobContainerClient"] = ("azure", "Azure.Storage.Blobs"),
        ["BlobClient"] = ("azure", "Azure.Storage.Blobs"),
        ["CloudBlobClient"] = ("azure", "Microsoft.Azure.Storage.Blob"),
        ["CloudBlobContainer"] = ("azure", "Microsoft.Azure.Storage.Blob"),
        ["CloudBlockBlob"] = ("azure", "Microsoft.Azure.Storage.Blob"),
        ["CloudStorageAccount"] = ("azure", "Microsoft.Azure.Storage.Common")
    };

    private static readonly Dictionary<string, (string Provider, string PackageId)> KnownNamespaces = new(StringComparer.OrdinalIgnoreCase)
    {
        // Stripe
        ["Stripe"] = ("stripe", "Stripe.net"),
        ["Stripe.Checkout"] = ("stripe", "Stripe.net"),
        ["Stripe.BillingPortal"] = ("stripe", "Stripe.net"),

        // OpenAI
        ["OpenAI"] = ("openai", "OpenAI"),
        ["OpenAI.Chat"] = ("openai", "OpenAI"),
        ["OpenAI.Embeddings"] = ("openai", "OpenAI"),
        ["Azure.AI.OpenAI"] = ("openai", "Azure.AI.OpenAI"),

        // Twilio
        ["Twilio"] = ("twilio", "Twilio"),
        ["Twilio.Rest.Api.V2010.Account"] = ("twilio", "Twilio"),

        // AWS
        ["Amazon"] = ("aws", "AWSSDK.Core"),
        ["Amazon.S3"] = ("aws", "AWSSDK.S3"),
        ["Amazon.S3.Model"] = ("aws", "AWSSDK.S3"),

        // Azure
        ["Azure.Storage.Blobs"] = ("azure", "Azure.Storage.Blobs"),
        ["Azure.Storage.Blobs.Models"] = ("azure", "Azure.Storage.Blobs"),
        ["Microsoft.Azure.Storage.Blob"] = ("azure", "Microsoft.Azure.Storage.Blob"),
        ["Microsoft.WindowsAzure.Storage.Blob"] = ("azure", "WindowsAzure.Storage")
    };

    private static readonly HashSet<string> DiRegistrationMethods = new(StringComparer.OrdinalIgnoreCase)
    {
        "AddScoped",
        "AddSingleton",
        "AddTransient",
        "AddHttpClient",
        "AddAWSService",
        "AddAzureClients",
        "AddBlobServiceClient"
    };

    private sealed record ParsedFile(string RelativePath, SyntaxTree Tree, SyntaxNode Root);

    private sealed record DelegatingMethod(
        string ClassName,
        string MethodName,
        string SdkTargetSymbol,
        string Provider,
        string PackageId,
        SourceLocation Location,
        string? SubChain = null
    );

    public Task<IReadOnlyList<SdkUsageEvidence>> AnalyzeProjectSourcesAsync(
        DiscoveredProject project,
        IReadOnlyList<DependencyInfo> dependencies,
        CancellationToken cancellationToken = default)
    {
        var evidenceList = new List<SdkUsageEvidence>();
        var sourceFiles = FindSourceFiles(project.ProjectDirectory);
        var parsedFiles = new List<ParsedFile>();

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

                parsedFiles.Add(new ParsedFile(relativeFilePath, syntaxTree, root));
            }
            catch
            {
                // Unparseable source files are skipped gracefully without crashing scan
            }
        }

        // Pass 1: File & Class-level analysis (Imports, Direct Calls, DI, and Delegator indexing)
        var delegatingMethods = new List<DelegatingMethod>();
        foreach (var parsed in parsedFiles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            AnalyzeDirectSymbols(parsed.Root, parsed.RelativePath, evidenceList, delegatingMethods);
        }

        // Pass 2: Multi-Hop Inter-Procedural Call Chaining across classes/files (up to 4 hops)
        if (delegatingMethods.Count > 0)
        {
            var activeDelegators = new List<DelegatingMethod>(delegatingMethods);
            for (int hop = 0; hop < 4; hop++)
            {
                var newDelegators = new List<DelegatingMethod>();
                foreach (var parsed in parsedFiles)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    AnalyzeCallChains(parsed.Root, parsed.RelativePath, activeDelegators, evidenceList, newDelegators);
                }

                if (newDelegators.Count == 0)
                {
                    break;
                }
                activeDelegators = newDelegators;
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

    private static void AnalyzeDirectSymbols(
        SyntaxNode root,
        string relativeFilePath,
        List<SdkUsageEvidence> evidenceList,
        List<DelegatingMethod> delegatingMethods)
    {
        // 1. Using directives
        foreach (var usingDirective in root.DescendantNodes().OfType<UsingDirectiveSyntax>())
        {
            var ns = usingDirective.Name?.ToString();
            if (!string.IsNullOrEmpty(ns) && KnownNamespaces.TryGetValue(ns, out var provMapping))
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

        // 2. Dependency Injection (DI) Registrations (e.g. services.AddScoped<PaymentIntentService>())
        foreach (var invocation in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (invocation.Expression is MemberAccessExpressionSyntax memberAccess)
            {
                var methodName = memberAccess.Name.Identifier.Text;
                if (DiRegistrationMethods.Contains(methodName))
                {
                    if (memberAccess.Name is GenericNameSyntax genericName)
                    {
                        foreach (var typeArg in genericName.TypeArgumentList.Arguments)
                        {
                            var typeArgName = typeArg.ToString();
                            if (KnownTypes.TryGetValue(typeArgName, out var provMapping))
                            {
                                var span = invocation.GetLocation().GetLineSpan();
                                evidenceList.Add(new SdkUsageEvidence(
                                    Provider: provMapping.Provider,
                                    PackageId: provMapping.PackageId,
                                    MatchedSymbol: typeArgName,
                                    Namespace: null,
                                    TypeName: typeArgName,
                                    MemberName: null,
                                    EvidenceKind: EvidenceKind.DependencyInjectionRegistration,
                                    Location: new SourceLocation(relativeFilePath, span.StartLinePosition.Line + 1, span.StartLinePosition.Character + 1, span.EndLinePosition.Line + 1, span.EndLinePosition.Character + 1),
                                    CodeSnippet: TruncateSnippet(invocation.ToString()),
                                    Detail: $"Registered SDK type '{typeArgName}' via '{methodName}' in Dependency Injection container"
                                ));
                            }
                        }
                    }
                }
            }
        }

        // 3. Class-level tracking (Constructors, Fields, Properties, and Methods)
        var variableTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        // Track local variable declarations
        foreach (var variable in root.DescendantNodes().OfType<VariableDeclaratorSyntax>())
        {
            if (variable.Parent is VariableDeclarationSyntax varDecl)
            {
                var typeName = varDecl.Type.ToString();
                if (KnownTypes.ContainsKey(typeName))
                {
                    variableTypes[variable.Identifier.Text] = typeName;
                }
                else if (variable.Initializer?.Value is ObjectCreationExpressionSyntax objCreation)
                {
                    var initType = objCreation.Type.ToString();
                    if (KnownTypes.ContainsKey(initType))
                    {
                        variableTypes[variable.Identifier.Text] = initType;
                    }
                }
            }
        }

        // Track method parameters
        foreach (var method in root.DescendantNodes().OfType<MethodDeclarationSyntax>())
        {
            foreach (var param in method.ParameterList.Parameters)
            {
                var paramTypeName = param.Type?.ToString();
                if (paramTypeName != null && KnownTypes.ContainsKey(paramTypeName))
                {
                    variableTypes[param.Identifier.Text] = paramTypeName;
                }
            }
        }

        // Track local function parameters
        foreach (var localFunc in root.DescendantNodes().OfType<LocalFunctionStatementSyntax>())
        {
            foreach (var param in localFunc.ParameterList.Parameters)
            {
                var paramTypeName = param.Type?.ToString();
                if (paramTypeName != null && KnownTypes.ContainsKey(paramTypeName))
                {
                    variableTypes[param.Identifier.Text] = paramTypeName;
                }
            }
        }

        // Track field declarations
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

        // Track property declarations
        foreach (var prop in root.DescendantNodes().OfType<PropertyDeclarationSyntax>())
        {
            var typeName = prop.Type.ToString();
            if (KnownTypes.ContainsKey(typeName))
            {
                variableTypes[prop.Identifier.Text] = typeName;
            }
        }

        // Track constructor parameters and primary constructors
        foreach (var typeDecl in root.DescendantNodes().OfType<TypeDeclarationSyntax>())
        {
            // Primary constructor parameters (C# 12)
            if (typeDecl.ParameterList != null)
            {
                foreach (var param in typeDecl.ParameterList.Parameters)
                {
                    var paramTypeName = param.Type?.ToString();
                    if (paramTypeName != null && KnownTypes.ContainsKey(paramTypeName))
                    {
                        variableTypes[param.Identifier.Text] = paramTypeName;
                    }
                }
            }

            // Standard constructors
            foreach (var ctor in typeDecl.Members.OfType<ConstructorDeclarationSyntax>())
            {
                foreach (var param in ctor.ParameterList.Parameters)
                {
                    var paramTypeName = param.Type?.ToString();
                    if (paramTypeName != null && KnownTypes.ContainsKey(paramTypeName))
                    {
                        variableTypes[param.Identifier.Text] = paramTypeName;
                    }
                }

                // Constructor body assignments: _field = param;
                if (ctor.Body != null)
                {
                    foreach (var assign in ctor.Body.DescendantNodes().OfType<AssignmentExpressionSyntax>())
                    {
                        var left = ExtractReceiverName(assign.Left);
                        var right = assign.Right.ToString();
                        if (variableTypes.TryGetValue(right, out var rightType))
                        {
                            variableTypes[left] = rightType;
                        }
                    }
                }
            }
        }

        // 4. Object creation expressions (e.g. new PaymentIntentService(), new AmazonS3Config { ForcePathStyle = true })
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

                // Check object initializers for parameter/field usage (e.g. PaymentMethodTypes = ..., ForcePathStyle = ...)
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

        // 4b. Implicit object creation expressions (e.g. PaymentIntentService s = new(), options = new() { ... })
        foreach (var implicitCreation in root.DescendantNodes().OfType<ImplicitObjectCreationExpressionSyntax>())
        {
            string? typeName = null;
            if (implicitCreation.Parent is VariableDeclaratorSyntax varDecl && varDecl.Parent is VariableDeclarationSyntax vds)
            {
                typeName = vds.Type.ToString();
            }
            else if (implicitCreation.Parent is AssignmentExpressionSyntax assignExpr)
            {
                var receiver = ExtractReceiverName(assignExpr.Left);
                variableTypes.TryGetValue(receiver, out typeName);
            }
            else if (implicitCreation.Parent is EqualsValueClauseSyntax eq && eq.Parent is PropertyDeclarationSyntax pds)
            {
                typeName = pds.Type.ToString();
            }

            if (typeName != null && KnownTypes.TryGetValue(typeName, out var provMapping))
            {
                var span = implicitCreation.GetLocation().GetLineSpan();
                evidenceList.Add(new SdkUsageEvidence(
                    Provider: provMapping.Provider,
                    PackageId: provMapping.PackageId,
                    MatchedSymbol: typeName,
                    Namespace: null,
                    TypeName: typeName,
                    MemberName: ".ctor",
                    EvidenceKind: EvidenceKind.ObjectCreation,
                    Location: new SourceLocation(relativeFilePath, span.StartLinePosition.Line + 1, span.StartLinePosition.Character + 1, span.EndLinePosition.Line + 1, span.EndLinePosition.Character + 1),
                    CodeSnippet: TruncateSnippet(implicitCreation.ToString()),
                    Detail: $"Instantiated SDK type '{typeName}' via target-typed new"
                ));

                if (implicitCreation.Initializer != null)
                {
                    foreach (var expr in implicitCreation.Initializer.Expressions)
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

        // 4c. Standalone property assignments (e.g. config.ForcePathStyle = true, options.PaymentMethodTypes = list)
        foreach (var assign in root.DescendantNodes().OfType<AssignmentExpressionSyntax>())
        {
            if (assign.Parent is InitializerExpressionSyntax)
            {
                // Already captured in object creation initializer
                continue;
            }

            if (assign.Left is MemberAccessExpressionSyntax memberAccess)
            {
                var receiver = ExtractReceiverName(memberAccess.Expression);
                var memberName = memberAccess.Name.Identifier.Text;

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
                    var assignSpan = assign.GetLocation().GetLineSpan();
                    evidenceList.Add(new SdkUsageEvidence(
                        Provider: provMapping.Provider,
                        PackageId: provMapping.PackageId,
                        MatchedSymbol: $"{resolvedType}.{memberName}",
                        Namespace: null,
                        TypeName: resolvedType,
                        MemberName: memberName,
                        EvidenceKind: EvidenceKind.MemberAccess,
                        Location: new SourceLocation(relativeFilePath, assignSpan.StartLinePosition.Line + 1, assignSpan.StartLinePosition.Character + 1, assignSpan.EndLinePosition.Line + 1, assignSpan.EndLinePosition.Character + 1),
                        CodeSnippet: TruncateSnippet(assign.ToString()),
                        Detail: $"Assigned SDK property '{resolvedType}.{memberName}'"
                    ));
                }
            }
        }

        // 5. Invocation expressions (e.g. _intentService.CreateAsync(options), _s3Client.PutObjectAsync(req))
        foreach (var invocation in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (invocation.Expression is MemberAccessExpressionSyntax memberAccess)
            {
                var receiver = ExtractReceiverName(memberAccess.Expression);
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
                    var matchedSymbol = $"{resolvedType}.{methodName}";
                    var loc = new SourceLocation(relativeFilePath, span.StartLinePosition.Line + 1, span.StartLinePosition.Character + 1, span.EndLinePosition.Line + 1, span.EndLinePosition.Character + 1);

                    evidenceList.Add(new SdkUsageEvidence(
                        Provider: provMapping.Provider,
                        PackageId: provMapping.PackageId,
                        MatchedSymbol: matchedSymbol,
                        Namespace: null,
                        TypeName: resolvedType,
                        MemberName: methodName,
                        EvidenceKind: EvidenceKind.MethodInvocation,
                        Location: loc,
                        CodeSnippet: TruncateSnippet(invocation.ToString()),
                        Detail: $"Invoked SDK method '{resolvedType}.{methodName}'"
                    ));

                    // Register enclosing member as a delegating method for inter-procedural chaining
                    var (enclosingClass, enclosingMethod) = GetEnclosingMember(invocation);
                    if (enclosingClass != "Global" && enclosingMethod != "Anonymous")
                    {
                        delegatingMethods.Add(new DelegatingMethod(
                            ClassName: enclosingClass,
                            MethodName: enclosingMethod,
                            SdkTargetSymbol: matchedSymbol,
                            Provider: provMapping.Provider,
                            PackageId: provMapping.PackageId,
                            Location: loc
                        ));
                    }
                }
            }
        }

        // 6. Direct HTTP client endpoints
        foreach (var literal in root.DescendantNodes().OfType<LiteralExpressionSyntax>())
        {
            var text = literal.Token.ValueText;
            if (string.IsNullOrWhiteSpace(text)) continue;

            if (text.Contains("api.stripe.com", StringComparison.OrdinalIgnoreCase))
            {
                AddHttpEvidence("stripe", "Stripe.net", text, literal, relativeFilePath, evidenceList);
            }
            else if (text.Contains("api.openai.com", StringComparison.OrdinalIgnoreCase))
            {
                AddHttpEvidence("openai", "OpenAI", text, literal, relativeFilePath, evidenceList);
            }
            else if (text.Contains("api.twilio.com", StringComparison.OrdinalIgnoreCase))
            {
                AddHttpEvidence("twilio", "Twilio", text, literal, relativeFilePath, evidenceList);
            }
            else if (text.Contains("s3.amazonaws.com", StringComparison.OrdinalIgnoreCase))
            {
                AddHttpEvidence("aws", "AWSSDK.S3", text, literal, relativeFilePath, evidenceList);
            }
            else if (text.Contains("blob.core.windows.net", StringComparison.OrdinalIgnoreCase))
            {
                AddHttpEvidence("azure", "Azure.Storage.Blobs", text, literal, relativeFilePath, evidenceList);
            }
        }
    }

    private static void AnalyzeCallChains(
        SyntaxNode root,
        string relativeFilePath,
        IReadOnlyList<DelegatingMethod> delegatingMethods,
        List<SdkUsageEvidence> evidenceList,
        List<DelegatingMethod> newDelegators)
    {
        // Map delegator method names for quick lookup
        var delegatorMap = delegatingMethods
            .GroupBy(d => d.MethodName, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

        foreach (var invocation in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            string? invokedMethodName = null;
            string? receiver = null;

            if (invocation.Expression is MemberAccessExpressionSyntax memberAccess)
            {
                invokedMethodName = memberAccess.Name.Identifier.Text;
                receiver = ExtractReceiverName(memberAccess.Expression);
            }
            else if (invocation.Expression is IdentifierNameSyntax identifier)
            {
                invokedMethodName = identifier.Identifier.Text;
            }

            if (string.IsNullOrEmpty(invokedMethodName) || !delegatorMap.TryGetValue(invokedMethodName, out var matches))
            {
                continue;
            }

            var (callerClass, callerMethod) = GetEnclosingMember(invocation);

            foreach (var match in matches)
            {
                // Prevent self-recursion cycles
                if (callerClass.Equals(match.ClassName, StringComparison.OrdinalIgnoreCase) &&
                    callerMethod.Equals(match.MethodName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var span = invocation.GetLocation().GetLineSpan();
                var loc = new SourceLocation(relativeFilePath, span.StartLinePosition.Line + 1, span.StartLinePosition.Character + 1, span.EndLinePosition.Line + 1, span.EndLinePosition.Character + 1);

                var callChain = !string.IsNullOrEmpty(match.SubChain)
                    ? $"{callerClass}.{callerMethod} -> {match.SubChain}"
                    : $"{callerClass}.{callerMethod} -> {match.ClassName}.{match.MethodName} -> {match.SdkTargetSymbol}";

                evidenceList.Add(new SdkUsageEvidence(
                    Provider: match.Provider,
                    PackageId: match.PackageId,
                    MatchedSymbol: match.SdkTargetSymbol,
                    Namespace: null,
                    TypeName: match.ClassName,
                    MemberName: match.MethodName,
                    EvidenceKind: EvidenceKind.DelegatedCall,
                    Location: loc,
                    CodeSnippet: TruncateSnippet(invocation.ToString()),
                    Detail: $"Delegated call to SDK symbol '{match.SdkTargetSymbol}' via call chain: '{callChain}'",
                    CallChain: callChain
                ));

                if (callerClass != "Global" && callerMethod != "Anonymous")
                {
                    newDelegators.Add(new DelegatingMethod(
                        ClassName: callerClass,
                        MethodName: callerMethod,
                        SdkTargetSymbol: match.SdkTargetSymbol,
                        Provider: match.Provider,
                        PackageId: match.PackageId,
                        Location: loc,
                        SubChain: callChain
                    ));
                }
            }
        }
    }

    private static (string ClassName, string MethodName) GetEnclosingMember(SyntaxNode node)
    {
        var method = node.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
        var localFunc = node.Ancestors().OfType<LocalFunctionStatementSyntax>().FirstOrDefault();
        var constructor = node.Ancestors().OfType<ConstructorDeclarationSyntax>().FirstOrDefault();
        var typeDecl = node.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();

        var className = typeDecl?.Identifier.Text ?? "Global";
        string methodName;

        if (localFunc != null)
        {
            methodName = localFunc.Identifier.Text;
        }
        else if (method != null)
        {
            methodName = method.Identifier.Text;
        }
        else if (constructor != null)
        {
            methodName = constructor.Identifier.Text;
        }
        else
        {
            methodName = "Anonymous";
        }

        return (className, methodName);
    }

    private static string ExtractReceiverName(ExpressionSyntax expr)
    {
        if (expr is MemberAccessExpressionSyntax ma && ma.Expression is ThisExpressionSyntax)
        {
            return ma.Name.Identifier.Text;
        }
        return expr.ToString();
    }

    private static void AddHttpEvidence(
        string provider,
        string packageId,
        string text,
        LiteralExpressionSyntax literal,
        string relativeFilePath,
        List<SdkUsageEvidence> evidenceList)
    {
        var span = literal.GetLocation().GetLineSpan();
        evidenceList.Add(new SdkUsageEvidence(
            Provider: provider,
            PackageId: packageId,
            MatchedSymbol: text,
            Namespace: null,
            TypeName: "HttpClient",
            MemberName: null,
            EvidenceKind: EvidenceKind.HttpClientEndpoint,
            Location: new SourceLocation(relativeFilePath, span.StartLinePosition.Line + 1, span.StartLinePosition.Character + 1, span.EndLinePosition.Line + 1, span.EndLinePosition.Character + 1),
            CodeSnippet: TruncateSnippet(literal.ToString()),
            Detail: $"Direct HTTP endpoint reference to {provider.ToUpperInvariant()} API: '{text}'"
        ));
    }

    private static string TruncateSnippet(string snippet)
    {
        var singleLine = Regex.Replace(snippet.Trim(), @"\s+", " ");
        return singleLine.Length > 80 ? singleLine[..77] + "..." : singleLine;
    }
}
