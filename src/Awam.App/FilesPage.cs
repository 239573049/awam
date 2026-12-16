using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Awam.Core;
using AwAUI.Platform;
using AwAUI.UI;

namespace Awam.App;

public sealed partial class FilesPage : Component
{
    readonly State<string> _path = new(string.Empty);
    readonly State<bool> _busy = new(false);
    readonly State<FileLockResult?> _result = new((FileLockResult?)null);
    AwamStore? _store;

    protected override Node Build()
    {
        var store = Use<AwamStore>();
        _store = store;
        string path = _path.Value;
        bool busy = _busy.Value;
        var result = _result.Value;

        var toolbar = new Div
        {
            Class = (ClassValue)"toolbar-row",
            Children =
            [
                new Text(Loc.T("文件占用")) { Class = (ClassValue)"card-title" },
                new Text(OperatingSystem.IsMacOS() ? Loc.T("仅显示当前账户可见的文件持有者。打开文件不一定会阻止修改。") : Loc.T("查找正在占用某个文件的进程 · Windows Restart Manager")) { Class = (ClassValue)"card-sub" },
                new Div { Class = (ClassValue)"spacer" },
                Ui.Button("file-pick", Loc.T("选择文件…"), _ => BeginPick(), "btn sm", disabled: busy),
                Ui.Button("file-analyze-top", busy ? Loc.T("分析中…") : Loc.T("分析占用"), _ => BeginAnalyze(), "btn primary sm", disabled: busy || string.IsNullOrWhiteSpace(path), loading: busy),
            ],
        };

        var input = new Input
        {
            Id = "file-path",
            Class = (ClassValue)"input-box",
            Style = "flex: 1;",
            Value = path,
            Placeholder = OperatingSystem.IsMacOS() ? Loc.T("输入文件完整路径，例如 /Users/me/report.pdf") : Loc.T("输入要检查的文件完整路径，例如 C:\\Windows\\System32\\notepad.exe"),
            OnInput = e => _path.Value = e.Value,
            OnSubmit = _ => BeginAnalyze(),
        };

        var hero = new Div
        {
            Class = (ClassValue)"file-hero",
            Children =
            [
                new Div
                {
                    Class = (ClassValue)"file-row",
                    Children = [input],
                },
                new Text(OperatingSystem.IsMacOS() ? Loc.T("仅显示当前账户可见的文件持有者。打开文件不一定会阻止修改。") : Loc.T("Restart Manager 按文件登记占用：若一个文件被多个程序同时打开，本页会列出全部持有者。分析本身是只读操作；结束进程前仍需确认。目录占用请展开后选择具体文件。")) { Class = (ClassValue)"file-tip" },
            ],
        };

        Node body;
        if (busy)
        {
            body = Empty(Loc.T("正在分析文件占用…"), OperatingSystem.IsMacOS() ? Loc.T("仅显示当前账户可见的文件持有者。打开文件不一定会阻止修改。") : Loc.T("已向 Restart Manager 注册该文件并等待占用进程列表。"));
        }
        else if (result is null)
        {
            body = Empty(Loc.T("选择一个文件开始分析"), Loc.T("点击“选择文件…”调用 AwAUI StorageProvider 的原生文件选择器，或直接在上方输入文件完整路径后按 Enter。"));
        }
        else if (!result.Success)
        {
            body = Empty(Loc.T("无法分析该文件"), result.Error ?? Loc.T("未知错误"));
        }
        else if (result.Holders.Length == 0)
        {
            body = Empty(Loc.T("没有发现占用进程"), OperatingSystem.IsMacOS() ? Loc.T("仅显示当前账户可见的文件持有者。打开文件不一定会阻止修改。") : Loc.T("Restart Manager 没有报告任何正在登记使用此文件的进程。部分以独占方式映射或缺少保存通知支持的程序可能不会出现在列表中。"));
        }
        else
        {
            var columns = new DataTableColumn[]
            {
                new("name", Loc.T("进程名称"), 190, 120, 620, Flexible: true),
                new("image", Loc.T("映像"), 190, 110, 620),
                new("pid", "PID", 64, 48, 160, AlignRight: true),
                new("path", Loc.T("应用程序路径"), 320, 180, 1200),
                new("actions", Loc.T("操作"), 104, 92, 240, AlignRight: true),
            };
            var tableState = store.GetDataTable("files", () => DataTableLayout.Create(columns));
            var rows = new List<DataTableRow>(result.Holders.Length);
            foreach (var h in result.Holders)
            {
                var cells = new Dictionary<string, Node?>
                {
                    ["name"] = new Div { Class = (ClassValue)"tcell strong", Children = [new Text(h.FriendlyName)] },
                    ["image"] = new Div { Class = (ClassValue)"tcell mono", Children = [new Text(h.ImageName)] },
                    ["pid"] = new Div { Class = (ClassValue)"tcell num mono", Children = [new Text(h.Pid.ToString(CultureInfo.InvariantCulture))] },
                    ["path"] = new Div { Class = (ClassValue)"tcell mono", Children = [new Text(string.IsNullOrEmpty(h.ApplicationPath) ? Loc.T("无法读取路径") : h.ApplicationPath)] },
                    ["actions"] = new Div
                    {
                        Class = (ClassValue)"tcell actions",
                        Children = [Ui.Button("holder-kill-" + h.Pid.ToString(CultureInfo.InvariantCulture), Loc.T("结束任务"), _ => RequestKillHolder(h), "btn sm danger")],
                    },
                };
                rows.Add(new DataTableRow("holder:" + h.Pid.ToString(CultureInfo.InvariantCulture), cells));
            }
            body = DataTableWidget.Build(store, tableState, columns, rows);
        }

        return new Div
        {
            Class = (ClassValue)"content-page",
            Children =
            [
                new Div
                {
                    Class = (ClassValue)"card",
                    Style = "flex: 1; min-height: 0;",
                    Children = [toolbar, hero, body],
                },
            ],
        };
    }

    static Div Empty(string title, string text) => new()
    {
        Class = (ClassValue)"empty-state",
        Children =
        [
            new Text(title) { Class = (ClassValue)"empty-title" },
            new Text(text) { Class = (ClassValue)"empty-text" },
        ],
    };

    void BeginPick() { _ = PickFileAsync(); }
    void BeginAnalyze() { _ = AnalyzeAsync(); }

    async Task PickFileAsync()
    {
        if (_store is not { } store) return;
        try
        {
            var provider = Root?.StorageProvider;
            if (provider is null)
            {
                store.Notify(Loc.T("当前平台没有提供原生文件选择器，请在上方手动输入文件完整路径。"), NoticeKind.Error);
                return;
            }
            var file = await provider.OpenFileAsync(new FilePickerOptions { Title = Loc.T("选择要检查占用的文件") });
            if (file is null) return;
            _path.Value = file.Path;
            await AnalyzeAsync();
        }
        catch (Exception ex)
        {
            store.Notify(Loc.F("打开文件选择器失败：{0}", ex.Message), NoticeKind.Error);
        }
    }

    async Task AnalyzeAsync()
    {
        if (_busy.Peek()) return;
        string path = _path.Peek();
        _busy.Value = true;
        _result.Value = null;
        try
        {
            var result = await Task.Run(() => FileLockService.FindHolderProcesses(path)).ConfigureAwait(true);
            _result.Value = result;
        }
        catch (Exception ex)
        {
            _result.Value = new FileLockResult(false, ex.Message, []);
        }
        finally
        {
            _busy.Value = false;
        }
    }

    void RequestKillHolder(FileHolder holder)
    {
        if (_store is not { } store) return;
        store.RequestKillPid(holder.Pid, holder.FriendlyName, () => { _ = AnalyzeAsync(); });
    }
}
