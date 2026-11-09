using System.Reflection;
using ContractGuard.Core.Models;
using ContractGuard.Engine;

namespace ContractGuard.Cli;

public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0";

        if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
        {
            PrintHelp(version);
            return 0;
        }

        if (args[0] is "-v" or "--version" or "version")
        {
            Console.WriteLine($"ARGUS version {version}");
            return 0;
        }

        var command = args[0].ToLowerInvariant();

        switch (command)
        {
            case "providers":
                PrintProviders();
                return 0;

            case "scan":
                return await RunScanAsync(args[1..]);

            case "registry":
                if (args.Length > 1 && args[1].Equals("validate", StringComparison.OrdinalIgnoreCase))
                {
                    return RunRegistryValidate(args[2..]);
                }
                Console.ForegroundColor = ConsoleColor.Red;
                Console.Error.WriteLine("Error: Unknown registry subcommand. Expected: 'argus registry validate [path]'");
                Console.ResetColor();
                return 2;

            default:
                // If the first argument is a directory or file path, assume scan
                if (Directory.Exists(args[0]) || File.Exists(args[0]))
                {
                    return await RunScanAsync(args);
                }

                Console.ForegroundColor = ConsoleColor.Red;
                Console.Error.WriteLine($"Error: Unknown command '{args[0]}'. Use 'argus --help' for usage.");
                Console.ResetColor();
                return 2;
        }
    }

    private static void PrintHelp(string version)
    {
        Console.WriteLine($"""
        ================================================================================
          ARGUS v{version}
          Third-Party API Dependency Intelligence for .NET
        ================================================================================

        USAGE:
          argus [command] [options]

        COMMANDS:
          scan <path>              Scan a solution, project, or directory for API dependency risks
          providers                List supported third-party API providers and SDK mappings
          registry validate [dir]  Validate upstream change registry JSON files
          version                  Show version information
          help                     Display this help screen

        OPTIONS (scan):
          --format <format>        Output format: terminal, json, sarif, summary (default: terminal)
          --output <file>          Write report to file (e.g. report.json, report.sarif)
          --sarif <file>           Export SARIF v2.1.0 log to file for GitHub Code Scanning
          --pr-summary <file>      Export GitHub Pull Request Markdown summary to file
          --github-annotation      Emit GitHub Actions workflow log annotations (::error / ::warning)
          --severity <level>       Filter minimum severity (Low, Medium, High, Critical)
          --confidence <level>     Filter minimum confidence (Level0 to Level4)
          --fail-on-risk           Exit with code 1 if matching compatibility risks are found

        EXAMPLES:
          argus scan .
          argus scan ./src/PaymentService.csproj --format json
          argus scan . --sarif argus.sarif --pr-summary summary.md
          argus scan . --output report.json --fail-on-risk
          argus registry validate ./registry

        """);
    }

    private static void PrintProviders()
    {
        Console.WriteLine("""
        --------------------------------------------------------------------------------
        SUPPORTED API PROVIDERS & SDK MAPPINGS
        --------------------------------------------------------------------------------
        1. Stripe
           Package: Stripe.net
           Namespaces: Stripe, Stripe.Checkout, Stripe.BillingPortal, Stripe.Issuing
           Capabilities: PaymentIntents, Charges, Customers, Subscriptions, Webhooks

        2. OpenAI
           Packages: OpenAI, Azure.AI.OpenAI
           Namespaces: OpenAI, OpenAI.Chat, OpenAI.Embeddings, Azure.AI.OpenAI
           Capabilities: ChatClient, Completions, Assistants, Audio, Embeddings

        3. Twilio
           Packages: Twilio
           Namespaces: Twilio, Twilio.Rest.Api.V2010.Account
           Capabilities: MessageResource, CallResource, Verify, Serverless

        4. Amazon Web Services (AWS)
           Packages: AWSSDK.Core, AWSSDK.S3
           Namespaces: Amazon, Amazon.S3, Amazon.S3.Model
           Capabilities: AmazonS3Client, IAmazonS3, PutObjectAsync, GetObjectAsync, ForcePathStyle

        5. Microsoft Azure
           Packages: Azure.Storage.Blobs, Microsoft.Azure.Storage.Blob, WindowsAzure.Storage
           Namespaces: Azure.Storage.Blobs, Microsoft.Azure.Storage.Blob
           Capabilities: BlobServiceClient, BlobClient, CloudBlockBlob, UploadAsync, Modern v12 Migration
        --------------------------------------------------------------------------------
        """);
    }

    private static async Task<int> RunScanAsync(string[] args)
    {
        string targetPath = ".";
        string format = "terminal";
        string? outputFile = null;
        string? sarifFile = null;
        string? prSummaryFile = null;
        bool emitAnnotations = false;
        bool failOnRisk = false;
        ChangeSeverity minSeverity = ChangeSeverity.Low;
        ConfidenceLevel minConfidence = ConfidenceLevel.Level0DependencyDetected;

        for (int i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (arg is "--format" && i + 1 < args.Length)
            {
                format = args[++i].ToLowerInvariant();
            }
            else if (arg is "--output" or "-o" && i + 1 < args.Length)
            {
                outputFile = args[++i];
            }
            else if (arg is "--sarif" && i + 1 < args.Length)
            {
                sarifFile = args[++i];
            }
            else if (arg is "--pr-summary" && i + 1 < args.Length)
            {
                prSummaryFile = args[++i];
            }
            else if (arg is "--github-annotation")
            {
                emitAnnotations = true;
            }
            else if (arg is "--severity" && i + 1 < args.Length)
            {
                if (Enum.TryParse<ChangeSeverity>(args[++i], true, out var parsedSev))
                {
                    minSeverity = parsedSev;
                }
            }
            else if (arg is "--confidence" && i + 1 < args.Length)
            {
                if (Enum.TryParse<ConfidenceLevel>(args[++i], true, out var parsedConf))
                {
                    minConfidence = parsedConf;
                }
            }
            else if (arg is "--fail-on-risk")
            {
                failOnRisk = true;
            }
            else if (!arg.StartsWith('-'))
            {
                targetPath = arg;
            }
        }

        try
        {
            var engine = new ContractGuardEngine();
            var report = await engine.ExecuteScanAsync(targetPath);

            // Filter findings if requested
            var filteredFindings = report.Findings
                .Where(f => f.Severity >= minSeverity && f.Confidence >= minConfidence)
                .ToList();

            var filteredReport = report with { Findings = filteredFindings };

            // Primary format output
            switch (format)
            {
                case "json":
                    var json = engine.FormatJsonReport(filteredReport);
                    if (outputFile != null)
                    {
                        await File.WriteAllTextAsync(outputFile, json);
                        Console.WriteLine($"JSON report written to {outputFile}");
                    }
                    else
                    {
                        Console.WriteLine(json);
                    }
                    break;

                case "sarif":
                    var sarif = engine.FormatSarifReport(filteredReport);
                    if (outputFile != null)
                    {
                        await File.WriteAllTextAsync(outputFile, sarif);
                        Console.WriteLine($"SARIF report written to {outputFile}");
                    }
                    else
                    {
                        Console.WriteLine(sarif);
                    }
                    break;

                case "summary":
                    var summary = engine.FormatPrSummary(filteredReport);
                    if (outputFile != null)
                    {
                        await File.WriteAllTextAsync(outputFile, summary);
                        Console.WriteLine($"PR Summary written to {outputFile}");
                    }
                    else
                    {
                        Console.WriteLine(summary);
                    }
                    break;

                default: // terminal
                    var text = engine.FormatTerminalReport(filteredReport);
                    Console.WriteLine(text);
                    if (outputFile != null)
                    {
                        await File.WriteAllTextAsync(outputFile, text);
                        Console.WriteLine($"Report written to {outputFile}");
                    }
                    break;
            }

            // Optional secondary file exports
            if (sarifFile != null && format != "sarif")
            {
                var sarif = engine.FormatSarifReport(filteredReport);
                await File.WriteAllTextAsync(sarifFile, sarif);
                Console.WriteLine($"SARIF export saved to {sarifFile}");
            }

            if (prSummaryFile != null && format != "summary")
            {
                var summary = engine.FormatPrSummary(filteredReport);
                await File.WriteAllTextAsync(prSummaryFile, summary);
                Console.WriteLine($"PR Summary export saved to {prSummaryFile}");
            }

            // Emit GitHub workflow annotations if enabled
            if (emitAnnotations)
            {
                EmitGitHubWorkflowAnnotations(filteredFindings);
            }

            if (failOnRisk && filteredFindings.Count > 0)
            {
                return 1;
            }

            return 0;
        }
        catch (Exception ex)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.Error.WriteLine($"\n[ERROR] Scan failed: {ex.Message}");
            Console.ResetColor();
            return 2;
        }
    }

    private static void EmitGitHubWorkflowAnnotations(IReadOnlyList<ImpactFinding> findings)
    {
        foreach (var finding in findings)
        {
            var isError = finding.Severity is ChangeSeverity.Critical or ChangeSeverity.High &&
                          finding.Confidence == ConfidenceLevel.Level3StrongCompatibilityEvidence;

            var cmd = isError ? "error" : "warning";
            var file = finding.Location?.FilePath ?? finding.InvolvedDependency.ProjectPath;
            var line = finding.Location?.StartLine ?? 1;
            var col = finding.Location?.StartColumn ?? 1;
            var title = $"{finding.Change.Provider.ToUpperInvariant()}: {finding.Change.ChangeId}";
            var message = $"{finding.Change.Summary}. Action: {finding.RecommendedAction}";

            Console.WriteLine($"::{cmd} file={file},line={line},col={col},title={title}::{message}");
        }
    }

    private static int RunRegistryValidate(string[] args)
    {
        string registryPath = args.Length > 0 ? args[0] : "registry";
        var engine = new ContractGuardEngine();
        var validationResult = engine.ValidateRegistry(registryPath);

        if (validationResult.IsValid)
        {
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine($"[VALID] Change registry at '{registryPath}' is valid ({validationResult.LoadedCount} verified entries loaded).");
            Console.ResetColor();
            return 0;
        }

        Console.ForegroundColor = ConsoleColor.Red;
        Console.Error.WriteLine($"[INVALID] Change registry at '{registryPath}' contains {validationResult.Errors.Count} errors:");
        foreach (var err in validationResult.Errors)
        {
            Console.Error.WriteLine($"  - {err}");
        }
        Console.ResetColor();
        return 2;
    }
}
