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
        ProcessSortColumn.DiskRead,
        ProcessSortColumn.DiskWrite,
        ProcessSortColumn.Gpu,
        ProcessSortColumn.Threads,
        ProcessSortColumn.Priority,
    ];

    static readonly Dictionary<ProcessSortColumn, double> s_defaultWidths = new()
    {
        [ProcessSortColumn.Name] = 226,
        [ProcessSortColumn.Pid] = 56,
        [ProcessSortColumn.Cpu] = 64,
        [ProcessSortColumn.Memory] = 84,
        [ProcessSortColumn.DiskRead] = 86,
        [ProcessSortColumn.DiskWrite] = 86,
        [ProcessSortColumn.Gpu] = 56,
        [ProcessSortColumn.Threads] = 62,
        [ProcessSortColumn.Priority] = 76,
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

    public static double MinWidth(ProcessSortColumn column) => column == ProcessSortColumn.Name ? 150 : 46;
    public static double MaxWidth(ProcessSortColumn column) => column == ProcessSortColumn.Name ? 520 : 280;

    public ProcessTableLayout WithWidth(ProcessSortColumn column, double width)
    {
        double clamped = Math.Clamp(width, MinWidth(column), MaxWidth(column));
        var next = new Dictionary<ProcessSortColumn, double>();
        foreach (var c in DefaultOrder) next[c] = Width(c);
        next[column] = clamped;
        return new ProcessTableLayout(Order.ToArray(), next, NameFlexible && column != ProcessSortColumn.Name);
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
            if (!NameFlexible) sb.Append(" minmax(0px, 1fr)");
            return sb.ToString();
        }
    }
}
