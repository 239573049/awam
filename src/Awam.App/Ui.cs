using System;
using System.Collections.Generic;
using Awam.Core;
using AwAUI.Svg;
using AwAUI.UI;
using ButtonNode = AwAUI.UI.Button;

namespace Awam.App;

/// <summary>Small allocation-light helpers for composing code-first AwAUI node trees.</summary>
public static class Ui
{
    public static ButtonNode Button(string id, string label, Action<PointerEvent> onClick, string cls = "btn", bool disabled = false, string? tooltip = null)
    {
        var button = new ButtonNode
        {
            Id = id,
            Class = (AwAUI.UI.ClassValue)(disabled ? cls + " disabled" : cls),
            OnClick = disabled ? null : onClick,
            Children = [new Text(label)],
        };
        if (tooltip is not null) button.Attributes["title"] = tooltip;
        return button;
    }

    public static ButtonNode IconButton(
        string id,
        SvgDocument icon,
        string tooltip,
        Action<PointerEvent> onClick,
        string cls = "btn icon-btn",
        bool disabled = false,
        string size = "15px")
    {
        var button = new ButtonNode
        {
            Id = id,
            Class = (AwAUI.UI.ClassValue)(disabled ? cls + " disabled" : cls),
            OnClick = disabled ? null : onClick,
            Children = [new Icon(icon) { Size = size }],
        };
        button.Attributes["title"] = tooltip;
        button.Attributes["aria-label"] = tooltip;
        return button;
    }

    public static ButtonNode IconTextButton(
        string id,
        SvgDocument icon,
        string label,
        Action<PointerEvent> onClick,
        string cls = "btn",
        bool disabled = false,
        string? tooltip = null,
        string iconSize = "14px")
    {
        var button = new ButtonNode
        {
            Id = id,
            Class = (AwAUI.UI.ClassValue)(disabled ? cls + " disabled" : cls),
            OnClick = disabled ? null : onClick,
            Children =
            [
                new Icon(icon) { Size = iconSize },
                new Text(label),
            ],
        };
        button.Attributes["title"] = tooltip ?? label;
        return button;
    }

    public static ButtonNode ButtonWithChild(string id, string label, Node? leading, Action<PointerEvent> onClick, string cls, bool disabled = false, string? tooltip = null)
    {
        var children = new NodeList();
        if (leading is not null) children.Add(leading);
        children.Add(new Text(label));
        var button = new ButtonNode
        {
            Id = id,
            Class = (AwAUI.UI.ClassValue)(disabled ? cls + " disabled" : cls),
            OnClick = disabled ? null : onClick,
            Children = children,
        };
        if (tooltip is not null) button.Attributes["title"] = tooltip;
        return button;
    }

    public static Text Label(string text, string cls = "") => new(text) { Class = (AwAUI.UI.ClassValue)cls };

    public static Div Box(string cls, params Node[] children)
    {
        var div = new Div { Class = (AwAUI.UI.ClassValue)cls };
        if (children.Length > 0)
            foreach (var c in children) div.Children.Add(c);
        return div;
    }

    public static Div KV(string key, string value, bool strong = false)
    {
        return new Div
        {
            Class = (AwAUI.UI.ClassValue)"kv",
            Children =
            [
                new Text(key) { Class = (AwAUI.UI.ClassValue)"kv-key" },
                new Text(value) { Class = (AwAUI.UI.ClassValue)(strong ? "kv-val strong" : "kv-val") },
            ],
        };
    }

    public static Div HwRow(string iconClass, string glyph, string title, string value, string sub)
    {
        return new Div
        {
            Class = (AwAUI.UI.ClassValue)"hw-row",
            Children =
            [
                new Div
                {
                    Class = (AwAUI.UI.ClassValue)("hw-icon " + iconClass),
                    Children = [new Text(glyph)],
                },
                new Div
                {
                    Class = (AwAUI.UI.ClassValue)"hw-text",
                    Children =
                    [
                        new Text(title) { Class = (AwAUI.UI.ClassValue)"hw-title" },
                        new Text(value) { Class = (AwAUI.UI.ClassValue)"hw-value" },
                        new Text(sub) { Class = (AwAUI.UI.ClassValue)"hw-sub" },
                    ],
                },
            ],
        };
    }

    public static string Cx(params (string Name, bool On)[] parts)
    {
        var result = new List<string>(parts.Length);
        foreach (var (name, on) in parts)
            if (on) result.Add(name);
        return string.Join(' ', result);
    }

    public static string Heat(double value, double full = 25.0)
    {
        if (value <= 0.05) return "";
        double ratio = value / Math.Max(0.01, full);
        if (ratio >= 1.6) return "heat-4";
        if (ratio >= 0.8) return "heat-3";
        if (ratio >= 0.35) return "heat-2";
        return "heat-1";
    }

    public static string MemoryHeat(double percent)
    {
        if (percent < 1.5) return "";
        if (percent >= 22) return "heat-m4";
        if (percent >= 12) return "heat-m3";
        if (percent >= 5) return "heat-m2";
        return "heat-m1";
    }

    public static string BadgeClass(int index) => "pbadge b" + index;
}
