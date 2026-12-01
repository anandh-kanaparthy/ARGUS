using ContractGuard.Core.Models;
using ContractGuard.Engine.Licensing;
using Xunit;

namespace ContractGuard.Tests.Licensing;

public class UsageMeterTests
{
    private readonly string _testConfigDir;

    public UsageMeterTests()
    {
        _testConfigDir = Path.Combine(Path.GetTempPath(), "Argus_UsageTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_testConfigDir);
    }

    [Fact]
    public async Task FreshMeter_ShowsZeroScans()
    {
        var meter = new UsageMeter(_testConfigDir);
        var report = await meter.GetUsageAsync(PlanTier.Professional, 500);

        Assert.Equal(0, report.ScansUsed);
        Assert.Equal(500, report.ScanLimit);
        Assert.Equal(500, report.RemainingScans);
        Assert.False(report.IsLimitExceeded);

        CleanUp();
    }

    [Fact]
    public async Task RecordScan_IncrementsByOne()
    {
        var meter = new UsageMeter(_testConfigDir);
        await meter.RecordScanAsync();
        await meter.RecordScanAsync();
        await meter.RecordScanAsync();

        var report = await meter.GetUsageAsync(PlanTier.Professional, 500);
        Assert.Equal(3, report.ScansUsed);
        Assert.Equal(497, report.RemainingScans);
        Assert.False(report.IsLimitExceeded);

        CleanUp();
    }

    [Fact]
    public async Task QuotaExceeded_ReportsLimitExceeded()
    {
        var meter = new UsageMeter(_testConfigDir);

        // Record 5 scans with a limit of 5
        for (int i = 0; i < 5; i++)
        {
            await meter.RecordScanAsync();
        }

        var report = await meter.GetUsageAsync(PlanTier.Professional, 5);
        Assert.Equal(5, report.ScansUsed);
        Assert.Equal(0, report.RemainingScans);
        Assert.True(report.IsLimitExceeded);

        CleanUp();
    }

    [Fact]
    public async Task CanExecuteScan_ReturnsFalseWhenExceeded()
    {
        var meter = new UsageMeter(_testConfigDir);
        for (int i = 0; i < 3; i++)
        {
            await meter.RecordScanAsync();
        }

        Assert.True(await meter.CanExecuteScanAsync(PlanTier.Professional, 10));
        Assert.False(await meter.CanExecuteScanAsync(PlanTier.Professional, 3));

        CleanUp();
    }

    [Fact]
    public async Task Enterprise_AlwaysCanExecute()
    {
        var meter = new UsageMeter(_testConfigDir);
        for (int i = 0; i < 100; i++)
        {
            await meter.RecordScanAsync();
        }

        Assert.True(await meter.CanExecuteScanAsync(PlanTier.Enterprise, 10));

        var report = await meter.GetUsageAsync(PlanTier.Enterprise, 10);
        Assert.False(report.IsLimitExceeded);
        Assert.Equal(int.MaxValue, report.ScanLimit);

        CleanUp();
    }

    [Fact]
    public async Task ResetUsage_ClearsCounter()
    {
        var meter = new UsageMeter(_testConfigDir);
        await meter.RecordScanAsync();
        await meter.RecordScanAsync();

        var before = await meter.GetUsageAsync(PlanTier.Professional, 500);
        Assert.Equal(2, before.ScansUsed);

        await meter.ResetUsageAsync();

        var after = await meter.GetUsageAsync(PlanTier.Professional, 500);
        Assert.Equal(0, after.ScansUsed);

        CleanUp();
    }

    [Fact]
    public async Task PeriodYearMonth_MatchesCurrentMonth()
    {
        var meter = new UsageMeter(_testConfigDir);
        var report = await meter.GetUsageAsync(PlanTier.Community, 50);
        var expected = DateTimeOffset.UtcNow.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(expected, report.PeriodYearMonth);

        CleanUp();
    }

    private void CleanUp()
    {
        try { Directory.Delete(_testConfigDir, true); } catch { /* best effort */ }
    }
}
