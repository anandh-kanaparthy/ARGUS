using NuGet.Versioning;

namespace ContractGuard.Core.Versioning;

public static class VersionRangeMatcher
{
    /// <summary>
    /// Evaluates whether an installed version string falls within an affected version range.
    /// Supports standard NuGet ranges (e.g. "[1.0.0, 2.0.0)", "(, 44.0.0)") as well as
    /// friendly range expressions like "< 44.0.0", "<= 44.0.0", ">= 1.0.0, < 2.0.0".
    /// </summary>
    public static bool IsVersionAffected(string? installedVersionStr, string? affectedRangeStr)
    {
        if (string.IsNullOrWhiteSpace(installedVersionStr) || string.IsNullOrWhiteSpace(affectedRangeStr))
        {
            return false;
        }

        if (!NuGetVersion.TryParse(installedVersionStr.Trim(), out var installedVersion))
        {
            return false;
        }

        var trimmed = affectedRangeStr.Trim();

        // If it does not contain range syntax, treat as exact version
        if (!trimmed.Contains('<') && !trimmed.Contains('>') &&
            !trimmed.Contains('[') && !trimmed.Contains('(') &&
            !trimmed.Contains(']') && !trimmed.Contains(')'))
        {
            if (NuGetVersion.TryParse(trimmed, out var exactVersion))
            {
                return installedVersion == exactVersion;
            }
        }

        var normalizedRange = NormalizeRange(trimmed);
        if (VersionRange.TryParse(normalizedRange, out var versionRange))
        {
            return versionRange.Satisfies(installedVersion);
        }

        if (NuGetVersion.TryParse(trimmed, out var exactFallback))
        {
            return installedVersion == exactFallback;
        }

        return false;
    }

    private static string NormalizeRange(string range)
    {
        range = range.Trim();

        // Convert friendly "<= 44.0.0" to standard "(, 44.0.0]"
        if (range.StartsWith("<=", StringComparison.Ordinal) && NuGetVersion.TryParse(range[2..].Trim(), out _))
        {
            return $"(, {range[2..].Trim()}]";
        }

        // Convert friendly "< 44.0.0" to standard "(, 44.0.0)"
        if (range.StartsWith('<') && NuGetVersion.TryParse(range[1..].Trim(), out _))
        {
            return $"(, {range[1..].Trim()})";
        }

        // Convert friendly ">= 1.0.0" to standard "[1.0.0, )"
        if (range.StartsWith(">=", StringComparison.Ordinal) && NuGetVersion.TryParse(range[2..].Trim(), out _))
        {
            return $"[{range[2..].Trim()}, )";
        }

        // Convert friendly "> 1.0.0" to standard "(1.0.0, )"
        if (range.StartsWith('>') && NuGetVersion.TryParse(range[1..].Trim(), out _))
        {
            return $"({range[1..].Trim()}, )";
        }

        // Convert ">= 1.0.0, < 2.0.0" to "[1.0.0, 2.0.0)"
        if (range.Contains(','))
        {
            var parts = range.Split(',', StringSplitOptions.TrimEntries);
            if (parts.Length == 2)
            {
                string? minPart = null;
                bool minInclusive = true;
                string? maxPart = null;
                bool maxInclusive = false;

                foreach (var part in parts)
                {
                    if (part.StartsWith(">=", StringComparison.Ordinal))
                    {
                        minPart = part[2..].Trim();
                        minInclusive = true;
                    }
                    else if (part.StartsWith('>'))
                    {
                        minPart = part[1..].Trim();
                        minInclusive = false;
                    }
                    else if (part.StartsWith("<=", StringComparison.Ordinal))
                    {
                        maxPart = part[2..].Trim();
                        maxInclusive = true;
                    }
                    else if (part.StartsWith('<'))
                    {
                        maxPart = part[1..].Trim();
                        maxInclusive = false;
                    }
                }

                if (minPart != null && maxPart != null)
                {
                    var leftBracket = minInclusive ? "[" : "(";
                    var rightBracket = maxInclusive ? "]" : ")";
                    return $"{leftBracket}{minPart}, {maxPart}{rightBracket}";
                }
            }
        }

        return range;
    }
}
