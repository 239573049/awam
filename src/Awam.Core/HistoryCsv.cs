using System;
using System.Globalization;
using System.Text;

namespace Awam.Core;

/// <summary>Formats a downsampled history window as RFC 4180-friendly CSV (UTF-8 text, header row included).</summary>
public static class HistoryCsv
{
    public const string Header = "timestamp_utc,unix_ms,cpu_percent,memory_percent,disk_mb_s,network_total_mb_s,network_recv_mb_s,network_send_mb_s,gpu_percent";

    public static string Build(HistoryFrame frame)
    {
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder(Math.Max(128, frame.BucketCount * 96 + 128));
        sb.Append(Header).Append('\n');
        for (int i = 0; i < frame.BucketCount; i++)
        {
            float cpu = frame.Cpu[i];
            if (float.IsNaN(cpu)) continue; // leading buckets before the first recorded sample
            long ts = frame.StartMs + (long)Math.Round(i * frame.BucketMs);
            var utc = DateTimeOffset.FromUnixTimeMilliseconds(ts).UtcDateTime;
            sb.Append(utc.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", inv)).Append(',');
            sb.Append(ts.ToString(inv)).Append(',');
            AppendValue(sb, cpu, inv); sb.Append(',');
            AppendValue(sb, At(frame.Memory, i), inv); sb.Append(',');
            AppendValue(sb, At(frame.Disk, i), inv); sb.Append(',');
            AppendValue(sb, At(frame.Net, i), inv); sb.Append(',');
            AppendValue(sb, At(frame.NetRecv, i), inv); sb.Append(',');
            AppendValue(sb, At(frame.NetSend, i), inv); sb.Append(',');
            AppendValue(sb, At(frame.Gpu, i), inv);
            sb.Append('\n');
        }
        return sb.ToString();
    }

    static float At(float[] values, int index) => index < values.Length && float.IsFinite(values[index]) ? values[index] : 0f;

    static void AppendValue(StringBuilder sb, float value, CultureInfo inv)
    {
        sb.Append(float.IsFinite(value) ? value.ToString("0.###", inv) : string.Empty);
    }
}
