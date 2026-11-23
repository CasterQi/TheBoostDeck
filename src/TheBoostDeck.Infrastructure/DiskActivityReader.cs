using System.Runtime.InteropServices;

namespace TheBoostDeck.Infrastructure;

/// <summary>
/// Reads disk throughput from the Windows "PhysicalDisk" performance counters.
/// LibreHardwareMonitor exposes the same rates, but its storage update also
/// queries SMART, which can block for tens of seconds on sleeping HDDs or slow
/// NVMe firmware. PDH gives the rates directly in well under a millisecond, so
/// the fast telemetry loop never waits on a drive.
/// </summary>
internal sealed class DiskActivityReader
{
    private const uint PdhFmtDouble = 0x00000200;
    private const uint PdhCStatusValidData = 0;
    private const string ReadCounterPath = @"\PhysicalDisk(_Total)\Disk Read Bytes/sec";
    private const string WriteCounterPath = @"\PhysicalDisk(_Total)\Disk Write Bytes/sec";

    private static readonly object Sync = new();
    private static nint _query;
    private static nint _readCounter;
    private static nint _writeCounter;
    private static bool _initialized;
    private static bool _available;

    public static bool TryRead(out double readBytesPerSecond, out double writeBytesPerSecond)
    {
        readBytesPerSecond = 0;
        writeBytesPerSecond = 0;
        lock (Sync)
        {
            if (!_initialized)
                Initialize();
            if (!_available)
                return false;
            if (PdhCollectQueryData(_query) != 0)
                return false;
            if (!TryFormat(_readCounter, out var read) || !TryFormat(_writeCounter, out var write))
                return false;

            readBytesPerSecond = read;
            writeBytesPerSecond = write;
            return true;
        }
    }

    private static bool TryFormat(nint counter, out double value)
    {
        value = 0;
        if (PdhGetFormattedCounterValue(counter, PdhFmtDouble, out _, out var sample) != 0)
            return false;
        // The very first sample after opening the query has no rate yet.
        if (sample.CStatus != PdhCStatusValidData)
            return false;
        if (double.IsNaN(sample.DoubleValue) || sample.DoubleValue < 0)
            return false;

        value = sample.DoubleValue;
        return true;
    }

    private static void Initialize()
    {
        _initialized = true;
        if (PdhOpenQueryW(null, 0, out _query) != 0)
            return;
        if (PdhAddEnglishCounterW(_query, ReadCounterPath, 0, out _readCounter) != 0)
            return;
        if (PdhAddEnglishCounterW(_query, WriteCounterPath, 0, out _writeCounter) != 0)
            return;

        _available = true;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PdhFmtCounterValue
    {
        public uint CStatus;
        public double DoubleValue;
    }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhOpenQueryW(string? dataSource, nint userData, out nint query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhAddEnglishCounterW(nint query, string fullCounterPath, nint userData, out nint counter);

    [DllImport("pdh.dll")]
    private static extern uint PdhCollectQueryData(nint query);

    [DllImport("pdh.dll")]
    private static extern uint PdhGetFormattedCounterValue(nint counter, uint format, out uint counterType, out PdhFmtCounterValue value);
}
