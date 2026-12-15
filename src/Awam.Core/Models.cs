using System;
using System.Collections.Generic;

namespace Awam.Core;

public enum AwamPage
{
    Processes,
    Performance,
    Services,
    Startup,
    Connections,
    History,
    Files,
    Settings,
    About,
}

public enum ProcessViewMode
{
    Applications,
    Tree,
    List,
}

public enum ProcessCategory
{
    Application,
    Background,
    System,
}

public enum ProcessSortColumn
{
    Name,
    Pid,
    Cpu,
    Memory,
    DiskRead,
    DiskWrite,
    Threads,
    Gpu,
    Priority,
}

/// <summary>Cached presentation metadata for an executable name. Built once per distinct image name.</summary>
public sealed class ProcessMetadata
{
    public ProcessMetadata(string exeName, string friendlyName, string description, int badgeIndex)
    {
        ExeName = exeName;
        FriendlyName = friendlyName;
        Description = description;
        BadgeIndex = badgeIndex;
        Initial = string.IsNullOrEmpty(friendlyName) ? "?" : friendlyName[..1].ToUpperInvariant();
    }

    public string ExeName { get; }
    public string FriendlyName { get; }
    public string Description { get; }
    public string Initial { get; }
    public int BadgeIndex { get; }
}

/// <summary>A single process sample. Immutable value type; snapshots own an array of these.</summary>
public readonly record struct ProcessInfo(
    int Pid,
    int ParentPid,
    int SessionId,
    string Name,
    ProcessMetadata Meta,
    ProcessCategory Category,
    double CpuPercent,
    long WorkingSetBytes,
    long PrivateBytes,
    double DiskReadBytesPerSec,
    double DiskWriteBytesPerSec,
    int Threads,
    int Handles,
    int PriorityClass,
    long CreateTime100ns,
    double GpuPercent = 0)
{
    public string FriendlyName => Meta.FriendlyName;
    public bool IsProtected => Pid <= 4;
}

/// <summary>One immutable monitoring frame. Published atomically to the UI.</summary>
public sealed record MonitorSnapshot
{
    public DateTimeOffset Timestamp { get; init; }
    public long Sequence { get; init; }
    public bool IsDemo { get; init; }
    public bool IsEmpty { get; init; } = true;

    public double CpuPercent { get; init; }
    public float[] CpuPerCore { get; init; } = [];
    public double CpuFrequencyMHz { get; init; }

    public long MemoryUsedBytes { get; init; }
    public long MemoryTotalBytes { get; init; }
    public double MemoryPercent { get; init; }
    public long CommitUsedBytes { get; init; }
    public long CommitLimitBytes { get; init; }
    public long SystemCacheBytes { get; init; }

    public double DiskReadBytesPerSec { get; init; }
    public double DiskWriteBytesPerSec { get; init; }
    public double DiskActivePercent { get; init; }
    public double DiskTotalBytesPerSec => DiskReadBytesPerSec + DiskWriteBytesPerSec;

    public double NetRecvBytesPerSec { get; init; }
    public double NetSendBytesPerSec { get; init; }
    public double NetTotalBytesPerSec => NetRecvBytesPerSec + NetSendBytesPerSec;

    public double GpuPercent { get; init; }
    public long GpuDedicatedBytes { get; init; }
    public long GpuSharedBytes { get; init; }
    public bool GpuAvailable { get; init; }

    public ProcessInfo[] Processes { get; init; } = [];
    public int TotalProcesses { get; init; }
    public int TotalThreads { get; init; }
    public int TotalHandles { get; init; }
    public double SampleDurationMs { get; init; }
    public string? Warning { get; init; }

    public static MonitorSnapshot Empty { get; } = new();

    public ProcessInfo? FindProcess(int pid)
    {
        for (int i = 0; i < Processes.Length; i++)
            if (Processes[i].Pid == pid)
                return Processes[i];
        return null;
    }
}

public sealed record DiskHardwareInfo(string Name, string Label, string FileSystem, long TotalBytes, string DriveLetter);

public sealed record NetworkAdapterInfo(string Name, string Description, long LinkSpeedBps, string Addresses);

public sealed record HardwareInfo
{
    public string CpuName { get; init; } = "未知处理器";
    public double CpuBaseMHz { get; init; }
    public int PhysicalCores { get; init; }
    public int LogicalCores { get; init; }
    public string Architecture { get; init; } = "x64";
    public long MemoryTotalBytes { get; init; }
    public string MemoryType { get; init; } = "物理内存";
    public string OsName { get; init; } = "Windows";
    public string OsVersion { get; init; } = "";
    public string MachineName { get; init; } = "";
    public string UserName { get; init; } = "";
    public string GpuName { get; init; } = "未检测到 GPU";
    public long GpuMemoryBytes { get; init; }
    public DiskHardwareInfo[] Disks { get; init; } = [];
    public NetworkAdapterInfo[] Adapters { get; init; } = [];
    public bool IsAdministrator { get; init; }
}
