using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Awam.Core;

namespace Awam.App;

/// <summary>Immutable table column order + widths. Name column has a flexible minimum; other columns are fixed pixels.</summary>
public sealed record ProcessTableLayout
{
    public static readonly ProcessSortColumn[] DefaultOrder =
    [
        ProcessSortColumn.Name,
        ProcessSortColumn.Pid,
        ProcessSortColumn.Cpu,
        ProcessSortColumn.Memory,
        ProcessSortColumn.Commit,
        ProcessSortColumn.DiskRead,
        ProcessSortColumn.DiskWrite,
        ProcessSortColumn.Gpu,
        ProcessSortColumn.Threads,
        ProcessSortColumn.Priority,
    ];

    static readonly Dictionary<ProcessSortColumn, double> s_defaultWidths = new()
    {
        [ProcessSortColumn.Name] = 206,
        [ProcessSortColumn.Pid] = 52,
        [ProcessSortColumn.Cpu] = 60,
        [ProcessSortColumn.Memory] = 78,
        [ProcessSortColumn.Commit] = 84,
        [ProcessSortColumn.DiskRead] = 78,
        [ProcessSortColumn.DiskWrite] = 78,
        [ProcessSortColumn.Gpu] = 52,
        [ProcessSortColumn.Threads] = 58,
        [ProcessSortColumn.Priority] = 68,
    };

    public static ProcessTableLayout Default { get; } = new(DefaultOrder, new Dictionary<ProcessSortColumn, double>(s_defaultWidths), nameFlexible: true);

    public ProcessTableLayout(IReadOnlyList<ProcessSortColumn> order, IReadOnlyDictionary<ProcessSortColumn, double> widths, bool nameFlexible = false)
    {
        Order = order;
        Widths = widths;
        NameFlexible = nameFlexible;
    }

    public IReadOnlyList<ProcessSortColumn> Order { get; }
    public IReadOnlyDictionary<ProcessSortColumn, double> Widths { get; }
    /// <summary>Default layout lets the name column absorb spare table width; once the user resizes it, every column uses its exact pixel width.</summary>
    public bool NameFlexible { get; }

    public double Width(ProcessSortColumn column) => Widths.TryGetValue(column, out double w) ? w : 80;

    public static double MinWidth(ProcessSortColumn column) => column == ProcessSortColumn.Name ? 120 : 42;
    public static double MaxWidth(ProcessSortColumn column) => column == ProcessSortColumn.Name ? 3200 : 420;

    public ProcessTableLayout WithWidth(ProcessSortColumn column, double width)
    {
        double clamped = Math.Clamp(width, MinWidth(column), MaxWidth(column));
        var next = new Dictionary<ProcessSortColumn, double>();
        foreach (var c in DefaultOrder) next[c] = Width(c);
        next[column] = clamped;
        return new ProcessTableLayout(Order.ToArray(), next, NameFlexible && column != ProcessSortColumn.Name);
    }

    /// <summary>
    /// Freezes the flexible name column at its currently rendered width before a resize starts, so subsequent column
    /// resizing changes only the dragged boundary (and shows horizontal scrolling once columns exceed the viewport).
    /// </summary>
    public ProcessTableLayout FreezeName(double renderedWidth)
    {
        if (!NameFlexible) return this;
        var next = new Dictionary<ProcessSortColumn, double>();
        foreach (var c in DefaultOrder) next[c] = Width(c);
        double width = Math.Clamp(renderedWidth, MinWidth(ProcessSortColumn.Name), MaxWidth(ProcessSortColumn.Name));
        next[ProcessSortColumn.Name] = Math.Round(width * 10.0) / 10.0;
        return new ProcessTableLayout(Order.ToArray(), next, nameFlexible: false);
    }

    public ProcessTableLayout MoveTo(ProcessSortColumn column, int targetIndex)
    {
        int current = -1;
        for (int i = 0; i < Order.Count; i++) if (Order[i] == column) { current = i; break; }
        if (current < 0) return this;
        targetIndex = Math.Clamp(targetIndex, 0, Order.Count - 1);
        if (current == targetIndex) return this;
        var next = Order.ToList();
        next.RemoveAt(current);
        next.Insert(targetIndex, column);
        return new ProcessTableLayout(next, new Dictionary<ProcessSortColumn, double>(Widths), NameFlexible);
    }

    /// <summary>Minimum inner table width including 3px column gaps and 22px horizontal cell padding (matches CSS).</summary>
    public double MinTableWidth
    {
        get
        {
            double sum = 0;
            for (int i = 0; i < Order.Count; i++) sum += Width(Order[i]);
            return Math.Ceiling(sum + Math.Max(0, Order.Count - 1) * 3 + 22);
        }
    }

    public string GridTemplate
    {
        get
        {
            var sb = new StringBuilder();
            for (int i = 0; i < Order.Count; i++)
            {
                if (i > 0) sb.Append(' ');
                var c = Order[i];
                double w = Width(c);
                if (c == ProcessSortColumn.Name && NameFlexible)
                    sb.Append("minmax(").Append(w.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)).Append("px, 1fr)");
                else
                    sb.Append(w.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)).Append("px");
            }
            return sb.ToString();
        }
    }
}
