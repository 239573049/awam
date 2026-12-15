using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Awam.Core;

/// <summary>
/// PDH-backed telemetry with two primed queries:
/// <list type="bullet">
/// <item>core query — disk read/write/idle, network receive/send and cache bytes, refreshed every sample;</item>
/// <item>GPU query — wildcard GPU Engine(*)/GPU Adapter Memory(*) counters, refreshed on the caller's cadence
/// (the sampler uses every second heavy tick by default because enumerating 500+ engine instances is the most
/// expensive part of the PDH call).</item>
/// </list>
/// Instance names are parsed directly from native UTF-16 buffers without allocating strings. GPU Engine instances are
/// also aggregated by PID, yielding per-process GPU utilization alongside the device-wide value.
/// </summary>
internal sealed unsafe class PdhTelemetry : IDisposable
{
    const uint FmtDouble = 0x00000200;
    const uint MoreData = 0x800007D2;
    const int EngineTypeCount = 8; // 3D, Copy, VideoDecode, VideoEncode, VideoProcessing, Compute, LegacyOverlay, Other
    const int InstanceStride64 = 24;
    const int ValueOffset64 = 16;
    const int InstanceStride32 = 16;
    const int ValueOffset32 = 12;

    nint _coreQuery;
    nint _gpuQuery;
    nint _diskRead, _diskWrite, _diskIdle, _cacheBytes, _netRecv, _netSend;
    nint _gpuEngine, _gpuMemory;

    nint _gpuEngineBuffer, _gpuMemoryBuffer, _diskReadBuffer, _diskWriteBuffer, _diskIdleBuffer, _netRecvBuffer, _netSendBuffer, _cacheBuffer;
    uint _gpuEngineBufferSize, _gpuMemoryBufferSize, _diskReadBufferSize, _diskWriteBufferSize, _diskIdleBufferSize, _netRecvBufferSize, _netSendBufferSize, _cacheBufferSize;

    bool _hasDiskRead, _hasDiskWrite, _hasDiskIdle, _hasGpuEngine, _hasGpuMemory, _hasNetRecv, _hasNetSend, _hasCache;
    readonly double[] _engineTotals = new double[EngineTypeCount];
    readonly Dictionary<ulong, double> _pidEngineSums = new(512);
    readonly Dictionary<int, double> _gpuByProcess = new(128);

    public bool IsAvailable => _coreQuery != 0 || _gpuQuery != 0;
    public bool HasGpu => _gpuQuery != 0 && _hasGpuEngine;
    public bool HasDisk => _hasDiskRead || _hasDiskWrite;
    public bool HasNetwork => _hasNetRecv && _hasNetSend;

    public double GpuPercent { get; private set; }
    public long GpuDedicatedBytes { get; private set; }
    public double DiskReadBytesPerSec { get; private set; }
    public double DiskWriteBytesPerSec { get; private set; }
    public double DiskActivePercent { get; private set; }
    public double NetRecvBytesPerSec { get; private set; }
    public double NetSendBytesPerSec { get; private set; }
    public long SystemCacheBytes { get; private set; }
    public int GpuProcessCount => _gpuByProcess.Count;

    // Last-call timing breakdown for benchmarks and diagnostics (not used by the UI hot path).
    public double LastCoreCollectMs { get; private set; }
    public double LastCoreReadMs { get; private set; }
    public double LastGpuCollectMs { get; private set; }
    public double LastGpuReadMs { get; private set; }

    static double ElapsedMs(long from, long to) => (to - from) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;

    public PdhTelemetry()
    {
        if (Native.PdhOpenQueryW(null, 0, out _coreQuery) != 0 || _coreQuery == 0)
        {
            _coreQuery = 0;
            return;
        }
        _hasDiskRead = Add(_coreQuery, @"\PhysicalDisk(_Total)\Disk Read Bytes/sec", out _diskRead);
        _hasDiskWrite = Add(_coreQuery, @"\PhysicalDisk(_Total)\Disk Write Bytes/sec", out _diskWrite);
        _hasDiskIdle = Add(_coreQuery, @"\PhysicalDisk(_Total)\% Idle Time", out _diskIdle);
        _hasNetRecv = Add(_coreQuery, @"\Network Interface(*)\Bytes Received/sec", out _netRecv);
        _hasNetSend = Add(_coreQuery, @"\Network Interface(*)\Bytes Sent/sec", out _netSend);
        _hasCache = Add(_coreQuery, @"\Memory\Cache Bytes", out _cacheBytes);

        if (Native.PdhOpenQueryW(null, 1, out _gpuQuery) != 0) _gpuQuery = 0;
        if (_gpuQuery != 0)
        {
            _hasGpuEngine = Add(_gpuQuery, @"\GPU Engine(*)\Utilization Percentage", out _gpuEngine);
            _hasGpuMemory = Add(_gpuQuery, @"\GPU Adapter Memory(*)\Dedicated Usage", out _gpuMemory);
            if (!_hasGpuEngine && !_hasGpuMemory)
            {
                Native.PdhCloseQuery(_gpuQuery);
                _gpuQuery = 0;
            }
            else
            {
                _ = Native.PdhCollectQueryData(_gpuQuery); // prime GPU rate counters
            }
        }
        _ = Native.PdhCollectQueryData(_coreQuery); // prime core rate counters
    }

    static bool Add(nint query, string path, out nint counter)
    {
        counter = 0;
        return query != 0 && Native.PdhAddEnglishCounterW(query, path, 0, out counter) == 0 && counter != 0;
    }

    /// <summary>
    /// Collects one PDH frame. Core disk/network/cache counters run every call; pass <paramref name="includeGpu"/>
    /// false on light ticks to skip the expensive wildcard GPU query (previous GPU values are retained).
    /// </summary>
    public void Sample(bool includeGpu = true)
    {
        long coreStart = System.Diagnostics.Stopwatch.GetTimestamp();
        bool coreCollected = _coreQuery != 0 && Native.PdhCollectQueryData(_coreQuery) == 0;
        long afterCoreCollect = System.Diagnostics.Stopwatch.GetTimestamp();
        LastCoreCollectMs = ElapsedMs(coreStart, afterCoreCollect);
        if (coreCollected)
        {
            DiskReadBytesPerSec = _hasDiskRead ? Math.Max(0, SumArray(_diskRead, ref _diskReadBuffer, ref _diskReadBufferSize, excludeVirtual: false)) : 0;
            DiskWriteBytesPerSec = _hasDiskWrite ? Math.Max(0, SumArray(_diskWrite, ref _diskWriteBuffer, ref _diskWriteBufferSize, excludeVirtual: false)) : 0;
            DiskActivePercent = _hasDiskIdle ? Math.Clamp(100.0 - SumArray(_diskIdle, ref _diskIdleBuffer, ref _diskIdleBufferSize, excludeVirtual: false, maxPerInstance: 100), 0, 100) : 0;
            NetRecvBytesPerSec = _hasNetRecv ? Math.Max(0, SumArray(_netRecv, ref _netRecvBuffer, ref _netRecvBufferSize, excludeVirtual: true)) : 0;
            NetSendBytesPerSec = _hasNetSend ? Math.Max(0, SumArray(_netSend, ref _netSendBuffer, ref _netSendBufferSize, excludeVirtual: true)) : 0;
            SystemCacheBytes = _hasCache ? (long)Math.Max(0, SumArray(_cacheBytes, ref _cacheBuffer, ref _cacheBufferSize, excludeVirtual: false)) : 0;
            LastCoreReadMs = ElapsedMs(afterCoreCollect, System.Diagnostics.Stopwatch.GetTimestamp());
        }

        if (!includeGpu || _gpuQuery == 0) return;
        long gpuStart = System.Diagnostics.Stopwatch.GetTimestamp();
        bool gpuCollected = Native.PdhCollectQueryData(_gpuQuery) == 0;
        long afterGpuCollect = System.Diagnostics.Stopwatch.GetTimestamp();
        LastGpuCollectMs = ElapsedMs(gpuStart, afterGpuCollect);
        if (!gpuCollected) return;
        if (_hasGpuEngine) SampleGpuEngine();
        if (_hasGpuMemory) SampleGpuMemory();
        LastGpuReadMs = ElapsedMs(afterGpuCollect, System.Diagnostics.Stopwatch.GetTimestamp());
    }

    public double GetGpuPercentForProcess(int pid) =>
        _gpuByProcess.TryGetValue(pid, out double value) && double.IsFinite(value) ? Math.Clamp(value, 0, 100) : 0;

    double SumArray(nint counter, ref nint buffer, ref uint bufferSize, bool excludeVirtual, double maxPerInstance = 0)
    {
        if (!ReadArray(counter, ref buffer, ref bufferSize, out uint count, out nint data)) return 0;
        int stride = IntPtr.Size == 8 ? InstanceStride64 : InstanceStride32;
        int valueOffset = IntPtr.Size == 8 ? ValueOffset64 : ValueOffset32;
        double sum = 0;
        for (int i = 0; i < count; i++)
        {
            nint item = data + i * stride;
            double value = *(double*)(item + valueOffset);
            if (!double.IsFinite(value) || value <= 0) continue;
            if (excludeVirtual)
            {
                nint namePtr = *(nint*)item;
                if (namePtr != 0)
                {
                    var name = new ReadOnlySpan<char>((char*)namePtr, PtrLength((char*)namePtr));
                    if (IsVirtualNetworkInstance(name)) continue;
                }
            }
            if (maxPerInstance > 0 && value > maxPerInstance) value = maxPerInstance;
            sum += value;
        }
        return sum;
    }

    static int PtrLength(char* p)
    {
        if (p == null) return 0;
        int len = 0;
        while (len < 4096 && p[len] != '\0') len++;
        return len;
    }

    static bool ContainsIgnoreCase(ReadOnlySpan<char> haystack, ReadOnlySpan<char> needle)
    {
        if (needle.IsEmpty) return true;
        if (haystack.Length < needle.Length) return false;
        for (int i = 0; i <= haystack.Length - needle.Length; i++)
        {
            int j = 0;
            for (; j < needle.Length; j++)
            {
                if (char.ToUpperInvariant(haystack[i + j]) != char.ToUpperInvariant(needle[j])) break;
            }
            if (j == needle.Length) return true;
        }
        return false;
    }

    static bool IsVirtualNetworkInstance(ReadOnlySpan<char> name)
    {
        return ContainsIgnoreCase(name, "Loopback")
            || ContainsIgnoreCase(name, "Teredo")
            || ContainsIgnoreCase(name, "Pseudo")
            || ContainsIgnoreCase(name, "isatap")
            || ContainsIgnoreCase(name, "WAN Miniport")
            || ContainsIgnoreCase(name, "Bluetooth")
            || ContainsIgnoreCase(name, "VPN")
            || ContainsIgnoreCase(name, "Virtual");
    }

    void SampleGpuEngine()
    {
        if (!ReadArray(_gpuEngine, ref _gpuEngineBuffer, ref _gpuEngineBufferSize, out uint count, out nint buffer)) return;
        int stride = IntPtr.Size == 8 ? InstanceStride64 : InstanceStride32;
        int valueOffset = IntPtr.Size == 8 ? ValueOffset64 : ValueOffset32;
        Array.Clear(_engineTotals, 0, _engineTotals.Length);
        _pidEngineSums.Clear();

        ReadOnlySpan<char> marker = "engtype_";
        for (int i = 0; i < count; i++)
        {
            nint item = buffer + i * stride;
            nint namePtr = *(nint*)item;
            if (namePtr == 0) continue;
            // Parse the instance name first so zero-value idle instances still contribute cheaply without strings.
            var name = new ReadOnlySpan<char>((char*)namePtr, PtrLength((char*)namePtr));
            int markerIndex = LastIndexOfIgnoreCase(name, marker);
            if (markerIndex < 0) continue;
            int typeStart = markerIndex + marker.Length;
            if (typeStart >= name.Length) continue;
            int slot = EngineTypeSlot(name[typeStart..]);
            if (slot < 0) continue;

            double value = *(double*)(item + valueOffset);
            if (!double.IsFinite(value) || value <= 0) continue;
            double rounded = Math.Min(value, 100.0);
            _engineTotals[slot] += rounded;

            int pid = ParseInstancePid(name);
            if (pid > 0)
            {
                ulong key = ((ulong)(uint)pid << 32) | (uint)slot;
                _pidEngineSums.TryGetValue(key, out double sum);
                _pidEngineSums[key] = sum + rounded;
            }
        }

        double max = 0;
        for (int slot = 0; slot < EngineTypeCount; slot++)
            if (_engineTotals[slot] > max) max = _engineTotals[slot];
        GpuPercent = Math.Clamp(max, 0, 100);

        _gpuByProcess.Clear();
        foreach (var pair in _pidEngineSums)
        {
            int pid = (int)(pair.Key >> 32);
            if (!_gpuByProcess.TryGetValue(pid, out double current) || pair.Value > current)
                _gpuByProcess[pid] = pair.Value;
        }
    }

    static int EngineTypeSlot(ReadOnlySpan<char> type)
    {
        if (type.Equals("3D", StringComparison.OrdinalIgnoreCase)) return 0;
        if (type.Equals("Copy", StringComparison.OrdinalIgnoreCase)) return 1;
        if (type.Equals("VideoDecode", StringComparison.OrdinalIgnoreCase)) return 2;
        if (type.Equals("VideoEncode", StringComparison.OrdinalIgnoreCase)) return 3;
        if (type.Equals("VideoProcessing", StringComparison.OrdinalIgnoreCase)) return 4;
        if (type.Equals("Compute", StringComparison.OrdinalIgnoreCase)) return 5;
        if (type.Equals("LegacyOverlay", StringComparison.OrdinalIgnoreCase)) return 6;
        return 7; // any other named engine type is grouped as "Other"
    }

    static int LastIndexOfIgnoreCase(ReadOnlySpan<char> text, ReadOnlySpan<char> needle)
    {
        if (text.Length < needle.Length) return -1;
        for (int i = text.Length - needle.Length; i >= 0; i--)
        {
            int j = 0;
            for (; j < needle.Length; j++)
                if (char.ToUpperInvariant(text[i + j]) != char.ToUpperInvariant(needle[j])) break;
            if (j == needle.Length) return i;
        }
        return -1;
    }

    static int ParseInstancePid(ReadOnlySpan<char> name)
    {
        // Instance names look like pid_39740_luid_0x00000000_0x000D4E76_phys_0_eng_0_engtype_3D.
        if (name.Length < 6 || name[0] != 'p' || name[1] != 'i' || name[2] != 'd' || name[3] != '_') return -1;
        int value = 0;
        int i = 4;
        while (i < name.Length)
        {
            char c = name[i];
            if (c is < '0' or > '9') break;
            value = value * 10 + (c - '0');
            i++;
        }
        return i > 4 && i < name.Length && name[i] == '_' ? value : -1;
    }

    void SampleGpuMemory()
    {
        if (!ReadArray(_gpuMemory, ref _gpuMemoryBuffer, ref _gpuMemoryBufferSize, out uint count, out nint buffer)) return;
        int stride = IntPtr.Size == 8 ? InstanceStride64 : InstanceStride32;
        int valueOffset = IntPtr.Size == 8 ? ValueOffset64 : ValueOffset32;
        double sum = 0;
        for (int i = 0; i < count; i++)
        {
            double value = *(double*)(buffer + i * stride + valueOffset);
            if (double.IsFinite(value) && value > 0) sum += value;
        }
        GpuDedicatedBytes = (long)sum;
    }

    bool ReadArray(nint counter, ref nint buffer, ref uint bufferSize, out uint count, out nint outBuffer)
    {
        count = 0;
        outBuffer = 0;
        uint size = 0;
        uint status = Native.PdhGetFormattedCounterArrayW(counter, FmtDouble, ref size, ref count, 0);
        if (status != MoreData || size == 0) return false;
        if (buffer == 0 || bufferSize < size)
        {
            if (buffer != 0) Marshal.FreeHGlobal(buffer);
            buffer = Marshal.AllocHGlobal((int)size);
            bufferSize = size;
        }
        uint actualSize = bufferSize;
        status = Native.PdhGetFormattedCounterArrayW(counter, FmtDouble, ref actualSize, ref count, buffer);
        if (status != 0) return false;
        outBuffer = buffer;
        return true;
    }

    public void Dispose()
    {
        if (_gpuEngineBuffer != 0) Marshal.FreeHGlobal(_gpuEngineBuffer);
        if (_gpuMemoryBuffer != 0) Marshal.FreeHGlobal(_gpuMemoryBuffer);
        if (_diskReadBuffer != 0) Marshal.FreeHGlobal(_diskReadBuffer);
        if (_diskWriteBuffer != 0) Marshal.FreeHGlobal(_diskWriteBuffer);
        if (_diskIdleBuffer != 0) Marshal.FreeHGlobal(_diskIdleBuffer);
        if (_netRecvBuffer != 0) Marshal.FreeHGlobal(_netRecvBuffer);
        if (_netSendBuffer != 0) Marshal.FreeHGlobal(_netSendBuffer);
        if (_cacheBuffer != 0) Marshal.FreeHGlobal(_cacheBuffer);
        _gpuEngineBuffer = _gpuMemoryBuffer = _diskReadBuffer = _diskWriteBuffer = _diskIdleBuffer = _netRecvBuffer = _netSendBuffer = _cacheBuffer = 0;
        if (_coreQuery != 0) Native.PdhCloseQuery(_coreQuery);
        if (_gpuQuery != 0) Native.PdhCloseQuery(_gpuQuery);
        _coreQuery = 0;
        _gpuQuery = 0;
    }
}
