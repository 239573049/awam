using System;
using System.Threading.Tasks;
using Awam.Core;
using AwAUI.UI;

namespace Awam.App;

public sealed partial class AboutPage : Component
{
    AwamStore? _store;

    protected override Node Build()
    {
        var store = Use<AwamStore>();
        _store = store;
        var scroll = new Div { Class = (ClassValue)"settings-scroll" };

        scroll.Children.Add(new Div
        {
            Class = (ClassValue)"card about-hero",
            Children =
            [
                new Div { Class = (ClassValue)"about-logo", Children = [new Text("A")] },
                new Div
                {
                    Class = (ClassValue)"about-hero-text",
                    Children =
                    [
                        new Text("Awam · Awa Task Manager") { Class = (ClassValue)"about-title" },
                        new Text("Awam（Awa Task Manager）是一个用 AwAUI 0.2.16 纯 C# code-first 构建的 Windows 任务管理器，也是 Argus（Rust + GPUI Kit）的独立 C# 复刻验证项目。目标是用纯 C# 组件树、标准 CSS 与原生自绘曲线验证 AwAUI 的界面表达力、运行性能与可维护性。") { Class = (ClassValue)"about-sub" },
                        new Div { Class = (ClassValue)"pill success", Children = [new Text("v0.4.0 · 内存口径 / 右键菜单 / 浅色自绘窗口 · MIT · 纯 C# code-first")] },
                    ],
                },
            ],
        });

        scroll.Children.Add(new Div
        {
            Class = (ClassValue)"about-grid",
            Children =
            [
                InfoCard("已实现范围", [
                    "• 进程：按应用聚合（父行显示所有子进程的专用工作集/提交内存合计并按真实应用大小排序，可折叠）、进程树、平铺列表；搜索、列排序（含 GPU）；逐进程 GPU；右键菜单（结束全部、优先级、效率模式、复制、打开文件位置）；EcoQoS 效率模式。",
                    "• 内存口径：内存列按专用工作集（可跨进程合计，不重复计共享页）；详情同时标注提交内存（Private Commit）与完整工作集（含共享页）。",
                    "• 泄漏提示：提交内存/句柄每 30 秒记录，至少观察 10 分钟后按五段低值与线性趋势判定疑似泄漏并在行内标记；演示模式提供明确的模拟示例。",
                    "• 性能：CPU 总览与每逻辑处理器曲线、内存组成、磁盘、网络收发双曲线、GPU 利用率；概览卡与 6 个设备页。",
                    "• 系统：Windows 服务启停、Run 启动项启用/禁用/删除、TCP/UDP 连接与断开、Restart Manager 文件占用分析。",
                    "• 历史：分块惰性环形缓冲、多时间范围查询与降采样、单击曲线回看时刻、最忙进程 Top 5 快照；真实样本按天分片写入本机日志（30 天）并可导出 CSV。",
                    "• 外观与体验：默认浅色主题、无系统边框自绘标题栏（拖动/缩放/最小化/最大化/关闭）、Lucide 图标按钮、实时/演示数据源、窗口内快捷键、诊断信息导出、无头预览与真实事件级 UI 测试。",
                ]),
                InfoCard("性能设计", [
                    "• 原生优先：NtQuerySystemInformation 读取进程、每核 CPU、专用工作集偏移 8、完整工作集偏移 144、私有提交偏移 200；PDH 读取磁盘、网络与 GPU；GetExtendedTcpTable 读取连接；SCM 与 Restart Manager 直接调用系统 API。",
                    "• 复用缓冲区与上一采样映射，不逐进程调用 WMI、不启动 sc.exe 或 netstat.exe；稳定进程的名称字符串与元数据对象直接复用。",
                    "• PDH 将高频核心计数器与 GPU 通配查询拆分，GPU 查询降频到每两个采样点一次；实例名直接从原生 UTF-16 缓冲区解析，不分配字符串，并按 PID 聚合出逐进程 GPU。",
                    "• 历史样本为 28 字节值类型，按 4096 点分块惰性分配；查询用二分定位窗口、单遍平均降采样。",
                    "• 曲线由 DrawingSurface 直接录制 DrawingContext；悬停只触发 InvalidatePaint，不修改 State、不重建组件树。",
                    "• 根组件仅订阅页面、主题与弹窗等结构状态；1 Hz 采样不会重建 Shell。",
                ]),
                InfoCard("AwAUI 验证结论", [
                    "• 纯 C# Component.Build() 在 0.2.16 上可以独立完成完整桌面应用，无需 XAML 或 .awaui 标记文件。",
                    "• CSS Flex + Grid 足以复刻 Argus 风格的顶部概览卡、可排序表格、右侧详情栏与底部状态栏。",
                    "• DrawingSurface 原生自绘折线与渐变面积接入成本低，悬停十字线无需每帧 VDOM 重建。",
                    "• 需要留意的点：DrawingSurface 在弹性布局中应使用确定高度；无手写 Props 胶水时优先通过 Context + 纯投影方法拆分组件。",
                    "• 当前未覆盖：内核温度/功耗传感器、MFT 全局文件枚举、启动文件夹/计划任务、托盘/系统级全局热键与多语言；这些是后续迭代项。",
                ]),
                InfoCard("Argus 复刻验证声明", [
                    "• Argus 是 Ray-lea 使用 Rust 与 GPUI Kit 开发的现代 Windows 任务管理器（AGPL-3.0-or-later）：https://github.com/Ray-lea/Argus",
                    "• Awam（Awa Task Manager）是独立的 C# / AwAUI 复刻验证项目，以 MIT 许可证发布；仅参考 Argus 公开的产品形态与交互布局进行独立实现，不包含复制其源代码或图片资源。",
                    "• Awam 不是 Argus 官方项目；“Argus”名称与链接仅用于说明复刻对象与致谢。",
                ]),
                InfoCard("构建信息", [
                    "• 界面框架：AwAUI 0.2.16 · 纯 C# code-first · 自绘 DrawingSurface",
                    "• 目标框架：.NET 10 · net10.0-windows · C# 最新语言版本",
                    "• 渲染：AwAUI Desktop GPU（Direct3D 11）优先，支持 --software 强制软件渲染；主窗口 WindowDecorations.None 自绘标题栏与边缘缩放",
                    "• 数据源：Windows 原生采样器 + 可切换的确定性演示采样器（演示泄漏标记会明确标注为模拟）",
                    "• 历史持久化：真实样本按 UTC 日写入 LocalAppData\\Awam\\history（AWAMH1 二进制格式，每样本 36 字节），保留 30 天；演示数据不落盘",
                    "• 发布：支持 NativeAOT / win-x64 单文件发布；详见仓库 README 中的发布命令",
                ]),
            ],
        });

        var links = new Div
        {
            Class = (ClassValue)"card settings-card",
            Children =
            [
                new Text("参考链接") { Class = (ClassValue)"settings-title" },
                new Div
                {
                    Class = (ClassValue)"option-row",
                    Children =
                    [
                        Ui.Button("about-open-argus", "打开 Argus 仓库", _ => Open("https://github.com/Ray-lea/Argus", store), "btn sm"),
                        Ui.Button("about-open-awaui", "打开 AwAUI 文档", _ => Open("https://awaui.com/docs/build-with-ai", store), "btn sm"),
                        Ui.Button("about-open-llms", "AwAUI llms.txt", _ => Open("https://awaui.com/llms.txt", store), "btn sm ghost"),
                    ],
                },
            ],
        };
        scroll.Children.Add(links);

        return new Div
        {
            Class = (ClassValue)"content-page",
            Children =
            [
                new Div
                {
                    Class = (ClassValue)"card",
                    Style = "flex: 1; min-height: 0; padding: 4px 6px;",
                    Children = [scroll],
                },
            ],
        };
    }

    static Div InfoCard(string title, string[] lines)
    {
        var div = new Div { Class = (ClassValue)"card about-card" };
        div.Children.Add(new Text(title) { Class = (ClassValue)"settings-title" });
        foreach (string line in lines)
            div.Children.Add(new Text(line) { Class = (ClassValue)"about-list" });
        return div;
    }

    void Open(string url, AwamStore store) { _ = OpenUriAsync(url, store); }

    async Task OpenUriAsync(string url, AwamStore store)
    {
        try
        {
            var launcher = Root?.Launcher;
            if (launcher is null)
            {
                store.Notify("当前平台不支持打开外部链接。", NoticeKind.Error);
                return;
            }
            bool ok = await launcher.LaunchUriAsync(new Uri(url));
            if (!ok) store.Notify("无法打开链接：" + url, NoticeKind.Error);
        }
        catch (Exception ex)
        {
            store.Notify("打开链接失败：" + ex.Message, NoticeKind.Error);
        }
    }
}
