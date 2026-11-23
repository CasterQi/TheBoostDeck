using System.Diagnostics;
using LibreHardwareMonitor.Hardware;

// Measures how long each hardware.Update() takes, tick by tick, to find which
// device stalls the telemetry loop. Usage: TimingProbe [ticks] [intervalMs]
var ticks = args.Length > 0 && int.TryParse(args[0], out var t) ? t : 40;
var intervalMs = args.Length > 1 && int.TryParse(args[1], out var i) ? i : 1000;

var computer = new Computer
{
    IsCpuEnabled = true,
    IsGpuEnabled = true,
    IsMemoryEnabled = true,
    IsMotherboardEnabled = true,
    IsStorageEnabled = true,
    IsNetworkEnabled = true,
    IsControllerEnabled = true
};
computer.Open();

var stats = new Dictionary<string, List<double>>();
var slowEvents = new List<string>();
var tickWatch = new Stopwatch();
var hwWatch = new Stopwatch();

try
{
    for (var tick = 0; tick < ticks; tick++)
    {
        tickWatch.Restart();
        foreach (var hardware in computer.Hardware)
            UpdateTimed(hardware, tick);

        tickWatch.Stop();
        var total = tickWatch.Elapsed.TotalMilliseconds;
        Console.WriteLine($"tick {tick,3}: total {total,8:F1} ms");
        if (total > intervalMs * 0.8)
            slowEvents.Add($"tick {tick}: WHOLE TICK {total:F0} ms");

        var delay = intervalMs - (int)total;
        if (delay > 0)
            Thread.Sleep(delay);
    }
}
finally
{
    computer.Close();
}

Console.WriteLine();
Console.WriteLine("=== per-hardware summary (ms) ===");
foreach (var (key, values) in stats.OrderByDescending(kv => kv.Value.Max()))
    Console.WriteLine($"{key,-55} avg {values.Average(),8:F1}  max {values.Max(),8:F1}  p95 {Percentile(values, 0.95),8:F1}");

Console.WriteLine();
Console.WriteLine("=== slow events (>200 ms) ===");
foreach (var line in slowEvents)
    Console.WriteLine(line);

void UpdateTimed(IHardware hardware, int tick)
{
    hwWatch.Restart();
    hardware.Update();
    hwWatch.Stop();
    var ms = hwWatch.Elapsed.TotalMilliseconds;
    var key = $"{hardware.HardwareType} / {hardware.Name}";
    if (!stats.TryGetValue(key, out var list))
        stats[key] = list = new List<double>();
    list.Add(ms);
    if (ms > 200)
        slowEvents.Add($"tick {tick}: {key} took {ms:F0} ms");

    foreach (var sub in hardware.SubHardware)
        UpdateTimed(sub, tick);
}

static double Percentile(List<double> values, double p)
{
    var sorted = values.OrderBy(v => v).ToArray();
    var index = (int)Math.Ceiling(p * sorted.Length) - 1;
    return sorted[Math.Clamp(index, 0, sorted.Length - 1)];
}
