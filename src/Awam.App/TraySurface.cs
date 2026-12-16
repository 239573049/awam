using System;
using System.Collections.Generic;
using AwAUI.Graphics;
using AwAUI.Platform;

namespace Awam.App;

/// <summary>One entry in the tray right-click menu; separators ignore Text/IsEnabled/Action.</summary>
public sealed record TrayMenuItemModel(string Text, bool IsEnabled = true, bool IsSeparator = false, Action? Action = null);

/// <summary>Physical-pixel screen rectangle of the tray icon, used to place the hover card beside it.</summary>
public readonly record struct TrayAnchor(int Left, int Top, int Right, int Bottom);

/// <summary>
/// Minimal platform tray abstraction. The production Windows surface is our own Shell_NotifyIcon host so it can
/// receive NOTIFYICON_VERSION_4 hover notifications and show a card; headless tests/fallback use an AwAUI TrayIcon.
/// </summary>
public interface ITraySurface : IDisposable
{
    void SetIcon(Bitmap? icon);
    void SetToolTip(string? toolTip);
    void SetMenu(IReadOnlyList<TrayMenuItemModel> items);
    event Action? Clicked;
    event Action? DoubleClicked;
    event Action<TrayAnchor>? HoverOpen;
    event Action? HoverClose;
}

/// <summary>Optional Windows-only surface capability: system-wide show/hide hotkey (Ctrl+Alt+Esc).</summary>
public interface IGlobalHotkeySurface
{
    bool HotkeyRegistered { get; }
    event Action? HotkeyPressed;
}

/// <summary>Adapter over AwAUI's <see cref="TrayIcon"/> + <see cref="NativeMenu"/> (used by headless tests and non-Win32 fallback).</summary>
public sealed class AwAuiTraySurface : ITraySurface
{
    readonly TrayIcon _icon;
    readonly NativeMenu _menu = new();

    public AwAuiTraySurface(TrayIcon icon)
    {
        _icon = icon ?? throw new ArgumentNullException(nameof(icon));
        _icon.Menu = _menu;
        _icon.Clicked += OnClicked;
        _icon.DoubleClicked += OnDoubleClicked;
    }

    public TrayIcon Underlying => _icon;

    public void SetIcon(Bitmap? icon) => _icon.Icon = icon;

    public void SetToolTip(string? toolTip) => _icon.ToolTip = toolTip;

    public void SetMenu(IReadOnlyList<TrayMenuItemModel> items)
    {
        _menu.Items.Clear();
        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (item.IsSeparator)
            {
                _menu.Items.Add(NativeMenuItem.Separator());
                continue;
            }
            var native = new NativeMenuItem(item.Text) { IsEnabled = item.IsEnabled };
            if (item.Action is { } action) native.Click += () => action();
            _menu.Items.Add(native);
        }
        _menu.NotifyChanged();
    }

    void OnClicked() => Clicked?.Invoke();
    void OnDoubleClicked() => DoubleClicked?.Invoke();

    public event Action? Clicked;
    public event Action? DoubleClicked;
#pragma warning disable CS0067 // AwAUI TrayIcon 0.2.16 has no hover callbacks; headless/fake surfaces raise these.
    public event Action<TrayAnchor>? HoverOpen;
    public event Action? HoverClose;
#pragma warning restore CS0067

    public void Dispose()
    {
        _icon.Clicked -= OnClicked;
        _icon.DoubleClicked -= OnDoubleClicked;
        _icon.Menu = null;
        _icon.Dispose();
    }
}
