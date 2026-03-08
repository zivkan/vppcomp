using System.Globalization;
using System.Text;
using System.Text.Json;
using VppSim.Configuration;
using VppSim.Simulation;

namespace VppSim.Reporting;

public static class HtmlReportGenerator
{
    public static void Generate(SimulationResult result, SimulationConfig config, string outputPath)
    {
        var tz = TimeZoneInfo.FindSystemTimeZoneById(config.TimeZoneId!);

        // Build interval data as JSON array
        var intervalsJson = new StringBuilder();
        intervalsJson.Append('[');
        for (int i = 0; i < result.Intervals.Count; i++)
        {
            var snap = result.Intervals[i];
            var localTime = TimeZoneInfo.ConvertTime(snap.Timestamp, tz);
            if (i > 0) intervalsJson.Append(',');
            intervalsJson.Append('{');
            intervalsJson.Append($"\"ts\":\"{localTime:yyyy-MM-ddTHH:mm:ss}\",");
            intervalsJson.Append($"\"solarKw\":{snap.SolarKw.ToString("F3", CultureInfo.InvariantCulture)},");
            intervalsJson.Append($"\"consumptionKw\":{snap.ConsumptionKw.ToString("F3", CultureInfo.InvariantCulture)},");
            intervalsJson.Append($"\"solar\":{snap.SolarKwh.ToString("F4", CultureInfo.InvariantCulture)},");
            intervalsJson.Append($"\"consumption\":{snap.ConsumptionKwh.ToString("F4", CultureInfo.InvariantCulture)},");
            intervalsJson.Append($"\"battery\":{snap.BatteryPercent.ToString("F1", CultureInfo.InvariantCulture)},");
            intervalsJson.Append($"\"batteryFlow\":{snap.BatteryFlowKwh.ToString("F4", CultureInfo.InvariantCulture)},");
            intervalsJson.Append($"\"importPrice\":{snap.ImportPricePerKwh.ToString("F4", CultureInfo.InvariantCulture)},");
            intervalsJson.Append($"\"exportPrice\":{snap.ExportPricePerKwh.ToString("F4", CultureInfo.InvariantCulture)},");
            intervalsJson.Append($"\"gridExchange\":{snap.GridExchangeKwh.ToString("F4", CultureInfo.InvariantCulture)},");
            intervalsJson.Append($"\"temp\":{snap.TemperatureCelsius.ToString("F1", CultureInfo.InvariantCulture)},");
            intervalsJson.Append($"\"cost\":{snap.IntervalCost.ToString("F4", CultureInfo.InvariantCulture)}");
            intervalsJson.Append('}');
        }
        intervalsJson.Append(']');

        // Summary data
        var summaryJson = JsonSerializer.Serialize(new
        {
            region = config.Region,
            startDate = config.SimulationStartDate.Value.ToString("yyyy-MM-dd"),
            endDate = config.SimulationEndDate.Value.ToString("yyyy-MM-dd"),
            batteryKwh = config.BatteryCapacityKwh,
            solarKw = config.SolarCapacityKw,
            inverterKw = config.InverterCapacityKw,
            competitionPL = -result.CompetitionProfitLoss,
            trainingPL = -result.TrainingProfitLoss,
            totalPL = -result.TotalProfitLoss,
            totalImportKwh = result.TotalImportKwh,
            totalExportKwh = result.TotalExportKwh,
            aborted = result.Aborted,
            abortReason = result.AbortReason ?? "",
            timeZone = config.TimeZoneId,
        });

        var html = GenerateHtml(intervalsJson.ToString(), summaryJson);
        var dir = Path.GetDirectoryName(Path.GetFullPath(outputPath));
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        File.WriteAllText(outputPath, html, Encoding.UTF8);
    }

    private static string GenerateHtml(string intervalsJson, string summaryJson)
    {
        return $@"<!DOCTYPE html>
<html lang=""en"">
<head>
<meta charset=""UTF-8"">
<meta name=""viewport"" content=""width=device-width, initial-scale=1.0"">
<title>VPP Simulation Report</title>
<script src=""https://cdn.jsdelivr.net/npm/chart.js@4""></script>
<style>
  * {{ margin: 0; padding: 0; box-sizing: border-box; }}
  body {{ font-family: -apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, sans-serif; background: #1a1a2e; color: #e0e0e0; padding: 20px; }}
  .header {{ text-align: center; margin-bottom: 30px; }}
  .header h1 {{ color: #00d4ff; font-size: 1.8em; margin-bottom: 5px; }}
  .header .subtitle {{ color: #888; font-size: 0.9em; }}
  .summary {{ display: grid; grid-template-columns: repeat(auto-fit, minmax(180px, 1fr)); gap: 12px; margin-bottom: 30px; max-width: 1200px; margin-left: auto; margin-right: auto; }}
  .summary-card {{ background: #16213e; border-radius: 8px; padding: 15px; text-align: center; }}
  .summary-card .label {{ color: #888; font-size: 0.8em; text-transform: uppercase; }}
  .summary-card .value {{ font-size: 1.4em; font-weight: bold; margin-top: 5px; }}
  .profit {{ color: #00e676; }}
  .loss {{ color: #ff5252; }}
  .controls {{ text-align: center; margin-bottom: 20px; }}
  .controls select {{ background: #16213e; color: #e0e0e0; border: 1px solid #333; padding: 8px 16px; border-radius: 4px; font-size: 1em; cursor: pointer; }}
  .controls button {{ background: #16213e; color: #e0e0e0; border: 1px solid #333; padding: 8px 12px; border-radius: 4px; font-size: 1em; cursor: pointer; margin: 0 4px; }}
  .controls button:hover {{ background: #1a2a4e; }}
  .chart-container {{ max-width: 1200px; margin: 0 auto 20px; background: #16213e; border-radius: 8px; padding: 15px; }}
  .chart-container h3 {{ color: #00d4ff; margin-bottom: 10px; font-size: 1em; }}
  .chart-wrap {{ position: relative; width: 100%; }}
  .chart-wrap.power {{ height: 350px; }}
  .chart-wrap.battery {{ height: 200px; }}
  .chart-wrap.price {{ height: 280px; }}
  .day-summary {{ max-width: 1200px; margin: 0 auto 20px; background: #16213e; border-radius: 8px; padding: 15px; display: grid; grid-template-columns: repeat(auto-fit, minmax(150px, 1fr)); gap: 10px; }}
  .day-summary .stat {{ text-align: center; }}
  .day-summary .stat .label {{ color: #888; font-size: 0.75em; text-transform: uppercase; }}
  .day-summary .stat .value {{ font-size: 1.1em; font-weight: bold; margin-top: 3px; }}
  table {{ width: 100%; border-collapse: collapse; font-size: 0.8em; }}
  th {{ background: #0f3460; color: #00d4ff; padding: 8px 6px; text-align: right; position: sticky; top: 0; }}
  th:first-child {{ text-align: left; }}
  td {{ padding: 6px; text-align: right; border-bottom: 1px solid #1a1a3e; }}
  td:first-child {{ text-align: left; font-family: monospace; }}
  tr:hover td {{ background: #1a2a4e; }}
  .table-container {{ max-width: 1200px; margin: 0 auto; background: #16213e; border-radius: 8px; padding: 15px; max-height: 500px; overflow-y: auto; }}
  .table-container h3 {{ color: #00d4ff; margin-bottom: 10px; font-size: 1em; }}
</style>
</head>
<body>

<div class=""header"">
  <h1>⚡ VPP Energy Trading Simulation Report</h1>
  <div class=""subtitle"" id=""subtitle""></div>
</div>

<div class=""summary"" id=""summary""></div>

<div class=""controls"">
  <button id=""prevDay"" onclick=""changeDay(-1)"">◀ Prev Day</button>
  <select id=""dayPicker"" onchange=""renderDay(this.value)""></select>
  <button id=""nextDay"" onclick=""changeDay(1)"">Next Day ▶</button>
</div>

<div class=""day-summary"" id=""daySummary""></div>

<div class=""chart-container"">
  <h3>Power Flows (kW) <label style=""font-size:0.8em;font-weight:normal;margin-left:20px;cursor:pointer;""><input type=""checkbox"" id=""showTemp"" onchange=""toggleTemp()""> Show Temperature</label></h3>
  <div class=""chart-wrap power""><canvas id=""powerChart""></canvas></div>
</div>

<div class=""chart-container"">
  <h3>Battery State of Charge (%)</h3>
  <div class=""chart-wrap battery""><canvas id=""batteryChart""></canvas></div>
</div>

<div class=""chart-container"">
  <h3>Prices ($/kWh) &amp; Interval P/L ($)</h3>
  <div class=""chart-wrap price""><canvas id=""priceChart""></canvas></div>
</div>

<div class=""table-container"">
  <h3>Interval Data</h3>
  <div id=""dataTable""></div>
</div>

<script>
const intervals = {intervalsJson};
const summary = {summaryJson};

// Group intervals by date
const dayMap = {{}};
const dayList = [];
intervals.forEach(d => {{
  const date = d.ts.substring(0, 10);
  if (!dayMap[date]) {{
    dayMap[date] = [];
    dayList.push(date);
  }}
  dayMap[date].push(d);
}});

// Render summary
document.getElementById('subtitle').textContent =
  `${{summary.region}} | ${{summary.startDate}} to ${{summary.endDate}} | TZ: ${{summary.timeZone}}`;

const plClass = v => v >= 0 ? 'profit' : 'loss';
const plSign = v => v >= 0 ? '+' : '';
document.getElementById('summary').innerHTML = `
  <div class=""summary-card""><div class=""label"">Competition P&amp;L</div><div class=""value ${{plClass(summary.competitionPL)}}"">${{plSign(summary.competitionPL)}}$${{summary.competitionPL.toFixed(2)}}</div></div>
  <div class=""summary-card""><div class=""label"">Training P&amp;L</div><div class=""value ${{plClass(summary.trainingPL)}}"">${{plSign(summary.trainingPL)}}$${{summary.trainingPL.toFixed(2)}}</div></div>
  <div class=""summary-card""><div class=""label"">Total P&amp;L</div><div class=""value ${{plClass(summary.totalPL)}}"">${{plSign(summary.totalPL)}}$${{summary.totalPL.toFixed(2)}}</div></div>
  <div class=""summary-card""><div class=""label"">Total Import</div><div class=""value"">${{summary.totalImportKwh.toFixed(1)}} kWh</div></div>
  <div class=""summary-card""><div class=""label"">Total Export</div><div class=""value"">${{summary.totalExportKwh.toFixed(1)}} kWh</div></div>
  <div class=""summary-card""><div class=""label"">Battery</div><div class=""value"">${{summary.batteryKwh}} kWh</div></div>
  <div class=""summary-card""><div class=""label"">Solar</div><div class=""value"">${{summary.solarKw}} kW</div></div>
  ${{summary.aborted ? '<div class=""summary-card""><div class=""label"">Status</div><div class=""value loss"">ABORTED</div></div>' : ''}}
`;

// Populate day picker
const picker = document.getElementById('dayPicker');
dayList.forEach(d => {{
  const opt = document.createElement('option');
  opt.value = d;
  opt.textContent = d;
  picker.appendChild(opt);
}});

let powerChart, batteryChart, priceChart;

function changeDay(delta) {{
  const idx = dayList.indexOf(picker.value);
  const newIdx = Math.max(0, Math.min(dayList.length - 1, idx + delta));
  picker.value = dayList[newIdx];
  renderDay(dayList[newIdx]);
}}

function renderDay(date) {{
  const data = dayMap[date];
  if (!data) return;

  const labels = data.map(d => d.ts.substring(11, 16));
  const intervalMinutes = 5;
  const intervalHours = intervalMinutes / 60;

  // Day summary stats
  const totalSolar = data.reduce((s, d) => s + d.solar, 0);
  const totalConsumption = data.reduce((s, d) => s + d.consumption, 0);
  const totalImport = data.filter(d => d.gridExchange > 0).reduce((s, d) => s + d.gridExchange, 0);
  const totalExport = data.filter(d => d.gridExchange < 0).reduce((s, d) => s + Math.abs(d.gridExchange), 0);
  const dayCost = data.reduce((s, d) => s + d.cost, 0);
  const dayPL = -dayCost;
  const batteryStart = data[0].battery;
  const batteryEnd = data[data.length - 1].battery;

  document.getElementById('daySummary').innerHTML = `
    <div class=""stat""><div class=""label"">Solar Generation</div><div class=""value"">${{totalSolar.toFixed(2)}} kWh</div></div>
    <div class=""stat""><div class=""label"">Consumption</div><div class=""value"">${{totalConsumption.toFixed(2)}} kWh</div></div>
    <div class=""stat""><div class=""label"">Grid Import</div><div class=""value"">${{totalImport.toFixed(2)}} kWh</div></div>
    <div class=""stat""><div class=""label"">Grid Export</div><div class=""value"">${{totalExport.toFixed(2)}} kWh</div></div>
    <div class=""stat""><div class=""label"">Day P&amp;L</div><div class=""value ${{plClass(dayPL)}}"">${{plSign(dayPL)}}$${{dayPL.toFixed(2)}}</div></div>
    <div class=""stat""><div class=""label"">Battery</div><div class=""value"">${{batteryStart.toFixed(1)}}% → ${{batteryEnd.toFixed(1)}}%</div></div>
  `;

  // Destroy existing charts
  if (powerChart) powerChart.destroy();
  if (batteryChart) batteryChart.destroy();
  if (priceChart) priceChart.destroy();

  const chartDefaults = {{
    responsive: true,
    maintainAspectRatio: false,
    animation: false,
    interaction: {{ mode: 'index', intersect: false }},
    plugins: {{ legend: {{ labels: {{ color: '#ccc', font: {{ size: 11 }} }} }} }},
  }};

  // Power chart
  powerChart = new Chart(document.getElementById('powerChart'), {{
    type: 'line',
    data: {{
      labels,
      datasets: [
        {{ label: 'Solar (kW)', data: data.map(d => d.solarKw), borderColor: '#ffd600', backgroundColor: 'rgba(255,214,0,0.1)', fill: true, pointRadius: 0, borderWidth: 1.5, yAxisID: 'y' }},
        {{ label: 'Consumption (kW)', data: data.map(d => d.consumptionKw), borderColor: '#ff5252', backgroundColor: 'rgba(255,82,82,0.1)', fill: true, pointRadius: 0, borderWidth: 1.5, yAxisID: 'y' }},
        {{ label: 'Grid Exchange (kW)', data: data.map(d => d.gridExchange / intervalHours), borderColor: '#00d4ff', pointRadius: 0, borderWidth: 1.5, borderDash: [4, 2], yAxisID: 'y' }},
        {{ label: 'Battery Flow (kW)', data: data.map(d => d.batteryFlow / intervalHours), borderColor: '#00e676', pointRadius: 0, borderWidth: 1.5, borderDash: [2, 2], yAxisID: 'y' }},
        {{ label: 'Temperature (°C)', data: data.map(d => d.temp), borderColor: '#ff9800', pointRadius: 0, borderWidth: 1, borderDash: [6, 3], yAxisID: 'y1', hidden: !document.getElementById('showTemp').checked }},
      ]
    }},
    options: {{ ...chartDefaults, scales: {{
      x: {{ ticks: {{ color: '#888', maxTicksLimit: 24 }} }},
      y: {{ position: 'left', ticks: {{ color: '#888' }}, title: {{ display: true, text: 'kW', color: '#888' }} }},
      y1: {{ position: 'right', display: document.getElementById('showTemp').checked, grid: {{ drawOnChartArea: false }}, ticks: {{ color: '#888' }}, title: {{ display: true, text: '°C', color: '#888' }} }}
    }} }}
  }});

  // Battery chart
  batteryChart = new Chart(document.getElementById('batteryChart'), {{
    type: 'line',
    data: {{
      labels,
      datasets: [
        {{ label: 'Battery SoC (%)', data: data.map(d => d.battery), borderColor: '#00e676', backgroundColor: 'rgba(0,230,118,0.15)', fill: true, pointRadius: 0, borderWidth: 1.5 }},
      ]
    }},
    options: {{ ...chartDefaults, scales: {{
      x: {{ ticks: {{ color: '#888', maxTicksLimit: 24 }} }},
      y: {{ min: 0, max: 100, ticks: {{ color: '#888' }}, title: {{ display: true, text: '%', color: '#888' }} }}
    }} }}
  }});

  // Price + P/L chart (dual axis)
  priceChart = new Chart(document.getElementById('priceChart'), {{
    type: 'line',
    data: {{
      labels,
      datasets: [
        {{ label: 'Import Price ($/kWh)', data: data.map(d => d.importPrice), borderColor: '#ff9800', pointRadius: 0, borderWidth: 1.5, yAxisID: 'y' }},
        {{ label: 'Export Price ($/kWh)', data: data.map(d => d.exportPrice), borderColor: '#4caf50', pointRadius: 0, borderWidth: 1.5, yAxisID: 'y' }},
        {{ label: 'Interval P/L ($)', data: data.map(d => -d.cost), borderColor: '#e040fb', pointRadius: 0, borderWidth: 1, yAxisID: 'y1' }},
      ]
    }},
    options: {{ ...chartDefaults, scales: {{
      x: {{ ticks: {{ color: '#888', maxTicksLimit: 24 }} }},
      y: {{ position: 'left', ticks: {{ color: '#888' }}, title: {{ display: true, text: '$/kWh', color: '#888' }} }},
      y1: {{ position: 'right', grid: {{ drawOnChartArea: false }}, ticks: {{ color: '#888' }}, title: {{ display: true, text: '$', color: '#888' }} }}
    }} }}
  }});

  // Data table
  let tableHtml = '<table><thead><tr><th>Time</th><th>Solar kWh</th><th>Usage kWh</th><th>Battery %</th><th>Battery kWh</th><th>Grid kWh</th><th>Import $/kWh</th><th>Export $/kWh</th><th>P/L $</th></tr></thead><tbody>';
  data.forEach(d => {{
    const pl = -d.cost;
    const plCls = pl >= 0 ? 'profit' : 'loss';
    tableHtml += `<tr><td>${{d.ts.substring(11, 16)}}</td><td>${{d.solar.toFixed(4)}}</td><td>${{d.consumption.toFixed(4)}}</td><td>${{d.battery.toFixed(1)}}</td><td>${{d.batteryFlow.toFixed(4)}}</td><td>${{d.gridExchange.toFixed(4)}}</td><td>${{d.importPrice.toFixed(4)}}</td><td>${{d.exportPrice.toFixed(4)}}</td><td class=""${{plCls}}"">${{pl.toFixed(4)}}</td></tr>`;
  }});
  tableHtml += '</tbody></table>';
  document.getElementById('dataTable').innerHTML = tableHtml;
}}

function toggleTemp() {{
  if (!powerChart) return;
  const show = document.getElementById('showTemp').checked;
  const tempIdx = powerChart.data.datasets.length - 1;
  powerChart.setDatasetVisibility(tempIdx, show);
  powerChart.options.scales.y1.display = show;
  powerChart.update();
}}

// Render first day
if (dayList.length > 0) {{
  if (typeof Chart !== 'undefined') {{
    renderDay(dayList[0]);
  }} else {{
    window.addEventListener('load', () => renderDay(dayList[0]));
  }}
}}
</script>
</body>
</html>";
    }
}
