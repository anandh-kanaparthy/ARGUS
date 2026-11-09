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
            Console.WriteLine($"ContractGuard version {version}");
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
                Console.Error.WriteLine("Error: Unknown registry subcommand. Expected: 'contractguard registry validate [path]'");
                Console.ResetColor();
                return 2;

            default:
                // If the first argument is a directory or file path, assume scan
                if (Directory.Exists(args[0]) || File.Exists(args[0]))
                {
                    return await RunScanAsync(args);
                }

                Console.ForegroundColor = ConsoleColor.Red;
                Console.Error.WriteLine($"Error: Unknown command '{args[0]}'. Use 'contractguard --help' for usage.");
                Console.ResetColor();
                return 2;
        }
    }

    private static void PrintHelp(string version)
    {
        Console.WriteLine($"""
        ================================================================================
          CONTRACTGUARD v{version}
          Third-Party API Dependency Intelligence for .NET
        ================================================================================

        USAGE:
          contractguard [command] [options]

        COMMANDS:
          scan <path>              Scan a solution, project, or directory for API dependency risks
          providers                List supported third-party API providers and SDK mappings
          registry validate [dir]  Validate upstream change registry JSON files
          version                  Show version information
          help                     Display this help screen

        OPTIONS (scan):
          --format <terminal|json> Output format (default: terminal)
          --output <file>          Write report to file (e.g. report.json)
          --severity <level>       Filter minimum severity (Low, Medium, High, Critical)
          --confidence <level>     Filter minimum confidence (Level0 to Level4)
          --fail-on-risk           Exit with code 1 if matching compatibility risks are found

        EXAMPLES:
          contractguard scan .
          contractguard scan ./src/PaymentService.csproj --format json
          contractguard scan . --output report.json --fail-on-risk
          contractguard registry validate ./registry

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
        --------------------------------------------------------------------------------
        """);
    }

    private static async Task<int> RunScanAsync(string[] args)
    {
        string targetPath = ".";
        string format = "terminal";
        string? outputFile = null;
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

            if (format == "json")
            {
                var json = engine.FormatJsonReport(report with { Findings = filteredFindings });
                if (outputFile != null)
                {
                    await File.WriteAllTextAsync(outputFile, json);
                    Console.WriteLine($"Report written to {outputFile}");
                }
                else
                {
                    Console.WriteLine(json);
                }
            }
            else
            {
                var text = engine.FormatTerminalReport(report with { Findings = filteredFindings });
                Console.WriteLine(text);

                if (outputFile != null)
                {
                    await File.WriteAllTextAsync(outputFile, text);
                    Console.WriteLine($"Report written to {outputFile}");
                }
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
