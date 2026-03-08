namespace VppSim.Models;

public class TradeRecord
{
    public DateTimeOffset Timestamp { get; set; }
    public double GridExchangeKwh { get; set; } // positive = imported, negative = exported
    public double ImportPricePerKwh { get; set; }
    public double ExportPricePerKwh { get; set; }
    public double Cost { get; set; } // positive = cost to owner, negative = revenue
}

public class MonthlyReport
{
    public int Year { get; set; }
    public int Month { get; set; }
    public bool IsTraining { get; set; }
    public double TotalImportKwh { get; set; }
    public double TotalExportKwh { get; set; }
    public double TotalCost { get; set; } // positive = net cost, negative = net profit
    public double AverageBuyPrice { get; set; } // $/kWh weighted average
    public double AverageSellPrice { get; set; } // $/kWh weighted average
    public int IntervalCount { get; set; }
}

public class TradingLedger
{
    private readonly List<TradeRecord> _trades = new();
    private readonly DateTimeOffset _simulationStart;
    private readonly int _trainingMonths;

    public TradingLedger(DateTimeOffset simulationStart, int trainingMonths = 1)
    {
        _simulationStart = simulationStart;
        _trainingMonths = trainingMonths;
    }

    public IReadOnlyList<TradeRecord> Trades => _trades;

    /// <summary>
    /// Record a trade for a single interval.
    /// gridExchangeKwh: positive = imported from grid (cost), negative = exported to grid (revenue)
    /// Import uses importPricePerKwh, export uses exportPricePerKwh.
    /// </summary>
    public void RecordTrade(DateTimeOffset timestamp, double gridExchangeKwh,
        double importPricePerKwh, double exportPricePerKwh)
    {
        // Cost = energy (kWh) * price ($/kWh)
        // Positive gridExchange = import = cost to owner (uses import price)
        // Negative gridExchange = export = revenue to owner (uses export price)
        double pricePerKwh = gridExchangeKwh >= 0 ? importPricePerKwh : exportPricePerKwh;
        double cost = gridExchangeKwh * pricePerKwh;

        _trades.Add(new TradeRecord
        {
            Timestamp = timestamp,
            GridExchangeKwh = gridExchangeKwh,
            ImportPricePerKwh = importPricePerKwh,
            ExportPricePerKwh = exportPricePerKwh,
            Cost = cost
        });
    }

    public bool IsTrainingPeriod(DateTimeOffset timestamp)
    {
        var trainingEnd = _simulationStart.AddMonths(_trainingMonths);
        return timestamp < trainingEnd;
    }

    /// <summary>Total P&L for training period (month 1). Negative = profit.</summary>
    public double TrainingProfitLoss => _trades
        .Where(t => IsTrainingPeriod(t.Timestamp))
        .Sum(t => t.Cost);

    /// <summary>Total P&L for competition period (months 2-12). Negative = profit.</summary>
    public double CompetitionProfitLoss => _trades
        .Where(t => !IsTrainingPeriod(t.Timestamp))
        .Sum(t => t.Cost);

    /// <summary>Total P&L for entire simulation. Negative = profit.</summary>
    public double TotalProfitLoss => _trades.Sum(t => t.Cost);

    public double TotalImportKwh => _trades.Where(t => t.GridExchangeKwh > 0).Sum(t => t.GridExchangeKwh);
    public double TotalExportKwh => _trades.Where(t => t.GridExchangeKwh < 0).Sum(t => Math.Abs(t.GridExchangeKwh));

    public List<MonthlyReport> GetMonthlyBreakdown()
    {
        return _trades
            .GroupBy(t => new { t.Timestamp.Year, t.Timestamp.Month })
            .OrderBy(g => g.Key.Year).ThenBy(g => g.Key.Month)
            .Select(g =>
            {
                var imports = g.Where(t => t.GridExchangeKwh > 0).ToList();
                var exports = g.Where(t => t.GridExchangeKwh < 0).ToList();

                return new MonthlyReport
                {
                    Year = g.Key.Year,
                    Month = g.Key.Month,
                    IsTraining = IsTrainingPeriod(g.First().Timestamp),
                    TotalImportKwh = imports.Sum(t => t.GridExchangeKwh),
                    TotalExportKwh = exports.Sum(t => Math.Abs(t.GridExchangeKwh)),
                    TotalCost = g.Sum(t => t.Cost),
                    AverageBuyPrice = imports.Count > 0
                        ? imports.Sum(t => t.ImportPricePerKwh * t.GridExchangeKwh) / imports.Sum(t => t.GridExchangeKwh)
                        : 0,
                    AverageSellPrice = exports.Count > 0
                        ? exports.Sum(t => t.ExportPricePerKwh * Math.Abs(t.GridExchangeKwh)) / exports.Sum(t => Math.Abs(t.GridExchangeKwh))
                        : 0,
                    IntervalCount = g.Count()
                };
            })
            .ToList();
    }
}
