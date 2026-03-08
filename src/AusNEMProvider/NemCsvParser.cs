using System.Globalization;

namespace AusNEMProvider;

public class NemDispatchRecord
{
    public DateTimeOffset SettlementDate { get; set; }
    public string RegionId { get; set; } = "";
    public double RegionalReferencePrice { get; set; }
    public double TotalDemand { get; set; }
}

public class NemPreDispatchRecord
{
    public DateTimeOffset ForecastTime { get; set; }
    public string RegionId { get; set; } = "";
    public double RegionalReferencePrice { get; set; }
    public double TotalDemand { get; set; }
}

public static class NemCsvParser
{
    public static DateTimeOffset RoundToInterval(DateTimeOffset dt, int intervalMinutes)
    {
        var ticks = dt.Ticks;
        var intervalTicks = TimeSpan.FromMinutes(intervalMinutes).Ticks;
        var rounded = new DateTime(ticks - (ticks % intervalTicks), dt.DateTime.Kind);
        return new DateTimeOffset(rounded, dt.Offset);
    }

    public static DateTimeOffset ParseAemoDateTime(string value)
    {
        var dt = DateTime.ParseExact(value.Trim(), new[]
        {
            "yyyy/MM/dd HH:mm:ss", "yyyy-MM-dd HH:mm:ss",
            "yyyy/MM/dd HH:mm", "yyyy-MM-dd HH:mm",
        }, CultureInfo.InvariantCulture, DateTimeStyles.None);
        var aest = new DateTimeOffset(dt, TimeSpan.FromHours(10));
        return aest.ToUniversalTime();
    }

    public static List<NemDispatchRecord> ParseDispatchCsv(string[] lines, string regionId)
    {
        var records = new List<NemDispatchRecord>();
        int settlementDateCol = -1, regionIdCol = -1, rrpCol = -1, totalDemandCol = -1;
        bool headerFound = false;

        foreach (var csvLine in lines)
        {
            var parts = SplitCsvLine(csvLine);
            if (parts.Length < 2) continue;

            if (parts[0] == "I" && ContainsIgnoreCase(parts, "SETTLEMENTDATE"))
            {
                settlementDateCol = Array.FindIndex(parts, p => p.Equals("SETTLEMENTDATE", StringComparison.OrdinalIgnoreCase));
                regionIdCol = Array.FindIndex(parts, p => p.Equals("REGIONID", StringComparison.OrdinalIgnoreCase));
                rrpCol = Array.FindIndex(parts, p => p.Equals("RRP", StringComparison.OrdinalIgnoreCase));
                totalDemandCol = Array.FindIndex(parts, p => p.Equals("TOTALDEMAND", StringComparison.OrdinalIgnoreCase));
                headerFound = settlementDateCol >= 0 && regionIdCol >= 0 && rrpCol >= 0;
                continue;
            }

            if (parts[0] == "D" && headerFound)
            {
                string rid = GetField(parts, regionIdCol);
                if (!rid.Equals(regionId, StringComparison.OrdinalIgnoreCase)) continue;

                records.Add(new NemDispatchRecord
                {
                    SettlementDate = ParseAemoDateTime(GetField(parts, settlementDateCol)),
                    RegionId = rid,
                    RegionalReferencePrice = ParseDouble(GetField(parts, rrpCol)),
                    TotalDemand = TryParseDouble(GetField(parts, totalDemandCol), 0),
                });
            }
        }

        return records;
    }

    public static List<NemPreDispatchRecord> ParsePreDispatchCsv(string[] lines, string regionId)
    {
        var records = new List<NemPreDispatchRecord>();
        int datetimeCol = -1, regionIdCol = -1, rrpCol = -1, totalDemandCol = -1;
        bool headerFound = false;

        foreach (var csvLine in lines)
        {
            var parts = SplitCsvLine(csvLine);
            if (parts.Length < 2) continue;

            if (parts[0] == "I" && ContainsIgnoreCase(parts, "DATETIME"))
            {
                datetimeCol = Array.FindIndex(parts, p => p.Equals("DATETIME", StringComparison.OrdinalIgnoreCase));
                regionIdCol = Array.FindIndex(parts, p => p.Equals("REGIONID", StringComparison.OrdinalIgnoreCase));
                rrpCol = Array.FindIndex(parts, p => p.Equals("RRP", StringComparison.OrdinalIgnoreCase));
                totalDemandCol = Array.FindIndex(parts, p => p.Equals("TOTALDEMAND", StringComparison.OrdinalIgnoreCase));
                headerFound = datetimeCol >= 0 && regionIdCol >= 0 && rrpCol >= 0;
                continue;
            }

            if (parts[0] == "D" && headerFound)
            {
                string rid = GetField(parts, regionIdCol);
                if (!rid.Equals(regionId, StringComparison.OrdinalIgnoreCase)) continue;

                records.Add(new NemPreDispatchRecord
                {
                    ForecastTime = ParseAemoDateTime(GetField(parts, datetimeCol)),
                    RegionId = rid,
                    RegionalReferencePrice = ParseDouble(GetField(parts, rrpCol)),
                    TotalDemand = TryParseDouble(GetField(parts, totalDemandCol), 0),
                });
            }
        }

        return records;
    }

    public static double ConvertMwhToKwh(double pricePerMwh) => pricePerMwh / 1000.0;

    internal static string[] SplitCsvLine(string l) => l.Split(',').Select(s => s.Trim().Trim('"')).ToArray();
    internal static string GetField(string[] parts, int index) => index >= 0 && index < parts.Length ? parts[index] : "";
    internal static bool ContainsIgnoreCase(string[] parts, string value) => parts.Any(p => p.Equals(value, StringComparison.OrdinalIgnoreCase));
    internal static double ParseDouble(string value) => double.Parse(value.Trim(), CultureInfo.InvariantCulture);
    internal static double TryParseDouble(string value, double defaultValue) =>
        double.TryParse(value.Trim(), NumberStyles.Float | NumberStyles.AllowLeadingSign,
            CultureInfo.InvariantCulture, out var result) ? result : defaultValue;
}
