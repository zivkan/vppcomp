using VppSim.Models;

namespace VppSim.Tests;

public class TradingLedgerTests
{
    private readonly DateTimeOffset _start = new(2024, 1, 1, 0, 0, 0, TimeSpan.FromHours(11));

    [Fact]
    public void ImportTrade_RecordsPositiveCost()
    {
        var ledger = new TradingLedger(_start);
        ledger.RecordTrade(_start, gridExchangeKwh: 1.0, importPricePerKwh: 0.10, exportPricePerKwh: 0.10);

        Assert.Equal(0.10, ledger.TotalProfitLoss, 4); // 1 kWh * $0.10/kWh
    }

    [Fact]
    public void ExportTrade_RecordsNegativeCost()
    {
        var ledger = new TradingLedger(_start);
        ledger.RecordTrade(_start, gridExchangeKwh: -1.0, importPricePerKwh: 0.10, exportPricePerKwh: 0.10);

        Assert.Equal(-0.10, ledger.TotalProfitLoss, 4); // revenue
    }

    [Fact]
    public void TrainingPeriod_FirstMonth()
    {
        var ledger = new TradingLedger(_start, trainingMonths: 1);

        // Trade in January (training)
        ledger.RecordTrade(_start.AddDays(5), -1.0, 0.10, 0.10);
        // Trade in February (competition)
        ledger.RecordTrade(_start.AddMonths(1).AddDays(5), -2.0, 0.10, 0.10);

        Assert.Equal(-0.10, ledger.TrainingProfitLoss, 4);
        Assert.Equal(-0.20, ledger.CompetitionProfitLoss, 4);
        Assert.Equal(-0.30, ledger.TotalProfitLoss, 4);
    }

    [Fact]
    public void MonthlyBreakdown_SeparatesMonths()
    {
        var ledger = new TradingLedger(_start);
        ledger.RecordTrade(_start.AddDays(1), 1.0, 0.08, 0.08);
        ledger.RecordTrade(_start.AddMonths(1).AddDays(1), -1.0, 0.12, 0.12);

        var breakdown = ledger.GetMonthlyBreakdown();
        Assert.Equal(2, breakdown.Count);
        Assert.True(breakdown[0].IsTraining);
        Assert.False(breakdown[1].IsTraining);
    }

    [Fact]
    public void TotalImportExport_TrackedCorrectly()
    {
        var ledger = new TradingLedger(_start);
        ledger.RecordTrade(_start, 5.0, 0.10, 0.10);   // import
        ledger.RecordTrade(_start, -3.0, 0.10, 0.10);  // export

        Assert.Equal(5.0, ledger.TotalImportKwh, 2);
        Assert.Equal(3.0, ledger.TotalExportKwh, 2);
    }

    [Fact]
    public void DifferentImportExportPrices_UsedCorrectly()
    {
        var ledger = new TradingLedger(_start);
        // Import at $0.20/kWh, export at $0.05/kWh
        ledger.RecordTrade(_start, 1.0, 0.20, 0.05);   // import: cost = 1 * 0.20 = 0.20
        ledger.RecordTrade(_start, -1.0, 0.20, 0.05);  // export: revenue = 1 * 0.05 = 0.05

        Assert.Equal(0.20, ledger.Trades[0].Cost, 4);
        Assert.Equal(-0.05, ledger.Trades[1].Cost, 4);
        Assert.Equal(0.15, ledger.TotalProfitLoss, 4);
    }
}
