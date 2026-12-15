# Awam · Awa Task Manager

> **用 AwAUI（纯 C# code-first）复刻 [Ray-lea/Argus](https://github.com/Ray-lea/Argus) 的 Windows 任务管理器实验项目**——验证新 UI 框架的界面表达力、运行性能与工程可维护性，并用可复现的基准对比优化前后的实际效果。

- 名称：**Awam**（Awa Task Manager 的短名，读作 “A-wam”）
- 许可证：[MIT](LICENSE)
- 界面框架：AwAUI 0.2.16 · 纯 C# code-first · 无 XAML / 无 `.awaui` 标记
- 运行环境：Windows 10 22H2+ / Windows 11 · .NET 10（`net10.0-windows`）· 支持 NativeAOT 发布
- 仓库：<https://github.com/mrsealhh/awam>

![Awam 进程页（深色主题 · 演示数据源）](artifacts/processes-dark.png)

> 真实桌面运行截图（NativeAOT 发布版 `Awam.exe --demo`，最大化窗口）：`artifacts/desktop-demo.png`。

---

## Argus 复刻验证声明

- **Argus** 是 [Ray-lea](https://github.com/Ray-lea) 使用 **Rust + GPUI Kit** 开发的现代 Windows 任务管理器，遵循 **AGPL-3.0-or-later**，项目地址：<https://github.com/Ray-lea/Argus>。
- **Awam** 是独立的 **C# / AwAUI 复刻验证项目**（非 Argus 官方，也不隶属于 Argus 或 AwAUI 团队），以 **MIT** 许可证发布。
- Awam 仅参考 Argus 公开的产品形态、页面信息架构与交互布局进行独立实现；**不包含复制 Argus 的 Rust 源代码、图标或图片资源**。原始 Argus 仓库中的任何资源均未复制进本仓库；本仓库的图标由文字/圆角徽章 + CSS 构成。
- 项目名称“Argus”与相关链接仅用于说明复刻对象与致谢，相关权利归其原作者所有。若你是 Argus 作者并认为此处引用方式需要调整，请通过 Issue 联系。

---

## 界面预览

所有页面截图均由仓库内置的无头预览工具生成（`tools/Awam.Preview`，1600×1000，`HeadlessPlatform + SoftwareRenderBackend`，确定性演示数据，AwAUI 诊断 **0 警告 / 0 错误**）。

| 进程页（选中进程显示详情） | 进程页（浅色主题） |
| --- | --- |
| ![进程详情](artifacts/processes-selected.png) | ![浅色主题](artifacts/processes-light.png) |

| 性能总览 | 性能 · CPU 与每逻辑处理器 |
| --- | --- |
| ![性能总览](artifacts/performance-overview.png) | ![CPU 性能](artifacts/performance-cpu.png) |

| 历史回溯（单击曲线回看时刻） | 服务 |
| --- | --- |
| ![历史](artifacts/history.png) | ![服务](artifacts/services.png) |

| 启动项 | 连接与端口 |
| --- | --- |
| ![启动项](artifacts/startup.png) | ![连接](artifacts/connections.png) |

| 文件占用 | 设置（含快捷键说明） | 关于（复刻声明） |
| --- | --- | --- |
| ![文件](artifacts/files.png) | ![设置](artifacts/settings.png) | ![关于](artifacts/about.png) |

其他截图：`artifacts/performance-memory.png`、`performance-disk.png`、`performance-network.png`、`performance-gpu.png`、`processes-1360.png`（1360×820 紧凑窗口）、`desktop-demo.png`（真实桌面窗口）。

---

## 相对上一版的更新（v0.2.0）

### 1. 更名与开源合规

- 产品名由 “Argus AwAUI” 改为 **Awam（Awa Task Manager）**；品牌名、窗口标题、页脚、关于页、程序集与命名空间全部统一为 `Awam.*`，NativeAOT 产物为 `Awam.exe`。
- 新增 **MIT `LICENSE`**；README 与“关于”页显著说明 Awam 是 Argus 的独立复刻验证项目，并给出原始 Argus 仓库链接与非官方声明。
- 移除未使用的 `AwAUI.Icons.Lucide` 包引用；无外部图片/图标资源依赖，截图均由本项目代码生成。

### 2. 逐进程 GPU 利用率（功能进一步复刻）

- Windows 原生采样器从 PDH `GPU Engine(*)\Utilization Percentage` 的实例名中解析 `pid_<PID>_..._engtype_<type>`，按 **(PID, 引擎类型)** 求和，再对每个 PID 取各引擎类型的最大值并限幅到 100%，与设备总 GPU 的统计口径一致。
- 进程表新增 **GPU 列**（9 列：名称、PID、CPU、内存、磁盘读取、磁盘写入、GPU、线程、优先级），支持点击 GPU 表头排序；应用/后台/系统分组行显示组内 GPU 合计；进程详情面板新增 GPU 利用率。
- 演示采样器同步生成按进程分配的 GPU 负载（Edge、Chrome、VS Code、Teams、DWM 等），无头截图与桌面 `--demo` 中均可直接验证列渲染、排序和分组汇总。

### 3. 键盘快捷键（操作体验复刻）

在 Awam 窗口获得焦点时生效（不注册系统级全局热键）：

| 快捷键 | 动作 |
| --- | --- |
| `Ctrl+F` | 聚焦顶部搜索框（通过 `Ref<Element>` 调用 `Input` 元素 `Focus()`） |
| `Ctrl+1 … Ctrl+9` | 切换到第 1–9 个页面（进程 / 性能 / 服务 / 启动 / 连接 / 历史 / 文件 / 设置 / 关于） |
| `Ctrl+Tab` / `Ctrl+Shift+Tab` | 下一个 / 上一个页面（循环） |
| `F5` | 立即采样一次 |
| `Ctrl+P` | 暂停 / 恢复采样 |
| `Ctrl+L` | 切换深色 / 浅色主题 |

实现方式：根 `Div` 设置 `TabIndex=0` 并在 `OnMount` 中 `Focus()`；按键从焦点控件冒泡到根组件 `OnKeyDown`，统一交给 `AwamStore.HandleShortcut(KeyEvent)` 处理并 `PreventDefault()`。设置页新增“键盘快捷键”说明卡片。

### 4. 性能优化（含优化前后实测对比）

完整分析与后续路线见独立报告：`C:\Users\Administrator\Desktop\AICoding\awa-wtm\Awam-Awa-Task-Manager-Argus复刻验证-性能优化与功能报告.md`；原始对比数据保存在：

- 优化前：`artifacts/bench-profile-before.txt`
- 优化后：`artifacts/bench-profile-after.txt`
- 核心微基准：`artifacts/bench-core.txt`
- 真实采样探针：`artifacts/bench-live.txt`

---

## 性能提升方案与实际效果

### 4.1 瓶颈定位（优化前）

用 `Awam.Bench profile` 在同一台 Windows 机器（Intel Core i5-13400 10C/16T，31.7 GiB，.NET 10.0.16，共享且负载较高）上测得的基线：

| 指标（优化前） | 实测值 |
| --- | --- |
| PDH 单次采样（统一查询：磁盘 + 网络 + 缓存 + GPU） | **3.82 ms/样本**，**965 B/样本** 分配 |
| 原生采样器整帧 `Sample()`（5 次平均，含 NtQuerySystemInformation、每核 CPU、PDH、进程解析） | **12.99 ms/样本**，**191,841 B/样本** 分配 |
| 其中分段耗时（最后一次） | NtQuery 4.95 ms、PDH 3.23 ms、进程解析循环 0.16 ms、窗口枚举 0.23 ms |

**定位到三个可优化点**

1. **进程清单每帧堆分配过高（~192 KB/样本）**：`List<ProcessInfo>` 从 384 扩容到 768、`ToArray()` 再复制一次（大数组 LOH 分配），每个进程每帧都 `new string` 进程名并做一次 `ProcessCatalog.Get` 字典查找；每秒一次会产生持续的 GC 压力和间歇性卡顿。
2. **PDH GPU 通配查询最重且不需要 1 秒更新**：`GPU Engine(*)` 含 500+ 实例，统一查询每秒执行一次；同时实例名 `Marshal.PtrToStringUni` 对活跃实例分配字符串。
3. **功能扩展（逐进程 GPU）不能靠增加采样开销实现**：必须在同一份 GPU 数据上顺便解析 PID 与引擎类型，且不引入逐实例字符串分配。

### 4.2 实施的三项优化

| 优化 | 做法 | 预期收益 |
| --- | --- | --- |
| **A. PDH 查询拆分 + GPU 查询降频** | `PdhTelemetry` 拆成 `_coreQuery`（磁盘读/写/空闲、网络收/发、缓存）与 `_gpuQuery`（GPU Engine + GPU Adapter Memory）两个预热查询。`WindowsSystemSampler` 每个采样点都采集核心查询，GPU 查询按 `(_sequence & 1) == 0` 交替执行（默认 1 秒采样时 GPU 每 2 秒更新一次；其余 tick 复用上一次 GPU 值）。 | 每次 GPU 重查询成本只在半数 tick 支付 |
| **B. PDH 名称零字符串解析** | 网络实例过滤与 GPU 实例解析改为直接扫描原生 UTF-16 `char*`：`ReadOnlySpan<char>` 子串忽略大小写匹配；GPU 引擎类型映射到 8 个固定槽位；字典键改为 `ulong ((uint)pid << 32) | slot`，只复用 `Dictionary` 桶，不分配字符串。 | PDH/样本分配趋近 0 B；降低 GC 压力 |
| **C. 原生进程解析：名称/元数据复用 + scratch 数组** | `PrevProcess` 增加 `Name` 与 `Meta`；PID 与创建时间均未变的进程直接复用上一帧字符串与 `ProcessMetadata`；用 1024 容量的 `ProcessInfo[]` scratch 数组顺序写入，结束时只做一次精确大小的 `new ProcessInfo[count]` + `Array.Copy`，移除 `List` 扩容与 `ToArray()` 中间数组。 | 稳态每帧只保留一个进程数组分配；元数据查找从每进程一次降为仅新进程一次 |

同时，逐进程 GPU 的数据在优化 B 的同一遍扫描中产出，不再额外遍历 PDH 数组。

### 4.3 优化前后实测对比（同一探针、同一机器、直接运行 Release 产物）

数据来源：`artifacts/bench-profile-before.txt` 与 `artifacts/bench-profile-after.txt`。

| 指标 | 优化前 | 优化后 | 变化 |
| --- | --- | --- | --- |
| PDH 采样耗时（GPU 每 tick / 交替） | 3.82 ms/样本 | **2.76 ms/样本**（交替）；core-only 2.47 ms，GPU-heavy 3.13 ms | **−27.7%**（交替口径） |
| PDH 采样分配 | 965 B/样本 | **0 B/样本** | **−100%** |
| 原生采样器整帧耗时（5 次平均） | 12.99 ms/样本 | **10.75 ms/样本** | **−17.2%** |
| 原生采样器整帧分配 | 191,841 B/样本 | **56,696 B/样本** | **−70.4%** |
| 原生采样最后分段（PDH / 进程解析） | 3.23 ms / 5.37 ms | 3.77 ms / 6.26 ms（分段随系统负载波动） | 波动 |
| 逐进程 GPU 数据 | 无 | 每 2 秒随 GPU 查询更新，0 额外遍历、0 字符串分配 | 新增功能 |

**如何解读这组数据（诚实说明）**

- **分配量是确定性的**：无论系统忙闲，优化后每帧少分配约 **135 KB**（约 −70%）。按 1 Hz 计算，从约 **11.2 MB/分钟** 降到 **3.3 MB/分钟**，稳态只保留一个 `ProcessInfo[]` 快照及很小的对象；这对高频运行的任务管理器是最可复现的收益。
- **耗时受共享环境影响明显**：本机 NtQuery 本身在 5–40 ms 间波动，PDH 采集也有 ±1 ms 抖动。多次优化后探针的 PDH 交替值在 **2.76–2.87 ms**、整帧在 **10.75–11.31 ms**；基线为 3.82 ms / 12.99 ms。方向一致，但报告按保存的原始文件给出，不夸大为数量级提升。
- **更大的桌面端实际收益来自 NativeAOT + 更轻的稳态分配 + 更合理的默认窗口**：

| 桌面实测（同一台机器，最终 Awam NativeAOT `Awam.exe`） | 结果 |
| --- | --- |
| 首次出现窗口句柄时间（3 次，`--demo`） | **中位数 451 ms**（首次冷启动 616 ms；JIT Release 同机中位数 1163 ms） |
| AOT 可执行文件 | `artifacts/publish-aot/Awam.exe`，**约 12.5 MiB**（13,122,560 字节） |
| 稳态 CPU（演示数据源，5 秒窗口） | **约 0.3% 单核**（16 ms CPU 时间 / 5 秒）；工作集 109.1→111.9 MB |
| 稳态 CPU（实时数据源，5 秒窗口） | **约 2.5% 单核**（125 ms CPU 时间 / 5 秒）；工作集 124.4→130.8 MB |
| 真实桌面截图 | `artifacts/desktop-demo.png`（2560×1440 物理分辨率，150% 缩放，最大化窗口，进程表含 GPU 列） |

> 上一版（v0.1.0）桌面稳态是用 Debug 构建、不同窗口尺寸测得的（演示约 6.2% 单核 / 实时约 22.2% 单核），与最终 AOT 数据不是严格同条件对照，因此仅作趋势参考；严格的性能前后对照以上表“同一探针 Release 前后”的数字为准。

### 4.4 核心微基准（最终代码，`artifacts/bench-core.txt`）

| 项目 | 实测结果 |
| --- | --- |
| `HistoryStore.AppendMany` 100,000 样本 | 约 5.1 ms（约 50.6 ns/样本，分块值类型写入；不同轮次约 16–51 ns） |
| `HistoryStore.Query`（60 秒窗口、240 桶） | 约 8.6 µs/次（约 7–9 µs） |
| `HistoryStore.Query`（24 小时窗口、320 桶、86,400 范围样本） | 约 1.69 ms/次（约 1.1–1.7 ms） |
| `ProcessViewLogic` 640 进程列表按 CPU 排序 | 约 0.18 ms/次 |
| `ProcessViewLogic` 640 进程应用聚合 + `chrome` 过滤 + 排序 | 约 0.35 ms/次 |
| `DemoSnapshotFactory.Create` | 约 6.7 µs/帧，约 4.6 KB/帧分配 |
| 演示历史预载（24 小时 @5 秒 + 64 秒 @1 秒 = 17,331 点） | 约 130 ms，缓冲约 1.55 MiB |
| 原生采样探针（真实 542 进程） | 约 9.4–15.1 ms/帧；PDH 约 3.0–3.7 ms |
| 服务 / 启动项 / 连接枚举 | 321 个服务约 121 ms；13 个启动项约 1.2 ms；610 个连接约 11 ms |
| 自动化测试 | **49 / 49 通过**（Debug 与 Release 均通过；含 12 个 AwAUI 无头渲染用例）；Release 构建 **0 警告 0 错误** |

---

## 功能清单（对照 Argus）

| 模块 | Awam 已实现 | 相对 Argus 的简化或未实现 |
| --- | --- | --- |
| 进程 | 应用聚合（顶层应用拥有全部后代，树内父先于子前序排列）、进程树、平铺列表；名称/精确 PID 搜索；9 列排序（含 GPU）；分组折叠；CPU/内存/GPU 热区；详情面板（CPU、GPU、内存、私有内存、磁盘读写、线程、句柄、优先级、父进程、会话、启动时间、路径） | 未显示逐进程网络、电源使用趋势；无列宽拖拽、自定义列显隐、右键弹出菜单（改为详情按钮 + 确认框） |
| 进程操作 | 结束任务、结束进程树、低/普通/高优先级；确认对话框；PID ≤ 4 与当前进程硬保护；校验创建时间防 PID 复用误杀 | 未实现“运行新任务”、重启资源管理器、效率模式、UWP 挂起 |
| 性能 | 5 张顶部概览卡 + 自绘 sparkline；总览、CPU、内存、磁盘、网络收发双曲线、GPU 六个设备页；每逻辑处理器小曲线；悬停十字线零重建；60 秒历史 | 无 CPU 温度/功耗/每核实时频率（需内核传感器）；GPU 逐进程利用率仅在进程表与详情中，尚未在 GPU 设备页列出 GPU 进程排行 |
| 历史 | 分块惰性环形缓冲（30 天 @1 秒容量 2,592,000 点）；7 个时间范围；5 指标；单击曲线选时刻 + 高亮 + 回到最新；最忙进程 Top 5 快照 | 仅内存，退出清空；Top 进程快照只覆盖最近 17,280 个样本（约 4.8 小时 @1 秒）；无持久化/导出 |
| 服务 | SCM 枚举 Win32 服务、状态、启动类型、PID；搜索 / 过滤；启动 / 停止（确认 + 异步刷新） | 不支持改启动类型、恢复策略、驱动服务 |
| 启动 | HKCU / HKLM（含 32 位视图）Run 项；读取/写 `StartupApproved\Run`；启用/禁用/删除（确认 + 权限失败提示） | 未包含启动文件夹、计划任务 |
| 连接 | TCP/UDP IPv4/IPv6 端点表；状态/进程/PID；每 2.2 秒刷新；搜索、过滤；IPv4 TCP 断开（确认 + 权限提示） | IPv6/UDP 不断开；无流量/延迟；无按应用分组 |
| 文件 | Restart Manager 查询占用进程；`Root.StorageProvider` 原生文件选择器或手动输入；占用进程可确认后结束 | 仅文件不支持文件夹；不支持窗口拖放 |
| 设置 / 关于 | 深/浅主题；0.5/1/2/5 秒采样间隔；暂停/继续；立即采样；实时/演示数据源；诊断信息；恢复默认；窗口内快捷键；参考链接（`Root.Launcher`） | 无托盘图标、无系统级全局热键、无多语言、无自动更新、无 Mica/系统强调色 |
| 验证工具 | 49 个自动测试（历史、视图逻辑、原生集成、Store、AwAUI 无头渲染）；基准探针（core/live/profile）；确定性截图预览 | 尚无点击/键盘事件级 UI 自动化断言（目前以 Store 单测 + 无头渲染 Smoke 为主） |

> **演示模式说明**：演示数据源仅替换**进程、性能与历史**为确定性合成遥测（预载 24 小时合成历史，含逐进程 GPU 合成值）；**服务、启动项、连接、文件占用**页面仍只读浏览本机实时系统。演示模式不会结束任何进程或修改系统设置。

---

## 快速开始

### 环境

- Windows 10 22H2（19045）及以上 / Windows 11，x64
- .NET SDK 10 或 11（开发/验证：.NET SDK 11.0.101 + .NET Runtime 10.0.16，目标框架 `net10.0-windows`）

### 运行

```powershell
# 实时系统数据（默认）
dotnet run --project src\Awam.App -c Release

# 演示数据（预载 24 小时合成历史，适合快速查看界面/曲线/GPU 列）
dotnet run --project src\Awam.App -c Release -- --demo

# 强制软件渲染（默认优先 GPU / Direct3D 11）
dotnet run --project src\Awam.App -c Release -- --software
```

已发布的 NativeAOT 可执行文件位于 `artifacts\publish-aot\Awam.exe`（约 12.5 MiB，可独立运行，无需预装 .NET 运行时）：

```powershell
.\artifacts\publish-aot\Awam.exe --demo
```

### 构建、测试、基准

```powershell
dotnet build Awam.slnx -c Release
dotnet test tests\Awam.Tests\Awam.Tests.csproj -c Release

# 核心微基准（历史/视图逻辑/演示采样）
dotnet run --project tools\Awam.Bench -c Release -- bench
# 原生采集探针（硬件、逐帧分段耗时、服务/启动项/连接/文件占用）
dotnet run --project tools\Awam.Bench -c Release -- live
# 分配与耗时对照探针（PDH 交替 GPU/core、原生采样整帧分配）
dotnet run --project tools\Awam.Bench -c Release -- profile

# NativeAOT 发布
dotnet publish src\Awam.App -c Release -r win-x64 -p:PublishAot=true -p:SelfContained=true -o artifacts\publish-aot
```

> 若在自动化脚本里通过 `dotnet run` 管道读取 stderr，本机 .NET 主机偶尔会输出与业务无关的噪声；直接运行构建产物 exe 可得到干净的退出码 0。

### 无头预览（确定性截图）

```powershell
dotnet run --project tools\Awam.Preview -c Release -- --page processes --out artifacts\processes-dark.png
dotnet run --project tools\Awam.Preview -c Release -- --page processes --select 12120 --out artifacts\processes-selected.png
dotnet run --project tools\Awam.Preview -c Release -- --page processes --light --out artifacts\processes-light.png
dotnet run --project tools\Awam.Preview -c Release -- --page performance --perf 1 --out artifacts\performance-cpu.png
dotnet run --project tools\Awam.Preview -c Release -- --page history --out artifacts\history.png
dotnet run --project tools\Awam.Preview -c Release -- --page services --frames 10 --out artifacts\services.png
```

参数：`--page processes|performance|services|startup|connections|history|files|settings|about`、`--perf 0..5`、`--select <pid>`、`--light` / `--theme light`、`--width`、`--height`、`--frames`、`--out`。

---

## 项目结构

```text
Awam.slnx
├─ src/
│  ├─ Awam.Core/                        # 无 UI 依赖：原生采集、领域模型、历史、纯视图逻辑、演示采样
│  │  ├─ Interop.cs                     # P/Invoke：ntdll/kernel32/psapi/iphlpapi/pdh/advapi32/rstrtmgr/user32
│  │  ├─ PdhTelemetry.cs                # 双查询 PDH（核心/GPU 拆分）、零字符串实例解析、逐进程 GPU 聚合
│  │  ├─ WindowsSystemSampler.cs        # 原生采样器 + SampleProfile 分段耗时 + 名称复用 + scratch 数组
│  │  ├─ Telemetry.cs                   # 窗口枚举、硬件信息、物理核心数
│  │  ├─ ServiceCatalog.cs / StartupCatalog.cs / Connections.cs / FileLocksAndActions.cs
│  │  ├─ HistoryStore.cs                # 分块惰性环形缓冲 + 降采样 + Top 进程环
│  │  ├─ ViewLogic.cs                   # 应用聚合/树/列表、过滤、排序、GPU 聚合（纯函数）
│  │  ├─ DemoSnapshotFactory.cs         # 确定性合成遥测（含逐进程 GPU）
│  │  ├─ Monitoring.cs                  # IMonitorSampler、DemoSystemSampler、CoreUsageHistory、MonitorEngine
│  │  └─ Models.cs / ProcessCatalog.cs / Formatting.cs / AssemblyInfo.cs
│  └─ Awam.App/                         # WinExe，纯 C# code-first AwAUI 应用
│     ├─ Program.cs                     # AwAppBuilder + AwAUI Desktop + 窗口创建
│     ├─ AwamStore.cs                   # UI State<T>、确认/通知、数据源切换、操作编排、快捷键
│     ├─ Shell.cs                       # 根组件（焦点/快捷键）、Header、Nav、OverviewStrip、Footer、Modal、Toast
│     ├─ ProcessPage.cs                 # 9 列进程表 + 详情面板 + 本机配置面板
│     ├─ PerformancePage.cs             # 设备栏 + 总览 tiles + 各设备详情 + 核心网格
│     ├─ HistoryPage.cs / ServicesPage.cs / StartupPage.cs / ConnectionsPage.cs / FilesPage.cs
│     ├─ SettingsPage.cs / AboutPage.cs
│     ├─ Charting.cs                    # DrawingSurface 自绘折线/面积/网格/悬停十字线/选中标记
│     ├─ AppStyles.cs                   # 全局 CSS（变量、深/浅主题、Flex/Grid 布局）
│     └─ Ui.cs
├─ tests/Awam.Tests/                    # 49 个测试：历史/视图逻辑/确定性/原生集成/Store/无头渲染
├─ tools/Awam.Bench/                    # bench / live / profile 基准与探针
├─ tools/Awam.Preview/                  # 无头确定性截图工具
├─ artifacts/                           # 最终截图、前后对比与基准文本、NativeAOT 发布输出
├─ LICENSE                              # MIT
├─ Directory.Build.props
└─ README.md
```

### 数据流

```text
Windows API / DemoSnapshotFactory
        │   (后台线程，默认 1 Hz；每 2 个 tick 做一次 GPU 重查询)
        ▼
WindowsSystemSampler / DemoSystemSampler ──► MonitorEngine
        │                                      ├─ HistoryStore.Append (值类型分块环形缓冲)
        │                                      ├─ CoreUsageHistory.Append
        │                                      └─ HistoryStore.AppendTop(BuildTopSet)
        ▼
MonitorSnapshot (不可变 record，ProcessInfo[] 含 GpuPercent)
        │  State<MonitorSnapshot>.Value = snapshot  (后台写入由 State 调度器投递到 UI 线程)
        ▼
AwamStore (State<T>：页面、查询、排序、选择、主题、弹窗、通知…)
        ▼
AwamApp 根组件（只订阅 页面/主题/弹窗/通知 等结构状态；根元素可聚焦并处理快捷键）
  ├─ HeaderView / NavView
  ├─ 当前页面组件（订阅所需状态子集；1 Hz 不重建 Shell）
  │    ├─ OverviewStrip / ProcessPage / PerformancePage / HistoryPage …
  │    └─ ChartRenderer (DrawingSurface) ── 指针移动只 InvalidatePaint，零 State 写入
  └─ FooterView
```

---

## AwAUI 验证结论

**正面**

- 纯 C# code-first（`AwAUIUseMarkup=false`）在 0.2.16 上能够独立完成完整桌面工具；对象初始化器 + 集合表达式写界面树可读、可重构。
- CSS Flex/Grid、变量、`:hover`、`:focus-within`、圆角、阴影足以复刻 Argus 风格；浅色主题仅切换 CSS 变量与图表调色板。
- `DrawingSurface` + `DrawingContext` 的 `FillRect` / 渐变 `FillPath` / `StrokePath` / `FillRoundRect` 自绘折线、面积、网格与十字线很自然；`DrawingSurfaceElement.InvalidatePaint()` 的零重建悬停路径工作正常。
- `Input` 受控输入、内建 `Button`、`Portal` 覆盖层、`State<T>` 后台写入调度、`GlobalStyleSheet`、根元素 `TabIndex + OnKeyDown` 键盘事件冒泡、`Ref<Element>.Focus()` 都按预期工作。
- `AwAUI.Headless` + `SoftwareRenderBackend` + `ManualUIClock` 的确定性渲染非常适合 CI 截图回归；本次 17 张页面截图与 12 个无头 Smoke 用例均基于它。
- NativeAOT 发布链路可用：`Awam.exe` 约 12.5 MiB，窗口句柄出现时间相对 JIT 约减少 61%，稳态 CPU 明显低于 JIT/Debug 版本。

**注意点 / 文档缺口**

1. 0.2.16 的 `ClassValue` / `StyleValue` 在 `AwAUI.UI` 命名空间（不是 `AwAUI.Css`）；安装到的 `awaui-csharp` 模板仍写 `ComponentStyleSheet`，实际应使用 `GlobalStyleSheet`，建议官方同步模板。
2. `DrawingSurface` 作为 replaced 元素需要**确定高度**：弹性容器内 `height: 100%` 曾导致高度 0（曲线不显示），显式像素高度（如 `.chart-h200`）正常；建议在自定义控件文档中作为首要注意事项。
3. NuGet 包未带手写组件的 Props 源生成器；本项目用 **Context + 无参子组件 + 静态投影方法** 规避手写 `PropsEqual/AdoptProps`，也在一定程度上减少了模板代码。
4. 同一元素上组件类（如 `card` 的 `flex-direction: column`）与布局覆写类（如 `about-hero`）合并时，覆写类必须显式写出 `flex-direction: row` 才会恢复横向；文档可补一个例子。
5. 列表行建议固定行高（进程行 32 px、系统行 38 px），否则两行文本/单行按钮混排会出现行高不一致。
6. 根元素键盘处理的可行模式：`Div { TabIndex = 0, Ref = _rootRef, OnKeyDown = ... }` + `OnMount` 聚焦 + `e.PreventDefault()`；子控件按键会冒泡到根组件处理。

---

## 后续改进方向（按性价比排序）

### P0 · 性能与采集深化

1. **把 GPU 重查询移到独立采集任务并做自适应采样**：默认前台 1 秒、最小化 5 秒；GPU 查询继续每 2 秒或按设备活动自适应，避免它落在进程采样关键路径上；前台/最小化/托盘状态切换采样间隔（Argus 已有类似策略）。
2. **事件驱动的进程增减 + 定期全量对账**：当前每帧全量 `NtQuerySystemInformation(SystemProcessInformation)` 是最大单段耗时（本机 5–10 ms）。可考虑 `GetProcesses`/WMI 事件只能做增量而开销更大，更现实的是把全量轮询移出 UI 关键路径并评估更低频的进程静态字段刷新（名称/优先级/线程数等可按 N 帧轮询，CPU/IO 仍每帧）。
3. **零拷贝快照 / 数组池**：剩余每帧约 56 KB 分配主要是一个 `ProcessInfo[]` 与 `TinySnapshot`；可评估双缓冲固定容量 struct 数组或分页数组 + 不可变视图，进一步减少 GC，但要保证 UI 读取一致性。
4. **PDH 核心查询进一步降本**：若环境允许，可评估 ETW 或 `DeviceIoControl` 仅读取磁盘/网卡字节（需更复杂的缓冲管理），并对比 PDH 的 2–3 ms 成本；对本项目而言当前 PDH 的稳定性和零分配已经足够。

### P1 · 功能复刻深化

1. **硬件传感器**：CPU 温度/封装功耗/每核频率、显卡核心温度与功耗（Argus 通过 PawnIO 与厂商寄存器表）；可先做可选 `LibreHardwareMonitorLib` 桥接验证 UI，再换原生驱动接口。
2. **历史持久化与导出**：将定长 `HistorySample` 写入本地二进制分片（按天分文件 + 时间索引），启动加载近 N 天；提供当前视图 CSV 导出（`StorageProvider.SaveFileAsync`）；压缩最忙进程快照的保留窗口。
3. **更完整的进程操作**：运行新任务（含可选运行身份）、重启 Windows 资源管理器、效率模式/EcoQoS、右键上下文菜单（Portal + 指针坐标）、列宽拖拽与列显隐持久化、进程图标（从可执行文件提取缓存，仍保持 NativeAOT 友好）。
4. **文件占用增强**：支持文件夹递归查询、窗口拖放（AwAUI `IWindowDragDropEvents` / `DragEvent`），并评估 NTFS USN/MFT 全盘反查（需要管理员权限与索引）。
5. **服务与启动项**：修改启动类型、服务恢复策略、驱动服务；读取启动文件夹与计划任务（`Task Scheduler` COM 或 XML）。
6. **连接与网络**：UDP/IPv6 断开（仅在系统 API 可用时）、按应用分组、逐进程网络吞吐（ETW 或网络驱动事件，成本较高，P2）。
7. **系统集成**：托盘图标 + CPU 悬浮读数、系统级全局热键（Ctrl+Alt+Esc 通过 `RegisterHotKey` 或 AwAUI 平台服务）、Mica 材质与系统强调色跟随、多语言资源、自动更新；均需在 NativeAOT 下验证依赖。

### P2 · 工程与测试

1. **真实指针/键盘事件的无头 UI 自动化**：通过 Headless Window 发送原始指针/键盘事件，断言点击表头排序、分组折叠、搜索过滤、快捷键切页与模态框确认；这会让 UI 回归从“渲染 Smoke”升级为“行为回归”。
2. **性能回归门禁**：CI 中固定运行 `Awam.Bench profile` 的分配指标（`B/sample` 必须为 0 或不超过预算）与无头渲染 0 诊断；耗时指标按机器基线滚动比较。
3. **发布流水线**：GitHub Actions 构建/测试/截图 artifact + NativeAOT 产物上传（win-x64，后续可扩展 win-arm64）；如未来接入安装器，再评估代码签名。
4. **可访问性与诊断**：为自定义画布补充可访问性文本摘要、快捷键冲突设置、诊断包导出（采样分段耗时、PDH 可用性、硬件摘要）以方便用户反馈。

### 持续跟踪 AwAUI 演进

- 关注后续版本是否提供手写组件 Props 源生成器、`DrawingSurface` 弹性尺寸改进、以及 `AwAUI.Headless` 更完整的交互测试宿主 API；这些会直接降低本项目的样板代码并增强自动化能力。

---

## 许可证与致谢

- **Awam 源码与文档**：MIT，见 [LICENSE](LICENSE)。
- **原始 Argus**：[Ray-lea/Argus](https://github.com/Ray-lea/Argus)，Rust + GPUI Kit，AGPL-3.0-or-later。Awam 是独立的 C# / AwAUI 复刻验证项目，非官方；不包含复制其源代码或图片资源。
- **AwAUI**：<https://awaui.com/>（文档入口：<https://awaui.com/docs/build-with-ai>、<https://awaui.com/llms.txt>）。
- 本项目使用的 NuGet 包及其许可证由各自作者提供（AwAUI 0.2.16、xUnit 等）；截图与基准结果均由本仓库代码生成。
