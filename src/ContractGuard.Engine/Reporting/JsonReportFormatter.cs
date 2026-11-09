using System.Text.Json;
using System.Text.Json.Serialization;
using ContractGuard.Core.Models;

namespace ContractGuard.Engine.Reporting;

public static class JsonReportFormatter
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static string Format(CompatibilityReport report)
    {
        return JsonSerializer.Serialize(report, Options);
    }
}
