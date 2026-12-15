using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Awam.Core;

public readonly record struct HistorySample(long TimestampMs, float Cpu, float Memory, float Disk, float Net, float Gpu, float NetRecv = 0, float NetSend = 0);

public enum HistoryMetric
{
    Cpu,
    Memory,
    Disk,
    Net,
    Gpu,
}

/// <summary>One query result for a history chart. Arrays are bucket-aligned; NaN means "no sample for this bucket".</summary>
public sealed class HistoryFrame
{
    public static readonly HistoryFrame Empty = new()
    {
        Cpu = [], Memory = [], Disk = [], Net = [], Gpu = [], NetRecv = [], NetSend = [],
        BucketCount = 0, StartMs = 0, EndMs = 0, BucketMs = 0, SamplesInRange = 0,
    };

    public float[] Cpu { get; init; } = [];
    public float[] Memory { get; init; } = [];
    public float[] Disk { get; init; } = [];
    public float[] Net { get; init; } = [];
    public float[] Gpu { get; init; } = [];
    public float[] NetRecv { get; init; } = [];
    public float[] NetSend { get; init; } = [];
    public int BucketCount { get; init; }
    public long StartMs { get; init; }
    public long EndMs { get; init; }
    public double BucketMs { get; init; }
    public int SamplesInRange { get; init; }

    public float[] For(HistoryMetric metric) => metric switch
    {
        HistoryMetric.Cpu => Cpu,
        HistoryMetric.Memory => Memory,
        HistoryMetric.Disk => Disk,
        HistoryMetric.Net => Net,
        _ => Gpu,
    };

    public float Max(HistoryMetric metric)
    {
        var data = For(metric);
        float max = 0f;
        for (int i = 0; i < data.Length; i++)
        {
            float v = data[i];
            if (!float.IsNaN(v) && v > max) max = v;
        }
        return max;
    }
}

public readonly record struct TopProcessEntry(int Pid, float CpuPercent, float MemoryPercent, string Name);

public sealed class TopProcessSet
{
    public TopProcessSet(long timestampMs, TopProcessEntry[] entries)
    {
        TimestampMs = timestampMs;
        Entries = entries;
    }

    public long TimestampMs { get; }
    public TopProcessEntry[] Entries { get; }
}

/// <summary>
/// Fixed-capacity, chunked ring buffer for long history. Chunks are allocated lazily, so an idle app only pays for the
/// samples it has actually collected. At the default 1 s cadence, 2,592,000 samples cover 30 days (~83 MB fully grown).
/// </summary>
public sealed class HistoryStore
{
    public const int ChunkSize = 4096;
    public const int DefaultCapacity = 30 * 24 * 60 * 60;
    public const int DefaultTopCapacity = 17280; // ~4.8 h at 1 Hz

    readonly HistorySample[][] _chunks;
    readonly int _capacity;
    readonly object _gate = new();
    long _total;
    int _count;

    readonly TopProcessSet?[] _top;
    readonly int _topCapacity;
    int _topCount;
    int _topHead;

    public HistoryStore(int capacity = DefaultCapacity, int topCapacity = DefaultTopCapacity)
    {
        if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity));
        _capacity = capacity;
        _chunks = new HistorySample[ChunkCapacityCount(capacity)][];
        _topCapacity = Math.Max(1, topCapacity);
        _top = new TopProcessSet?[_topCapacity];
    }

    public int Capacity => _capacity;
    public int TopCapacity => _topCapacity;
    public long Version { get; private set; }

    public int Count
    {
        get { lock (_gate) return _count; }
    }

    public long TotalAppended
    {
        get { lock (_gate) return _total; }
    }

    public bool IsEmpty => Count == 0;

    /// <summary>Returns the timestamps of the oldest and newest retained samples. False when the buffer is empty.</summary>
    public bool TryGetTimeRange(out long oldestTimestampMs, out long newestTimestampMs)
    {
        lock (_gate)
        {
            if (_count == 0)
            {
                oldestTimestampMs = newestTimestampMs = 0;
                return false;
            }
            oldestTimestampMs = GetAt(_total - _count).TimestampMs;
            newestTimestampMs = GetAt(_total - 1).TimestampMs;
            return true;
        }
    }

    public long EstimatedBytes
    {
        get
        {
            lock (_gate)
            {
                int allocated = 0;
                for (int i = 0; i < _chunks.Length; i++)
                    if (_chunks[i] is not null) allocated++;
                return (long)allocated * ChunkSize * Unsafe.SizeOf<HistorySample>() + (long)_topCapacity * IntPtr.Size + 4096;
            }
        }
    }

    static int ChunkCapacityCount(int capacity) => (capacity + ChunkSize - 1) / ChunkSize;

    public void Append(in HistorySample sample)
    {
        lock (_gate)
        {
            AppendCore(sample);
            Version++;
        }
    }

    public void AppendMany(ReadOnlySpan<HistorySample> samples)
    {
        lock (_gate)
        {
            for (int i = 0; i < samples.Length; i++)
                AppendCore(samples[i]);
            if (samples.Length > 0) Version++;
        }
    }

    void AppendCore(in HistorySample sample)
    {
        long slot = _total % _capacity;
        int chunkIndex = (int)(slot / ChunkSize);
        var chunk = _chunks[chunkIndex];
        if (chunk is null)
        {
            chunk = new HistorySample[ChunkSize];
            _chunks[chunkIndex] = chunk;
        }
        chunk[(int)(slot % ChunkSize)] = sample;
        _total++;
        if (_count < _capacity) _count++;
    }

    public void Clear()
    {
        lock (_gate)
        {
            Array.Clear(_chunks);
            _total = 0;
            _count = 0;
            Array.Clear(_top);
            _topCount = 0;
            _topHead = 0;
            Version++;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    HistorySample GetAt(long absoluteIndex)
    {
        // Absolute indexes are in [total - count, total). Append counter i always lands in slot i % capacity.
        long slot = absoluteIndex % _capacity;
        var chunk = _chunks[(int)(slot / ChunkSize)];
        return chunk![(int)(slot % ChunkSize)];
    }

    /// <summary>Copies retained samples in chronological order (used by persistence, tests, and diagnostics).</summary>
    public HistorySample[] ToArray()
    {
        lock (_gate)
        {
            var result = new HistorySample[_count];
            long start = _total - _count;
            for (int i = 0; i < _count; i++)
                result[i] = GetAt(start + i);
            return result;
        }
    }

    public void AppendTop(TopProcessSet set)
    {
        lock (_gate)
        {
            _top[_topHead] = set;
            _topHead = (_topHead + 1) % _topCapacity;
            if (_topCount < _topCapacity) _topCount++;
        }
    }

    public TopProcessSet? FindNearestTopProcesses(long timestampMs, long toleranceMs)
    {
        lock (_gate)
        {
            if (_topCount == 0) return null;
            TopProcessSet? best = null;
            long bestDelta = long.MaxValue;
            // Ring size is bounded (17,280 entries by default); a linear scan over the window is ~microseconds.
            for (int i = 0; i < _topCount; i++)
            {
                int idx = (_topHead - 1 - i + _topCapacity * 2) % _topCapacity;
                var item = _top[idx];
                if (item is null) continue;
                long delta = Math.Abs(item.TimestampMs - timestampMs);
                if (delta < bestDelta)
                {
                    bestDelta = delta;
                    best = item;
                    if (item.TimestampMs < timestampMs - toleranceMs) break;
                }
                if (item.TimestampMs < timestampMs - toleranceMs && best is not null) break;
            }
            return bestDelta <= toleranceMs ? best : null;
        }
    }

    /// <summary>
    /// Downsamples the requested trailing window into <paramref name="buckets"/> aligned buckets. The query uses binary
    /// search to skip samples older than the window, then single-passes the retained range.
    /// </summary>
    public HistoryFrame Query(TimeSpan window, int buckets)
    {
        if (buckets < 1) buckets = 1;
        lock (_gate)
        {
            if (_count == 0)
                return EmptyFrame(buckets, 0, 0, 0);

            long newestTs = GetAt(_total - 1).TimestampMs;
            long windowMs = Math.Max(1, (long)window.TotalMilliseconds);
            long startMs = newestTs - windowMs;
            double bucketMs = (double)windowMs / buckets;

            var cpu = new float[buckets];
            var mem = new float[buckets];
            var disk = new float[buckets];
            var net = new float[buckets];
            var gpu = new float[buckets];
            var netRecv = new float[buckets];
            var netSend = new float[buckets];
            Array.Fill(cpu, float.NaN);
            Array.Fill(mem, float.NaN);
            Array.Fill(disk, float.NaN);
            Array.Fill(net, float.NaN);
            Array.Fill(gpu, float.NaN);
            Array.Fill(netRecv, float.NaN);
            Array.Fill(netSend, float.NaN);
            var sumsCpu = new float[buckets];
            var sumsMem = new float[buckets];
            var sumsDisk = new float[buckets];
            var sumsNet = new float[buckets];
            var sumsGpu = new float[buckets];
            var sumsRecv = new float[buckets];
            var sumsSend = new float[buckets];
            var counts = new int[buckets];

            long firstAbsolute = _total - _count;
            long lo = LowerBound(firstAbsolute, _total, startMs + 1);
            int samplesInRange = 0;
            for (long i = lo; i < _total; i++)
            {
                var s = GetAt(i);
                if (s.TimestampMs > newestTs) break;
                int b = (int)((s.TimestampMs - startMs) / bucketMs);
                if (b < 0) b = 0;
                else if (b >= buckets) b = buckets - 1;
                sumsCpu[b] += s.Cpu;
                sumsMem[b] += s.Memory;
                sumsDisk[b] += s.Disk;
                sumsNet[b] += s.Net;
                sumsGpu[b] += s.Gpu;
                sumsRecv[b] += s.NetRecv;
                sumsSend[b] += s.NetSend;
                counts[b]++;
                samplesInRange++;
            }

            // Carry the previous bucket across sparse gaps so a 5 s sampling interval still produces continuous
            // curves in a 1 s-resolution chart. Leading buckets before the first sample stay NaN.
            float pc = float.NaN, pm = float.NaN, pd = float.NaN, pn = float.NaN, pg = float.NaN, pr = float.NaN, ps = float.NaN;
            bool started = false;
            for (int b = 0; b < buckets; b++)
            {
                int c = counts[b];
                if (c > 0)
                {
                    float inv = 1f / c;
                    pc = sumsCpu[b] * inv;
                    pm = sumsMem[b] * inv;
                    pd = sumsDisk[b] * inv;
                    pn = sumsNet[b] * inv;
                    pg = sumsGpu[b] * inv;
                    pr = sumsRecv[b] * inv;
                    ps = sumsSend[b] * inv;
                    started = true;
                }
                if (!started) continue;
                cpu[b] = pc;
                mem[b] = pm;
                disk[b] = pd;
                net[b] = pn;
                gpu[b] = pg;
                netRecv[b] = pr;
                netSend[b] = ps;
            }

            return new HistoryFrame
            {
                Cpu = cpu, Memory = mem, Disk = disk, Net = net, Gpu = gpu, NetRecv = netRecv, NetSend = netSend,
                BucketCount = buckets,
                StartMs = startMs,
                EndMs = newestTs,
                BucketMs = bucketMs,
                SamplesInRange = samplesInRange,
            };
        }
    }

    static HistoryFrame EmptyFrame(int buckets, long start, long end, double bucketMs)
    {
        var cpu = new float[buckets]; Array.Fill(cpu, float.NaN);
        var mem = new float[buckets]; Array.Fill(mem, float.NaN);
        var disk = new float[buckets]; Array.Fill(disk, float.NaN);
        var net = new float[buckets]; Array.Fill(net, float.NaN);
        var gpu = new float[buckets]; Array.Fill(gpu, float.NaN);
        var netRecv = new float[buckets]; Array.Fill(netRecv, float.NaN);
        var netSend = new float[buckets]; Array.Fill(netSend, float.NaN);
        return new HistoryFrame
        {
            Cpu = cpu, Memory = mem, Disk = disk, Net = net, Gpu = gpu, NetRecv = netRecv, NetSend = netSend,
            BucketCount = buckets, StartMs = start, EndMs = end, BucketMs = bucketMs, SamplesInRange = 0,
        };
    }

    long LowerBound(long lo, long hi, long timestampMs)
    {
        while (lo < hi)
        {
            long mid = lo + ((hi - lo) >> 1);
            if (GetAt(mid).TimestampMs < timestampMs) lo = mid + 1;
            else hi = mid;
        }
        return lo;
    }
}
