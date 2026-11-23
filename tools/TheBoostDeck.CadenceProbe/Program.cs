using System.Diagnostics;
using TheBoostDeck.Core;
using TheBoostDeck.Infrastructure;

// Verifies the real telemetry pipeline cadence: 30 snapshots at 1 s interval.
// Prints the gap between snapshots plus disk read/write rates and their source.
var seconds = args.Length > 0 && int.TryParse(args[0], out var s) ? s : 30;

using var collector = new LhmTelemetryCollector();
await using var service = new TelemetryService(collector, TimeSpan.FromSeconds(1));

var watch = Stopwatch.StartNew();
var last = TimeSpan.Zero;
var count = 0;
var maxGap = 0d;

service.SnapshotAvailable += (_, snapshot) =>
{
    var now = watch.Elapsed;
    var gap = (now - last).TotalMilliseconds;
    last = now;
    count++;
    if (count > 1)
        maxGap = Math.Max(maxGap, gap);

    var read = snapshot.Storage.ReadRate;
    var write = snapshot.Storage.WriteRate;
    Console.WriteLine(
        $"#{count,2} gap {gap,7:F0} ms | disk R {Format(read.Value)} W {Format(write.Value)} MB/s [{read.Source}] | cpu {snapshot.Cpu.Usage.Value:F1}%");
};

service.CollectionFailed += (_, ex) => Console.WriteLine($"FAILED: {ex.Message}");
service.Start();
await Task.Delay(TimeSpan.FromSeconds(seconds));

Console.WriteLine();
Console.WriteLine($"snapshots: {count} in {seconds}s; max gap {maxGap:F0} ms");

static string Format(double? bytesPerSecond) =>
    bytesPerSecond.HasValue ? (bytesPerSecond.Value / 1048576d).ToString("F2") : "n/a";
