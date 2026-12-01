using System.Reflection;
using ContractGuard.Core.Models;
using ContractGuard.Engine.Licensing;
using ContractGuard.Engine;
using ContractGuard.Engine.Intelligence;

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

            case "account":
                if (args.Length > 1)
                {
                    var sub = args[1].ToLowerInvariant();
                    return sub switch
                    {
                        "status" => await RunAccountStatusAsync(),
                        "login" => args.Length > 2 ? await RunAccountLoginAsync(args[2]) : AccountLoginUsage(),
                        "logout" => await RunAccountLogoutAsync(),
                        _ => AccountUsage()
                    };
                }
                return AccountUsage();

            case "usage":
                return await RunUsageAsync();

            case "plan":
                PrintPlanComparison();
                return 0;

            case "registry":
                if (args.Length > 1)
                {
                    var sub = args[1].ToLowerInvariant();
                    return sub switch
                    {
                        "validate" => RunRegistryValidate(args[2..]),
                        "sources" => RunRegistrySources(args[2..]),
                        "sync" => await RunRegistrySyncAsync(args[2..]),
                        "status" => RunRegistryStatus(args[2..]),
                        "inspect" => RunRegistryInspect(args[2..]),
                        "verify" => RunRegistryVerify(args[2..]),
                        _ => PrintRegistryUsage()
                    };
                }
                return PrintRegistryUsage();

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
          registry <subcommand>    Manage upstream provider intelligence and source pipelines
          account <subcommand>     Manage license status, activation, and account tier
          usage                    Display current monthly scan quota and usage metrics
          plan                     Compare Community, Professional, Business, and Enterprise plans
          version                  Show version information
          help                     Display this help screen

        COMMERCIAL SUBCOMMANDS:
          account status           Display active plan, license validity, and entitlements
          account login <token>    Import and activate a signed license token
          account logout           Remove installed license token (reverts to Community)

        REGISTRY SUBCOMMANDS:
          registry sources         List configured authoritative provider feeds and documentation
          registry sync            Run autonomous discovery pipeline across upstream sources
          registry status          Display registry health, candidate counts, and tracking status
          registry inspect <id>    Inspect detailed provenance, hashes, and validation for a record
          registry verify <id>     Promote an evidence-verified candidate to production registry
          registry validate [dir]  Validate upstream change registry JSON files

        OPTIONS (scan):
          --format <format>        Output format: terminal, json, sarif, summary (default: terminal)
          --output <file>          Write report to file (e.g. report.json, report.sarif)
          --sarif <file>           Export SARIF v2.1.0 log to file for GitHub Code Scanning
          --pr-summary <file>      Export GitHub Pull Request Markdown summary to file
          --github-annotation      Emit GitHub Actions workflow log annotations (::error / ::warning)
          --severity <level>       Filter minimum severity (Low, Medium, High, Critical)
          --confidence <level>     Filter minimum confidence (Level0 to Level4)
          --fail-on-risk           Exit with code 1 if matching compatibility risks are found

        OPTIONS (registry sync):
          --dry-run                Simulate discovery and validation without saving candidates or state
          --provider <name>        Filter sync to a specific provider (stripe, openai, twilio, aws, azure)

        EXAMPLES:
          argus scan .
          argus scan ./src/PaymentService.csproj --format json
          argus scan . --sarif argus.sarif --pr-summary summary.md
          argus scan . --output report.json --fail-on-risk
          argus registry sources
          argus registry sync --dry-run
          argus registry status
          argus registry inspect STRIPE-2024-001
          argus registry validate ./registry
          argus account status
          argus usage
          argus plan

        """);
    }

    private static int PrintRegistryUsage()
    {
        Console.ForegroundColor = ConsoleColor.Yellow;
        Console.WriteLine("""
        Usage: argus registry <subcommand> [options]

        Subcommands:
          sources [--provider <name>]    List configured authoritative sources
          sync [--dry-run] [--provider]  Run autonomous change discovery pipeline
          status                         Display registry and candidate summary
          inspect <changeId>             Inspect record provenance and verification details
          verify <changeId>              Promote a verified candidate to production
          validate [dir]                 Validate change registry JSON schema
        """);
        Console.ResetColor();
        return 2;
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

            if (arg is "-f" or "--format" && i + 1 < args.Length)
            {
                format = args[++i].ToLowerInvariant();
            }
            else if (arg is "-o" or "--output" && i + 1 < args.Length)
            {
                outputFile = args[++i];
            }
            else if (arg == "--sarif" && i + 1 < args.Length)
            {
                sarifFile = args[++i];
            }
            else if (arg == "--pr-summary" && i + 1 < args.Length)
            {
                prSummaryFile = args[++i];
            }
            else if (arg == "--github-annotation")
            {
                emitAnnotations = true;
            }
            else if (arg == "--fail-on-risk")
            {
                failOnRisk = true;
            }
            else if (arg == "--severity" && i + 1 < args.Length)
            {
                if (Enum.TryParse<ChangeSeverity>(args[++i], ignoreCase: true, out var sev))
                {
                    minSeverity = sev;
                }
            }
            else if (arg == "--confidence" && i + 1 < args.Length)
            {
                if (Enum.TryParse<ConfidenceLevel>(args[++i], ignoreCase: true, out var conf))
                {
                    minConfidence = conf;
                }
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

            var filteredFindings = report.Findings
                .Where(f => f.Severity >= minSeverity && f.Confidence >= minConfidence)
                .ToList();

            var filteredReport = report with
            {
                Findings = filteredFindings,
                Summary = report.Summary with { TotalFindings = filteredFindings.Count }
            };

            string outputContent = format switch
            {
                "json" => engine.FormatJsonReport(filteredReport),
                "sarif" => engine.FormatSarifReport(filteredReport),
                "summary" => engine.FormatPrSummary(filteredReport),
                _ => engine.FormatTerminalReport(filteredReport)
            };

            if (!string.IsNullOrEmpty(outputFile))
            {
                var dir = Path.GetDirectoryName(outputFile);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                await File.WriteAllTextAsync(outputFile, outputContent);
                Console.WriteLine($"[OUTPUT] Report written to: {Path.GetFullPath(outputFile)}");
            }
            else
            {
                Console.WriteLine(outputContent);
            }

            if (!string.IsNullOrEmpty(sarifFile))
            {
                var sarifDir = Path.GetDirectoryName(sarifFile);
                if (!string.IsNullOrEmpty(sarifDir)) Directory.CreateDirectory(sarifDir);
                var sarifContent = engine.FormatSarifReport(filteredReport);
                await File.WriteAllTextAsync(sarifFile, sarifContent);
                Console.WriteLine($"[SARIF] Exported OASIS SARIF 2.1.0 log to: {Path.GetFullPath(sarifFile)}");
            }

            if (!string.IsNullOrEmpty(prSummaryFile))
            {
                var prDir = Path.GetDirectoryName(prSummaryFile);
                if (!string.IsNullOrEmpty(prDir)) Directory.CreateDirectory(prDir);
                var summaryContent = engine.FormatPrSummary(filteredReport);
                await File.WriteAllTextAsync(prSummaryFile, summaryContent);
                Console.WriteLine($"[PR-SUMMARY] Exported Markdown PR summary to: {Path.GetFullPath(prSummaryFile)}");
            }

            if (emitAnnotations)
            {
                EmitGitHubWorkflowAnnotations(filteredFindings);
            }

            try
            {
                using var usageMeter = new UsageMeter();
                await usageMeter.RecordScanAsync();
            }
            catch
            {
                // Metering failure must not interrupt developer workflows
            }

            if (failOnRisk && filteredFindings.Any(f => f.Confidence == ConfidenceLevel.Level3StrongCompatibilityEvidence))
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.Error.WriteLine("\n[FAILURE] High-confidence compatibility risks detected. Failing process as requested (--fail-on-risk).");
                Console.ResetColor();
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

    private static int RunRegistrySources(string[] args)
    {
        string? providerFilter = null;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--provider" && i + 1 < args.Length)
            {
                providerFilter = args[++i];
            }
        }

        var engine = new ContractGuardEngine();
        var sources = engine.GetRegistrySources(providerFilter);
        var tracking = engine.GetSourceTrackingState();
        var trackingMap = tracking.Sources.ToDictionary(s => s.SourceId, StringComparer.OrdinalIgnoreCase);

        Console.WriteLine("================================================================================");
        Console.WriteLine("                    ARGUS AUTHORITATIVE PROVIDER SOURCES                        ");
        Console.WriteLine("================================================================================");
        Console.WriteLine($"Configured Sources: {sources.Count}");
        if (!string.IsNullOrEmpty(providerFilter)) Console.WriteLine($"Provider Filter:    {providerFilter}");
        Console.WriteLine();

        var byProvider = sources.GroupBy(s => s.ProviderId, StringComparer.OrdinalIgnoreCase);
        foreach (var group in byProvider)
        {
            Console.WriteLine($"[{group.Key.ToUpperInvariant()}]");
            foreach (var src in group)
            {
                trackingMap.TryGetValue(src.SourceId, out var state);
                var lastChecked = state != null ? state.LastCheckedAtUtc.ToString("yyyy-MM-dd HH:mm") + " UTC" : "Never";
                var hashFragment = state != null && state.LastContentSha256.Length >= 8 ? state.LastContentSha256[..8] : "None";

                Console.WriteLine($"  - {src.SourceId,-28} [{src.FeedKind,-13}] Package: {src.DefaultPackageId ?? "None"}");
                Console.WriteLine($"    Name:         {src.SourceName}");
                Console.WriteLine($"    URL:          {src.SourceUrl}");
                Console.WriteLine($"    Last Checked: {lastChecked} (Hash: {hashFragment})");
                Console.WriteLine();
            }
        }

        return 0;
    }

    private static async Task<int> RunRegistrySyncAsync(string[] args)
    {
        bool dryRun = false;
        string? providerFilter = null;

        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--dry-run") dryRun = true;
            else if (args[i] == "--provider" && i + 1 < args.Length) providerFilter = args[++i];
        }

        Console.WriteLine("================================================================================");
        Console.WriteLine("                   ARGUS PROVIDER INTELLIGENCE SYNC PIPELINE                    ");
        Console.WriteLine("================================================================================");
        Console.WriteLine($"Mode:       {(dryRun ? "DRY RUN (Simulated, no candidate or state writes)" : "LIVE SYNC")}");
        if (!string.IsNullOrEmpty(providerFilter)) Console.WriteLine($"Provider:   {providerFilter}");
        Console.WriteLine("Checking authoritative upstream feeds...");
        Console.WriteLine();

        var engine = new ContractGuardEngine();
        var report = await engine.SyncRegistryAsync(new IntelligenceSyncOptions(DryRun: dryRun, ProviderFilter: providerFilter));

        Console.WriteLine("--------------------------------------------------------------------------------");
        Console.WriteLine("SYNC EXECUTION SUMMARY");
        Console.WriteLine("--------------------------------------------------------------------------------");
        Console.WriteLine($"Sources Checked:        {report.SourcesChecked} ({report.SourcesSucceeded} succeeded, {report.SourcesFailed} failed)");
        Console.WriteLine($"Candidates Discovered:  {report.CandidatesDiscovered}");
        Console.WriteLine($"Duplicates Skipped:     {report.DuplicatesSkipped}");
        Console.WriteLine($"Candidates Written:     {report.CandidatesWritten}");
        Console.WriteLine($"Total Awaiting Review:  {report.RecordsAwaitingReview}");
        Console.WriteLine($"Duration:               {report.DurationMs} ms");

        if (report.Errors.Count > 0)
        {
            Console.WriteLine();
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"Errors ({report.Errors.Count}):");
            foreach (var err in report.Errors) Console.WriteLine($"  - {err}");
            Console.ResetColor();
        }

        if (report.Warnings.Count > 0)
        {
            Console.WriteLine();
            Console.ForegroundColor = ConsoleColor.Yellow;
            Console.WriteLine($"Warnings ({report.Warnings.Count}):");
            foreach (var warn in report.Warnings.Take(5)) Console.WriteLine($"  - {warn}");
            if (report.Warnings.Count > 5) Console.WriteLine($"  ... and {report.Warnings.Count - 5} more warnings");
            Console.ResetColor();
        }

        Console.WriteLine("================================================================================");
        return report.SourcesFailed > 0 && report.SourcesSucceeded == 0 ? 1 : 0;
    }

    private static int RunRegistryStatus(string[] args)
    {
        var engine = new ContractGuardEngine();
        var tracking = engine.GetSourceTrackingState();
        var candidates = engine.CandidateManager.GetCandidates();

        Console.WriteLine("================================================================================");
        Console.WriteLine("                       ARGUS REGISTRY INTELLIGENCE STATUS                       ");
        Console.WriteLine("================================================================================");
        var validation = engine.ValidateRegistry();
        Console.WriteLine($"Production Status:      {(validation.IsValid ? "HEALTHY" : "ERRORS DETECTED")}");
        Console.WriteLine($"Production Records:     {validation.LoadedCount} verified entries");
        Console.WriteLine($"Candidate Records:      {candidates.Count} awaiting human review");
        Console.WriteLine($"Configured Sources:     {engine.GetRegistrySources().Count} sources");
        Console.WriteLine($"Last Synchronized:      {(tracking.LastSyncUtc == DateTimeOffset.MinValue ? "Never" : tracking.LastSyncUtc.ToString("yyyy-MM-dd HH:mm:ss") + " UTC")}");
        Console.WriteLine();

        if (candidates.Count > 0)
        {
            Console.WriteLine("Candidates Awaiting Review:");
            foreach (var cand in candidates.Take(5))
            {
                Console.WriteLine($"  - [{cand.Status}] {cand.ChangeId,-25} {cand.Provider,-8} {cand.Summary}");
            }
            if (candidates.Count > 5)
            {
                Console.WriteLine($"  ... and {candidates.Count - 5} more candidates in registry/candidates/");
            }
        }
        else
        {
            Console.WriteLine("No pending candidates awaiting review.");
        }

        Console.WriteLine("================================================================================");
        return 0;
    }

    private static int RunRegistryInspect(string[] args)
    {
        if (args.Length == 0)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.Error.WriteLine("Error: Missing change ID. Usage: argus registry inspect <changeId>");
            Console.ResetColor();
            return 2;
        }

        var changeId = args[0];
        var engine = new ContractGuardEngine();
        var change = engine.InspectChange(changeId);

        if (change == null)
        {
            Console.ForegroundColor = ConsoleColor.Yellow;
            Console.WriteLine($"No record found matching ChangeId '{changeId}' in production registry or candidate store.");
            Console.ResetColor();
            return 1;
        }

        Console.WriteLine("================================================================================");
        Console.WriteLine($"RECORD INSPECTION: {change.ChangeId}");
        Console.WriteLine("================================================================================");
        Console.WriteLine($"Provider:            {change.Provider.ToUpperInvariant()} (Product: {change.ProductOrApi})");
        Console.WriteLine($"Package ID:          {change.PackageId ?? "Not assigned"}");
        Console.WriteLine($"Status:              {change.Status} (Announcement: {change.AnnouncementStatus})");
        Console.WriteLine($"Category:            {change.Category}");
        Console.WriteLine($"Severity:            {change.Severity}");
        Console.WriteLine($"Affected Range:      {change.AffectedVersionRange}");
        Console.WriteLine($"Affected Symbol:     {change.AffectedSymbol}");
        if (!string.IsNullOrEmpty(change.AffectedField)) Console.WriteLine($"Affected Field:      {change.AffectedField}");
        if (!string.IsNullOrEmpty(change.AffectedEndpoint)) Console.WriteLine($"Affected Endpoint:   {change.AffectedEndpoint}");
        Console.WriteLine($"Published At:        {change.PublishedAt ?? "Unknown"}");
        Console.WriteLine($"Effective At:        {change.EffectiveAt ?? "Unknown"}");
        Console.WriteLine($"Verified At:         {change.VerifiedAt ?? "Unverified"}");
        Console.WriteLine($"Official Source URL: {change.SourceUrl}");
        Console.WriteLine($"Document Title:      {change.SourceDocumentTitle ?? "Unknown"}");
        Console.WriteLine($"Source Content Hash: {change.SourceContentHash ?? "None"}");
        Console.WriteLine($"Summary:             {change.Summary}");
        Console.WriteLine($"Old Behavior:        {change.OldBehavior}");
        Console.WriteLine($"New Behavior:        {change.NewBehavior}");
        Console.WriteLine($"Recommended Action:  {change.RecommendedAction}");
        if (!string.IsNullOrEmpty(change.VerificationNotes))
        {
            Console.WriteLine($"Verification Notes:  {change.VerificationNotes}");
        }
        Console.WriteLine("================================================================================");

        return 0;
    }

    private static int RunRegistryVerify(string[] args)
    {
        if (args.Length == 0)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.Error.WriteLine("Error: Missing change ID. Usage: argus registry verify <changeId> [notes]");
            Console.ResetColor();
            return 2;
        }

        var changeId = args[0];
        string? notes = args.Length > 1 ? string.Join(" ", args[1..]) : null;

        var engine = new ContractGuardEngine();
        var success = engine.VerifyCandidate(changeId, notes);

        if (success)
        {
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine($"[PROMOTED] Candidate '{changeId}' has been verified and promoted to production registry.");
            Console.ResetColor();
            return 0;
        }

        Console.ForegroundColor = ConsoleColor.Red;
        Console.Error.WriteLine($"[FAILED] Candidate '{changeId}' was not found in candidate store or could not be verified.");
        Console.ResetColor();
        return 1;
    }

    private static int AccountUsage()
    {
        Console.ForegroundColor = ConsoleColor.Yellow;
        Console.WriteLine("""
        Usage: argus account <subcommand>

        Subcommands:
          status          Display active plan, license validity, and entitlements
          login <token>   Import and activate a signed license token
          logout          Remove installed license token (reverts to Community)
        """);
        Console.ResetColor();
        return 2;
    }

    private static int AccountLoginUsage()
    {
        Console.ForegroundColor = ConsoleColor.Yellow;
        Console.Error.WriteLine("Usage: argus account login <token>");
        Console.ResetColor();
        return 2;
    }

    private static async Task<int> RunAccountStatusAsync()
    {
        var licenseService = new LicenseService();
        var result = await licenseService.ValidateInstalledLicenseAsync();
        using var meter = new UsageMeter();
        var maxScans = result.License?.MaxMonthlyScans ?? 50;
        var usage = await meter.GetUsageAsync(result.Plan, maxScans);

        Console.WriteLine("================================================================================");
        Console.WriteLine("                        ARGUS ACCOUNT & LICENSE STATUS");
        Console.WriteLine("================================================================================");
        Console.WriteLine($"  Plan:           {result.Plan.ToString().ToUpperInvariant()}");
        Console.WriteLine($"  Status:         {result.Status}");
        Console.WriteLine($"  Message:        {result.Message}");

        if (result.License != null)
        {
            Console.WriteLine($"  Customer:       {result.License.CustomerEmail}");
            Console.WriteLine($"  Organization:   {result.License.OrganizationName}");
            Console.WriteLine($"  License ID:     {result.License.LicenseId}");
            Console.WriteLine($"  Valid Until:    {result.License.ExpiresAtUtc:yyyy-MM-dd}");
            Console.WriteLine($"  Days Remaining: {result.DaysRemaining}");
            Console.WriteLine();
            Console.WriteLine("  Feature Entitlements:");
            foreach (var feature in result.License.AllowedFeatures)
            {
                Console.ForegroundColor = ConsoleColor.Green;
                Console.Write("    + ");
                Console.ResetColor();
                Console.WriteLine(feature);
            }
        }
        else
        {
            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine("  COMMUNITY PLAN (Free)");
            Console.ResetColor();
        }

        Console.WriteLine();
        Console.WriteLine("  Usage This Month:");
        Console.WriteLine($"    Scans Used:  {usage.ScansUsed}");
        Console.WriteLine($"    Scan Limit:  {(usage.ScanLimit == int.MaxValue ? "Unlimited" : usage.ScanLimit.ToString())}");
        Console.WriteLine($"    Remaining:   {(usage.ScanLimit == int.MaxValue ? "Unlimited" : usage.RemainingScans.ToString())}");
        Console.WriteLine($"    Resets On:   {usage.ResetDateUtc:yyyy-MM-dd}");
        Console.WriteLine("================================================================================");
        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine("  Licensing documentation: https://github.com/anandh-kanaparthy/ARGUS/blob/master/docs/commercial-licensing.md");
        Console.ResetColor();
        return result.IsValid ? 0 : 1;
    }

    private static async Task<int> RunAccountLoginAsync(string rawToken)
    {
        Console.WriteLine("[ARGUS] Validating license token...");
        var licenseService = new LicenseService();
        try
        {
            await licenseService.InstallLicenseTokenAsync(rawToken);
            var result = await licenseService.ValidateInstalledLicenseAsync();
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine("[SUCCESS] License activated.");
            Console.ResetColor();
            Console.WriteLine($"  Plan:         {result.Plan}");
            Console.WriteLine($"  Customer:     {result.License?.CustomerEmail}");
            Console.WriteLine($"  Organization: {result.License?.OrganizationName}");
            Console.WriteLine($"  Valid Until:  {result.License?.ExpiresAtUtc:yyyy-MM-dd}");
            return 0;
        }
        catch (InvalidOperationException ex)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.Error.WriteLine($"[FAILED] {ex.Message}");
            Console.ResetColor();
            return 1;
        }
    }

    private static async Task<int> RunAccountLogoutAsync()
    {
        var licenseService = new LicenseService();
        await licenseService.RemoveInstalledLicenseAsync();
        Console.ForegroundColor = ConsoleColor.Yellow;
        Console.WriteLine("[ARGUS] License token removed. Reverted to Community Plan.");
        Console.ResetColor();
        return 0;
    }

    private static async Task<int> RunUsageAsync()
    {
        var licenseService = new LicenseService();
        var licenseResult = await licenseService.ValidateInstalledLicenseAsync();
        var maxScans = licenseResult.License?.MaxMonthlyScans ?? 50;
        using var meter = new UsageMeter();
        var usage = await meter.GetUsageAsync(licenseResult.Plan, maxScans);

        Console.WriteLine("================================================================================");
        Console.WriteLine("                        ARGUS USAGE - MONTHLY QUOTA");
        Console.WriteLine("================================================================================");
        Console.WriteLine($"  Period:       {usage.PeriodYearMonth}");
        Console.WriteLine($"  Plan:         {licenseResult.Plan.ToString().ToUpperInvariant()}");
        Console.WriteLine($"  Scans Used:   {usage.ScansUsed}");
        Console.WriteLine($"  Scan Limit:   {(usage.ScanLimit == int.MaxValue ? "Unlimited" : usage.ScanLimit.ToString())}");
        Console.WriteLine($"  Remaining:    {(usage.ScanLimit == int.MaxValue ? "Unlimited" : usage.RemainingScans.ToString())}");
        Console.WriteLine($"    Resets On:  {usage.ResetDateUtc:yyyy-MM-dd}");
        if (usage.IsLimitExceeded)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine("  [WARNING] Monthly scan quota has been reached.");
            Console.ResetColor();
        }
        Console.WriteLine("================================================================================");
        return 0;
    }

    private static void PrintPlanComparison()
    {
        Console.WriteLine("""
        ================================================================================
                            ARGUS PLAN COMPARISON
        ================================================================================

          COMMUNITY (Free)
          + Basic dependency scan and terminal/JSON reports
          - Multi-hop call chain tracing      (requires Professional)
          - SARIF 2.1.0 export               (requires Professional)
          - PR summaries                     (requires Professional)
          - Continuous registry sync         (requires Professional)

          PROFESSIONAL
          + Everything in Community
          + Multi-hop inter-procedural call chain tracing
          + DI container resolution
          + SARIF 2.1.0 export for GitHub Code Scanning
          + GitHub PR intelligence summaries
          + Continuous provider change feed sync

          BUSINESS
          + Everything in Professional
          + Candidate review workflows
          + Multi-repository monitoring
          + Team alerting and policy enforcement

          ENTERPRISE
          + Everything in Business
          + Custom private provider registry feeds
          + Unlimited monthly scans
          + Organizational compliance auditing

        ================================================================================
          Licensing architecture: docs/commercial-licensing.md
          Repository:             https://github.com/anandh-kanaparthy/ARGUS
        ================================================================================
        """);
    }
}