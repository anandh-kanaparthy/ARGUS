using System.Text.Json;
using ContractGuard.Core.Models;

namespace ContractGuard.Engine.Licensing;

public interface IUsageMeter
{
    Task<UsageReport> GetUsageAsync(PlanTier plan, int planMaxScans, CancellationToken cancellationToken = default);
    Task<bool> CanExecuteScanAsync(PlanTier plan, int planMaxScans, CancellationToken cancellationToken = default);
    Task RecordScanAsync(CancellationToken cancellationToken = default);
    Task ResetUsageAsync(CancellationToken cancellationToken = default);
}

public class UsageMeter : IUsageMeter, IDisposable
{
    private readonly string _usageFilePath;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private static readonly JsonSerializerOptions s_readOptions = new() { PropertyNameCaseInsensitive = true };
    private static readonly JsonSerializerOptions s_writeOptions = new() { WriteIndented = true };
    private bool _disposed;

    private sealed record PersistedUsage(string PeriodYearMonth, int ScansCount, DateTimeOffset LastScanUtc);

    public UsageMeter(string? customConfigDir = null)
    {
        var configDir = customConfigDir ?? GetDefaultConfigDirectory();
        _usageFilePath = Path.Combine(configDir, "usage.json");
    }

    private static string GetDefaultConfigDirectory()
    {
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrEmpty(userProfile) && Directory.Exists(userProfile))
        {
            return Path.Combine(userProfile, ".argus");
        }
        return Path.Combine(Directory.GetCurrentDirectory(), ".argus");
    }

    private static string GetCurrentPeriodKey() => DateTimeOffset.UtcNow.ToString("yyyy-MM");

    private static DateTimeOffset GetNextMonthResetDate()
    {
        var now = DateTimeOffset.UtcNow;
        var nextMonth = now.AddMonths(1);
        return new DateTimeOffset(nextMonth.Year, nextMonth.Month, 1, 0, 0, 0, TimeSpan.Zero);
    }

    private async Task<PersistedUsage> ReadUsageAsync(CancellationToken cancellationToken)
    {
        var currentPeriod = GetCurrentPeriodKey();

        if (!File.Exists(_usageFilePath))
        {
            return new PersistedUsage(currentPeriod, 0, DateTimeOffset.UtcNow);
        }

        try
        {
            var json = await File.ReadAllTextAsync(_usageFilePath, cancellationToken);
            var parsed = JsonSerializer.Deserialize<PersistedUsage>(json, s_readOptions);

            if (parsed == null || parsed.PeriodYearMonth != currentPeriod)
            {
                // Month rolled over: return fresh usage count
                return new PersistedUsage(currentPeriod, 0, DateTimeOffset.UtcNow);
            }

            return parsed;
        }
        catch
        {
            // Corrupted usage file gracefully defaults to 0 without breaking developer workflow
            return new PersistedUsage(currentPeriod, 0, DateTimeOffset.UtcNow);
        }
    }

    private async Task SaveUsageAsync(PersistedUsage usage, CancellationToken cancellationToken)
    {
        var dir = Path.GetDirectoryName(_usageFilePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var json = JsonSerializer.Serialize(usage, s_writeOptions);
        await File.WriteAllTextAsync(_usageFilePath, json, cancellationToken);
    }

    public async Task<UsageReport> GetUsageAsync(PlanTier plan, int planMaxScans, CancellationToken cancellationToken = default)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            var usage = await ReadUsageAsync(cancellationToken);
            var effectiveLimit = plan == PlanTier.Enterprise || planMaxScans <= 0 ? int.MaxValue : planMaxScans;
            var isExceeded = plan != PlanTier.Enterprise && usage.ScansCount >= effectiveLimit;
            var remaining = Math.Max(0, effectiveLimit - usage.ScansCount);

            return new UsageReport(
                PeriodYearMonth: usage.PeriodYearMonth,
                ScansUsed: usage.ScansCount,
                ScanLimit: effectiveLimit,
                RemainingScans: remaining,
                ResetDateUtc: GetNextMonthResetDate(),
                IsLimitExceeded: isExceeded);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<bool> CanExecuteScanAsync(PlanTier plan, int planMaxScans, CancellationToken cancellationToken = default)
    {
        if (plan == PlanTier.Enterprise || planMaxScans <= 0)
        {
            return true;
        }

        var report = await GetUsageAsync(plan, planMaxScans, cancellationToken);
        return !report.IsLimitExceeded;
    }

    public async Task RecordScanAsync(CancellationToken cancellationToken = default)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            var current = await ReadUsageAsync(cancellationToken);
            var updated = current with
            {
                ScansCount = current.ScansCount + 1,
                LastScanUtc = DateTimeOffset.UtcNow
            };
            await SaveUsageAsync(updated, cancellationToken);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task ResetUsageAsync(CancellationToken cancellationToken = default)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            var reset = new PersistedUsage(GetCurrentPeriodKey(), 0, DateTimeOffset.UtcNow);
            await SaveUsageAsync(reset, cancellationToken);
        }
        finally
        {
            _lock.Release();
        }
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            _lock.Dispose();
            _disposed = true;
        }
        GC.SuppressFinalize(this);
    }
}