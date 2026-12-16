using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace Awam.Core;

/// <summary>
/// Live Linux sampler backed by procfs: /proc/stat (total + per-core CPU), /proc/meminfo, /proc/diskstats,
/// /proc/net/dev and /proc/&lt;pid&gt;/{stat,status,io,exe}. Pure managed code, no native dependency.
/// </summary>
public sealed class LinuxSystemSampler : IMonitorSampler
{
    const double TicksPerSecond = 100.0; // USER_HZ on Linux

    readonly record struct ProcTick(long Start, long Ticks, long Read, long Write);

    Dictionary<int, ProcTick> _previous = new(512);
    Dictionary<int, ProcTick> _next = new(512);

    long[] _lastCoreTotal = [];
    long[] _lastCoreIdle = [];
    long _lastTotal;
    long _lastIdle;
    long _lastTime;
    long _lastDiskRead;
    long _lastDiskWrite;
    long _lastDiskIoTicks;
    long _lastNetRx;
    long _lastNetTx;
    long _btimeSeconds;
    long _seq;
    readonly long _clockTicksPerSecond;

    public LinuxSystemSampler()
    {
        Hardware = CollectHardware();
        _clockTicksPerSecond = 100;
        _btimeSeconds = ReadBtime();
        // Prime the counters so the first published snapshot already carries a real rate.
        try { Sample(DateTimeOffset.Now); } catch { /* /proc unavailable */ }
    }

    public string Name => "Linux /proc";
    public bool IsDemo => false;
    public HardwareInfo Hardware { get; }

    [DllImport("libc")] static extern uint geteuid();

    static long ReadBtime()
    {
        try
        {
            foreach (string line in File.ReadLines("/proc/stat"))
            {
                if (line.StartsWith("btime ", StringComparison.Ordinal) && long.TryParse(line.AsSpan(6).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long value))
                    return value;
            }
        }
        catch { }
        return DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    }

    internal static HardwareInfo CollectHardware()
    {
        string cpuName = "Unknown CPU";
        int physical = Environment.ProcessorCount;
        long baseMHz = 0;
        var cores = new HashSet<(string, string)>();
        try
        {
            int processor = -1;
            string physicalId = "", coreId = "";
            foreach (string line in File.ReadLines("/proc/cpuinfo"))
            {
                if (line.StartsWith("processor", StringComparison.Ordinal) && line.Contains(':'))
                {
                    if (processor >= 0 && physicalId.Length > 0 && coreId.Length > 0) cores.Add((physicalId, coreId));
                    processor++;
                    physicalId = ""; coreId = "";
                }
                else if (line.StartsWith("model name", StringComparison.Ordinal) && cpuName == "Unknown CPU")
                {
                    int colon = line.IndexOf(':');
                    if (colon > 0) cpuName = line[(colon + 1)..].Trim();
                }
                else if (line.StartsWith("physical id", StringComparison.Ordinal))
                {
                    int colon = line.IndexOf(':');
                    if (colon > 0) physicalId = line[(colon + 1)..].Trim();
                }
                else if (line.StartsWith("core id", StringComparison.Ordinal))
                {
                    int colon = line.IndexOf(':');
                    if (colon > 0) coreId = line[(colon + 1)..].Trim();
                }
                else if (line.StartsWith("cpu MHz", StringComparison.Ordinal) && baseMHz == 0)
                {
                    int colon = line.IndexOf(':');
                    if (colon > 0 && double.TryParse(line[(colon + 1)..].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double mhz))
                        baseMHz = (long)Math.Round(mhz);
                }
            }
            if (processor >= 0 && physicalId.Length > 0 && coreId.Length > 0) cores.Add((physicalId, coreId));
        }
        catch { }
        if (cores.Count > 0) physical = cores.Count;

        string osName = "Linux", osVersion = "";
        try
        {
            osVersion = File.ReadAllText("/proc/sys/kernel/osrelease").Trim();
            foreach (string line in File.ReadLines("/etc/os-release"))
            {
                if (line.StartsWith("PRETTY_NAME=", StringComparison.Ordinal))
                {
                    string pretty = line[12..].Trim().Trim('"');
                    if (pretty.Length > 0) { osName = pretty; break; }
                }
            }
        }
        catch { }

        long memoryTotal = 0;
        try
        {
            foreach (string line in File.ReadLines("/proc/meminfo"))
            {
                if (line.StartsWith("MemTotal:", StringComparison.Ordinal) && TryParseKb(line, out long kb)) { memoryTotal = kb; break; }
            }
        }
        catch { }

        var adapters = new List<NetworkAdapterInfo>();
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                var addresses = new List<string>();
                try
                {
                    foreach (var a in nic.GetIPProperties().UnicastAddresses) addresses.Add(a.Address.ToString());
                }
                catch { }
                adapters.Add(new NetworkAdapterInfo(nic.Name, nic.Description, 0, string.Join(", ", addresses)));
            }
        }
        catch { }

        var disks = new List<DiskHardwareInfo>();
        try
        {
            foreach (var drive in DriveInfo.GetDrives())
            {
                if (!drive.IsReady) continue;
                string label = "";
                try { label = drive.VolumeLabel; } catch { }
                string format = "";
                try { format = drive.DriveFormat; } catch { }
                long size = 0;
                try { size = drive.TotalSize; } catch { }
                disks.Add(new DiskHardwareInfo(drive.Name.TrimEnd('/'), label, format, size, drive.Name));
            }
        }
        catch { }

        bool admin = false;
        try { admin = geteuid() == 0; } catch { }

        return new HardwareInfo
        {
            OsName = osName, OsVersion = osVersion,
            Architecture = RuntimeInformation.OSArchitecture.ToString(),
            CpuName = cpuName, CpuBaseMHz = baseMHz, PhysicalCores = physical, LogicalCores = Environment.ProcessorCount,
            MemoryTotalBytes = memoryTotal, MemoryType = "RAM", MachineName = Environment.MachineName, UserName = Environment.UserName,
            IsAdministrator = admin, GpuName = "—", Disks = disks.ToArray(), Adapters = adapters.ToArray(),
        };
    }

    static bool TryParseKb(string line, out long bytes)
    {
        bytes = 0;
        int colon = line.IndexOf(':');
        if (colon < 0) return false;
        var span = line.AsSpan(colon + 1).Trim();
        int space = span.IndexOf(' ');
        if (space > 0) span = span[..space];
        if (!long.TryParse(span, NumberStyles.Integer, CultureInfo.InvariantCulture, out long kb)) return false;
        bytes = kb * 1024;
        return true;
    }

    static long ParseLong(ReadOnlySpan<char> span) =>
        long.TryParse(span, NumberStyles.Integer, CultureInfo.InvariantCulture, out long v) ? v : 0;

    float[] ReadCpu(out double average, out long deltaTotal)
    {
        // /proc/stat: cpu  user nice system idle iowait irq softirq steal guest guest_nice
        //             cpuN ...
        var coreTotal = new List<long>(Environment.ProcessorCount);
        var coreIdle = new List<long>(Environment.ProcessorCount);
        long total = 0, idle = 0;
        try
        {
            foreach (string line in File.ReadLines("/proc/stat"))
            {
                if (!line.StartsWith("cpu", StringComparison.Ordinal)) continue;
                bool isTotal = line.Length > 3 && line[3] == ' ';
                var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 5) continue;
                long sum = 0;
                for (int i = 1; i < parts.Length && i <= 8; i++) sum += ParseLong(parts[i]);
                long idlePart = ParseLong(parts[4]);
                if (parts.Length > 5) idlePart += ParseLong(parts[5]); // iowait
                if (isTotal) { total = sum; idle = idlePart; }
                else { coreTotal.Add(sum); coreIdle.Add(idlePart); }
            }
        }
        catch { }

        if (total <= 0 || _lastTotal == 0)
        {
            _lastTotal = total;
            _lastIdle = idle;
            _lastCoreTotal = coreTotal.ToArray();
            _lastCoreIdle = coreIdle.ToArray();
            average = 0;
            deltaTotal = 0;
            return new float[coreTotal.Count];
        }

        deltaTotal = total - _lastTotal;
        long deltaIdle = idle - _lastIdle;
        _lastTotal = total;
        _lastIdle = idle;
        average = deltaTotal > 0 ? Math.Clamp(100d * (deltaTotal - deltaIdle) / deltaTotal, 0, 100) : 0;

        int cores = coreTotal.Count;
        var result = new float[cores];
        if (cores == _lastCoreTotal.Length)
        {
            for (int i = 0; i < cores; i++)
            {
                long dTotal = coreTotal[i] - _lastCoreTotal[i];
                long dIdle = coreIdle[i] - _lastCoreIdle[i];
                result[i] = dTotal > 0 ? (float)Math.Clamp(100d * (dTotal - dIdle) / dTotal, 0, 100) : 0f;
            }
        }
        _lastCoreTotal = coreTotal.ToArray();
        _lastCoreIdle = coreIdle.ToArray();
        return result;
    }

    static void ReadMemory(out long total, out long available, out long cached, out long swapUsed, out long swapTotal)
    {
        total = available = cached = swapUsed = swapTotal = 0;
        long buffers = 0, swapFree = 0;
        try
        {
            foreach (string line in File.ReadLines("/proc/meminfo"))
            {
                if (line.StartsWith("MemTotal:", StringComparison.Ordinal)) TryParseKb(line, out total);
                else if (line.StartsWith("MemAvailable:", StringComparison.Ordinal)) TryParseKb(line, out available);
                else if (line.StartsWith("Buffers:", StringComparison.Ordinal)) TryParseKb(line, out buffers);
                else if (line.StartsWith("Cached:", StringComparison.Ordinal)) TryParseKb(line, out cached);
                else if (line.StartsWith("SwapTotal:", StringComparison.Ordinal)) TryParseKb(line, out swapTotal);
                else if (line.StartsWith("SwapFree:", StringComparison.Ordinal)) TryParseKb(line, out swapFree);
            }
        }
        catch { }
        cached += buffers;
        swapUsed = Math.Max(0, swapTotal - swapFree);
    }

    void ReadDisk(double rate, double elapsed, out double readPerSec, out double writePerSec, out double activePercent)
    {
        readPerSec = writePerSec = activePercent = 0;
        long readSectors = 0, writtenSectors = 0, ioTicks = 0;
        try
        {
            foreach (string line in File.ReadLines("/proc/diskstats"))
            {
                var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 14) continue;
                string name = parts[2];
                if (name.StartsWith("loop", StringComparison.Ordinal) || name.StartsWith("ram", StringComparison.Ordinal)) continue;
                if (!Directory.Exists("/sys/block/" + name)) continue;
                readSectors += ParseLong(parts[5]);
                writtenSectors += ParseLong(parts[9]);
                ioTicks += ParseLong(parts[12]);
            }
        }
        catch { }
        if (_lastDiskRead != 0 || elapsed > 0)
        {
            readPerSec = Math.Max(0, (readSectors - _lastDiskRead) * 512.0 * rate);
            writePerSec = Math.Max(0, (writtenSectors - _lastDiskWrite) * 512.0 * rate);
            if (elapsed > 0) activePercent = Math.Clamp((ioTicks - _lastDiskIoTicks) / (elapsed * 1000.0) * 100.0, 0, 100);
        }
        _lastDiskRead = readSectors;
        _lastDiskWrite = writtenSectors;
        _lastDiskIoTicks = ioTicks;
    }

    void ReadNetwork(ref double recvPerSec, ref double sendPerSec, double rate)
    {
        long rx = 0, tx = 0;
        try
        {
            foreach (string line in File.ReadLines("/proc/net/dev"))
            {
                int colon = line.IndexOf(':');
                if (colon <= 0) continue;
                string name = line[..colon].Trim();
                if (name == "lo") continue;
                var parts = line[(colon + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 9) continue;
                rx += ParseLong(parts[0]);
                tx += ParseLong(parts[8]);
            }
        }
        catch { return; }
        if (_lastNetRx != 0 || _lastNetTx != 0)
        {
            recvPerSec = Math.Max(0, (rx - _lastNetRx) * rate);
            sendPerSec = Math.Max(0, (tx - _lastNetTx) * rate);
        }
        _lastNetRx = rx;
        _lastNetTx = tx;
    }

    static int PriorityFromNice(long nice) => nice switch
    {
        <= -15 => 0x100,
        <= -1 => 0x8000,
        0 => 0x20,
        <= 10 => 0x4000,
        _ => 0x40,
    };

    public MonitorSnapshot Sample(DateTimeOffset timestamp)
    {
        long startTs = Stopwatch.GetTimestamp();
        double elapsed = _lastTime == 0 ? 0 : Stopwatch.GetElapsedTime(_lastTime, startTs).TotalSeconds;
        double rate = elapsed is > 0 and <= 30 ? 1 / elapsed : 0;
        float[] cores = ReadCpu(out double cpu, out long machineDelta);
        ReadMemory(out long memTotal, out long memAvailable, out long cached, out long swapUsed, out long swapTotal);
        long used = Math.Clamp(memTotal - memAvailable, 0, memTotal);
        ReadDisk(rate, elapsed, out double diskRead, out double diskWrite, out double diskActive);
        double netRecv = 0, netSend = 0;
        ReadNetwork(ref netRecv, ref netSend, rate);

        var processes = new List<ProcessInfo>(512);
        int totalThreads = 0;
        long btime = _btimeSeconds;
        _next.Clear();
        try
        {
            foreach (string dir in Directory.EnumerateDirectories("/proc"))
            {
                string leaf = Path.GetFileName(dir);
                if (!int.TryParse(leaf, NumberStyles.Integer, CultureInfo.InvariantCulture, out int pid)) continue;
                try
                {
                    string stat = File.ReadAllText(dir + "/stat");
                    int close = stat.LastIndexOf(')');
                    int open = stat.IndexOf('(');
                    if (close <= open || close + 2 >= stat.Length) continue;
                    string comm = stat[(open + 1)..close];
                    var fields = stat[(close + 2)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (fields.Length < 20) continue;
                    long ticks = ParseLong(fields[11]) + ParseLong(fields[12]); // utime + stime
                    long startTime = ParseLong(fields[19]);
                    long threads = ParseLong(fields[17]);
                    long nice = ParseLong(fields[16]);
                    int parentPid = (int)ParseLong(fields[1]);
                    int session = (int)ParseLong(fields[3]);

                    long rss = 0, swap = 0, rssAnon = 0;
                    try
                    {
                        foreach (string line in File.ReadLines(dir + "/status"))
                        {
                            if (line.StartsWith("VmRSS:", StringComparison.Ordinal)) TryParseKb(line, out rss);
                            else if (line.StartsWith("VmSwap:", StringComparison.Ordinal)) TryParseKb(line, out swap);
                            else if (line.StartsWith("RssAnon:", StringComparison.Ordinal)) TryParseKb(line, out rssAnon);
                        }
                    }
                    catch { }

                    long ioRead = 0, ioWrite = 0;
                    try
                    {
                        foreach (string line in File.ReadLines(dir + "/io"))
                        {
                            if (line.StartsWith("read_bytes:", StringComparison.Ordinal)) ioRead = ParseLong(line.AsSpan(11));
                            else if (line.StartsWith("write_bytes:", StringComparison.Ordinal)) ioWrite = ParseLong(line.AsSpan(12));
                        }
                    }
                    catch { }

                    bool same = _previous.TryGetValue(pid, out ProcTick old) && old.Start == startTime;
                    long tickDelta = same ? Math.Max(0, ticks - old.Ticks) : 0;
                    float percent = same && machineDelta > 0 ? (float)Math.Clamp(100.0 * tickDelta / machineDelta, 0, 100) : 0f;
                    double read = same ? Math.Max(0, ioRead - old.Read) * rate : 0;
                    double write = same ? Math.Max(0, ioWrite - old.Write) * rate : 0;
                    _next[pid] = new ProcTick(startTime, ticks, ioRead, ioWrite);

                    string name = comm.Length > 0 ? comm : "?";
                    try
                    {
                        var target = new FileInfo(dir + "/exe").ResolveLinkTarget(false);
                        if (target is not null)
                        {
                            string file = Path.GetFileName(target.FullName);
                            if (file.Length > 0) name = file;
                        }
                    }
                    catch { }
                    ProcessMetadata meta;
                    try { meta = ProcessCatalog.Get(name); }
                    catch { meta = new ProcessMetadata(name, name, "Linux", (name.GetHashCode(StringComparison.Ordinal) & int.MaxValue) % 8); }
                    long createdSec = btime + startTime / _clockTicksPerSecond;
                    long created100ns = DateTime.UnixEpoch.ToFileTimeUtc() + createdSec * TimeSpan.TicksPerSecond;
                    string cmdline;
                    try { cmdline = File.ReadAllText(dir + "/cmdline"); } catch { cmdline = ""; }
                    bool kernelThread = cmdline.Length == 0;
                    var category = pid <= 4 || kernelThread || name.StartsWith("kworker", StringComparison.Ordinal)
                        ? ProcessCategory.System
                        : ProcessCategory.Background;
                    long commit = rss + swap;
                    processes.Add(new ProcessInfo(
                        pid, parentPid, session, name, meta, category, percent,
                        rss, commit, read, write,
                        (int)threads, 0, PriorityFromNice(nice), created100ns, 0,
                        PrivateWorkingSetBytes: rssAnon > 0 ? rssAnon : rss));
                    totalThreads += (int)threads;
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                catch (ArgumentException) { }
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }

        (_previous, _next) = (_next, _previous);
        _lastTime = startTs;

        int count = processes.Count;
        var array = new ProcessInfo[count];
        for (int i = 0; i < count; i++) array[i] = processes[i];
        return new MonitorSnapshot
        {
            Timestamp = timestamp, Sequence = ++_seq, IsEmpty = count == 0,
            IsDemo = false,
            CpuPerCore = cores, CpuPercent = cpu, CpuFrequencyMHz = Hardware.CpuBaseMHz,
            MemoryTotalBytes = memTotal, MemoryUsedBytes = used,
            MemoryPercent = memTotal > 0 ? used * 100d / memTotal : 0,
            CommitUsedBytes = used + swapUsed, CommitLimitBytes = memTotal + swapTotal,
            SystemCacheBytes = cached,
            DiskReadBytesPerSec = diskRead,
            DiskWriteBytesPerSec = diskWrite,
            DiskActivePercent = diskActive,
            NetRecvBytesPerSec = netRecv, NetSendBytesPerSec = netSend,
            GpuAvailable = false, GpuPercent = 0,
            Processes = array, TotalProcesses = count, TotalThreads = totalThreads, TotalHandles = 0,
            SampleDurationMs = Stopwatch.GetElapsedTime(startTs).TotalMilliseconds,
        };
    }

    public void Dispose()
    {
        _previous.Clear();
        _next.Clear();
    }
}
