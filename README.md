# LLCOM-Y

> ⚠️ **非官方个人维护版**
>
> 基于 [**chenxuuu/LLCOM**](https://github.com/chenxuuu/llcom)（Apache-2.0）修改而来。
> 原作者：chenxuuu 及[上游贡献者](https://github.com/chenxuuu/llcom/graphs/contributors)。
> 由 [Eureka12138github](https://github.com/Eureka12138github/llcom-y) 个人学习与自用维护，
> **不是官方版本**，与原作者无隶属关系，也不代表原作者背书。
> 本仓库为独立仓库（不再以 GitHub fork 形式关联）；上游署名与 Apache-2.0 许可保持不变。
> 相对上游的改动见 [CHANGES.md](CHANGES.md)。

[English readme click here](/README_EN.md)

![LLCOM-Y 主界面](image/shot-main.webp)

可运行 Lua 脚本的串口调试工具（个人重构版）。

## 项目定位与风险（请先读）

- 这是一个**个人学习 / 自用**项目：主要目的是练习重构，并把自己日常用的串口工具调顺手。
- **不是**上游官方分支，也不保证与原版行为完全一致。
- **已验证**：x64 / x86 构建、357 个单元测试、串口收发与日志显示、发送记录、快捷发送 / 定时、串口设置、快捷键、配置导出 / 导入、曲线工具和 645 ASCII 解析等日常路径。
- **未完整回归**：TCP / UDP / MQTT / WinUSB / 串口监听 / 在线脚本 / 终端模式等「小工具」部分。它们大多继承自上游，本版本主要做了重构与去重，**可能存在回归**。
- **DL/T 645-2007 工具**已实现组帧、发送、读地址、DI 管理与响应解析，并新增可打印 ASCII 文本直接显示 / 复制；不同厂家的异常应答和写操作仍建议在现场确认。
- 因此**不建议用于生产或关键任务**。使用前请备份配置；重要操作建议先在原版上确认。
- 维护是「按需」的，不保证及时修复；欢迎提 Issue，但不承诺响应时间。

## 功能

- 串口收发、收发日志（发送 / 接收分别切换 Abc/Hex、字号可调、暂停 / 锁定 / 清空 / 保存）
- 日志列表虚拟化；日志保留上限（默认 5 万条 / 32 MB 负载；流式模式 200 万字符）；支持多选复制与导出为文件
- 发送记录（上限 5~200、键盘输入、右键直接发送、一键清空）
- 快捷发送（10 页、每行独立定时；支持导入 / 导出 / 清空 / SSCOM 数据导入）
- **曲线工具**：图例 / 单线显示、X 轴时间、滚轮分区缩放、历史滑块、幅值 / 间隔 / 频率测量、相邻峰对齐、PNG/CSV 导出、复制 PNG
- **DL/T 645-2007 电表工具**：组帧 / 读地址 / 写数据 / 自定义控制码、DI 管理与导入导出、主日志减 33H、帧预览发送到主发送框、应答解析直接显示并复制可打印 ASCII 文本
- **计算器**：HEX/DEC/OCT/BIN 同步、位运算、IEEE-754 浮点解析（支持带空格 Hex 与负数）、十进制浮点 → HEX、四则运算、电参数换算（直流 / 单相 / 三相平衡功率与单位切换，PF 支持 -1~1 及 cos/sin 角度输入，输入框支持四则运算，电能-功率-时间互换）
- **小工具悬浮窗**：星标右侧的图钉按钮可把当前小工具固定为始终置顶的独立窗口，可同时固定多个、保留页面状态，随时收回侧边栏（645 解析结果与计算器 / 编码转换可并排使用）
- **常用快捷键**：开关串口、聚焦发送框、清空日志、切换串口、切换常用波特率、打开设置、`Alt+M` 最小化、`F11` 最大化/还原
- **配置导出 / 导入**：整份 `settings.json` 的备份与迁移
- **日志多行复制**：分包列表多选 + `Ctrl+C` / 右键复制（含时间与方向），右键还可「复制此行」
- **深色模式**：OpenCode 风格深色调色板，日志区右下角 🌙/☀ 图标即时切换
- **帮助窗口**：卡片式章节、目录跳转和中文 / 英文使用说明
- 串口设置独立标签页（端口 / 波特率 / 数据位 / 校验位 / 停止位 / 编码 / 自动重连 / RTS / DTR / 开关）
- 基于 XLua 的 Lua 脚本（发送 / 接收处理、独立运行；接口见 [LuaApi.md](LuaApi.md)）
- 社区脚本：官方（chenxuuu）/ 本项目（Eureka12138github）来源切换；本项目脚本按保存位置下载到对应目录（界面不显示分类标签），并可在 Discussions 投稿
- 继承自上游：TCP / UDP / MQTT / WinUSB / 串口监听 / 编码转换等工具（见上方风险说明）

## 截图

| 曲线工具（浅色） | 快捷发送 |
|---|---|
| ![曲线工具](image/shot-main.webp) | ![快捷发送](image/shot-quick.webp) |

| 深色模式 | 曲线工具（深色） |
|---|---|
| ![深色模式](image/shot-dark.webp) | ![曲线工具深色](image/shot-plot.webp) |

| 645 文本解析 | 使用说明 |
|---|---|
| ![645 文本解析](image/shot-645.webp) | ![使用说明](image/shot-help.webp) |

![关于](image/shot-about.webp)

## 下载

- **最新版本**：`v2.0.0.6`（2026-11-28）；**`v2.0.0.7` 准备中**（已含计算器修复与电参数换算、小工具悬浮窗、主日志滚动与复制改进、社区脚本导入命名修正、匿名使用统计（默认开启，可在「更多设置」关闭）、Gitee 发行版同步发布；统计上报已验证，待打 tag 发布，改动见 [CHANGES.md](CHANGES.md)）
- **exe 便携版**：从 [GitHub Releases](https://github.com/Eureka12138github/llcom-y/releases) 或 [Gitee 发行版](https://gitee.com/eurekashadow/llcom-y/releases)（国内镜像，tag 发布后自动同步）下载（`llcom-y-x64.zip` / `llcom-y-x86.zip`）
- **自动更新**：x64 读取 `autoUpdate.xml`，x86 读取 `autoUpdate-x86.xml`；`2.0.0.3` 及更早版本需手动更新一次到 `2.0.0.4` 或更高，之后自动更新正常
- **CI 快照**：[GitHub Actions](https://github.com/Eureka12138github/llcom-y/actions)
- **上游官方版本（原作者）**：[chenxuuu/llcom](https://github.com/chenxuuu/llcom)

> 本仓库不发布到微软商店；商店里的 LLCOM 是原作者版本。

## 构建

需要 .NET Framework 4.6.2（由 NuGet 参考程序集提供，无 Dev Pack 也可构建）与 .NET SDK：

```powershell
dotnet build llcom\llcom.csproj -c Release -p:Platform=x64
dotnet build llcom\llcom.csproj -c Release -p:Platform=x86
dotnet test tests\llcom.Tests\llcom.Tests.csproj -p:Platform=x64
```

产物在 `artifacts\Release\{x64|x86}\llcom-y.exe`（单文件，托管依赖由 Costura 嵌入）。
运行约束：exe 必须叫 `llcom-y.exe`；配置 / 脚本 / 日志默认写在程序目录（MSIX 安装时在 `%LOCALAPPDATA%\llcom\`）。

## 与上游的关系

- 本项目继承上游完整 git 历史，许可证为 **Apache-2.0**（见 [LICENSE](LICENSE)）。
- 原始代码版权归 chenxuuu 及贡献者；本版本的修改部分版权归 Eureka12138github。
- 相对上游的详细改动见 [CHANGES.md](CHANGES.md)；上游更新记录见原项目 Releases。
- 自动更新改为检查**本项目的 GitHub Releases**（启动时可开关）；热更新与崩溃上报仍关闭，不会向原作者发送任何数据。
- 从 v2.0.0.1（`llcom.exe`）升级到 2.0.0.2 时因可执行文件更名为 `llcom-y.exe`，请手动下载/替换一次；之后的自动更新正常。

## 开发与文档

- `docs/`：架构、维护、测试清单、发布与改进计划；入口见 [docs/README.md](docs/README.md)。
- `tests/llcom.Tests`：xUnit 单元测试。
- 架构：`ViewModels/`（界面逻辑）、`Services/`（服务）、`Model/`（模型）、`Pages/`（工具页）、`LuaEnv/`（Lua 引擎）。

## 许可与致谢

- 采用 **Apache-2.0**；原始版权 `Copyright 2021 chenxuuu`，修改部分 `Copyright 2026 Eureka12138github`。
- 感谢原作者 [chenxuuu](https://github.com/chenxuuu) 与所有[上游贡献者](https://github.com/chenxuuu/llcom/graphs/contributors)。
- 第三方项目：xLua、AdonisUI、AvalonEdit、LibUsbDotNet、Costura.Fody。
