# WinUSB 小工具调研笔记：为什么会有它、什么时候会用到

> 状态：调研记录（2026-12-29），只读代码与 git 历史，**未改代码**。
> 相关代码：`llcom/Pages/WinUSBPage.xaml`、`llcom/Pages/WinUSBPage.xaml.cs`、`llcom/Services/Tooling/ToolCatalog.cs`、`llcom/DefaultFiles/user_script_run/channel-demo.lua`。
> 上游历史：`45704a9`（2022-11-11 `add: winusb数据读写功能`）、`61ed8ff`（商店版禁用）、`a2496a8`（2023-05-29 `fix: WinUSB功能不能正常用的问题`）、`fa9d94a`（2023-05-29 `add: winusb与通用消息通道的适配`）。

## 1. 一句话结论

LLCOM 的 WinUSB 小工具是原作者为**自定义 USB 固件**留的“原始端点收发调试口”，不是通用的 USB 转串口工具。日常串口、DL/T 645、Modbus 调试**完全用不到**；如果设备是普通的 USB 转串口或虚拟串口，应该用串口页，WinUSB 列表为空是正常现象。

## 2. 先分清：USB 转串口 vs 自定义 USB 设备

很多单片机项目并不是只有“USB 转串口”一种接法：

| 方式 | 电脑上看到什么 | 单片机侧在做什么 | LLCOM 里用什么 |
|---|---|---|---|
| 外置 USB 转串口（CH340 / CP2102 / FT232） | 一个 COM 口 | 单片机只发普通串口（UART），外置芯片负责翻译成 USB | 串口页 |
| MCU 原生 USB 虚拟串口（USB CDC） | 一个 COM 口 | 单片机程序模拟串口，免外置芯片 | 串口页 |
| 厂商自定义 USB 设备（WinUSB） | **没有 COM 口**，显示为 WinUSB 设备或厂商自定义名称 | 单片机直接按 USB 规则收发整包数据（Bulk 端点） | 专用软件，或 LLCOM 的 WinUSB 页 |
| HID / U 盘 / 音频 / 摄像头 / DFU 等标准类 | 各自的标准设备类别 | 按对应 USB 类规范实现 | 对应专用工具（WinUSB 页不适用） |

几个名词的通俗理解：

- **固件**：写在单片机里、控制它行为的程序。
- **WinUSB**：Windows 自带的一个通用 USB 驱动。装上它后，普通应用程序可以直接和设备约定的端点收发原始数据包，不需要专门写内核驱动。
- **端点（Endpoint）**：USB 的“收件箱 / 发件箱”。IN 端点是设备 → 电脑，OUT 端点是电脑 → 设备。
- **WCID / Microsoft OS 描述符**：设备固件里带的一段“提示”，让 Windows 自动给它装 WinUSB，从而看起来“免驱”。
- **接口类 0xFF（VendorSpec）**：USB 设备自我介绍“我是厂商自定义设备”，不属于串口、键鼠、U 盘等标准类别。

类比：USB 转串口是给单片机配个“翻译官”，对电脑说“我是串口”，所以串口助手都能连；自定义 USB 是单片机自己按 USB 规则开了收发信箱，电脑必须用 WinUSB 这类通用方式才能和它对话。

### 为什么不都用 USB 转串口？

大多数普通场景（AT 指令、日志打印、645 抄表、Modbus、低速传感器数据）用 USB 转串口或 USB CDC 最省事。只有在以下需求下才会走自定义 USB：

1. **省成本 / 省板子面积**：芯片本身带 USB，再加 CH340 就多一颗芯片和外围器件。
2. **更快、延迟更低、按包收发**：原生 USB 批量传输速率通常高于常见 USB 转串口芯片，且没有波特率和串口帧格式限制。
3. **一个 USB 口干多件事**：USB 复合设备可以同时提供多个接口，例如“串口 + U 盘 + 调试器”（DAPLink 就是典型例子）。
4. **必须使用非串口的 USB 功能**：模拟键盘鼠标（HID）、U 盘拖拽烧录（MSC）、DFU 升级、网页 WebUSB 控制、调试器 CMSIS-DAP 等。

## 3. 原作者当初为什么要加它

公开仓库没有直接写明“面向哪台设备”，但代码和历史留了比较清楚的证据链：

1. **作者背景**：chenxuuu 或是 LuatOS / 合宙生态的核心开发者，仓库里的 netlab 公网 Socket、LuaTask 移植、社区脚本等都服务于这套嵌入式生态。
2. **时间线集中**：2022-11-09 至 11 连续折腾 libusb、USB 变动事件，11-11 加上 WinUSB 页；2023-05-29 一次性修正 WinUSB 并紧接着加入 Lua 通用通道（`fa9d94a`，与修复只隔 10 分钟）。
3. **第一版很粗糙**：只取第一个配置、Interface 索引手填，注释写着“懒得很，懒得写了，等大家贡献代码”；也从未写进上游 README 功能列表和帮助说明。这更像“给自己顺手做的调试口”，不是面向大众的正式功能。
4. **2023 年修复说明了目标设备类型**：加入 `interfaceInfo.Class != ClassCode.VendorSpec`（注释为“判断是否为 winusb 设备”），自动收集 Bulk 端点，并执行 `ResetDevice → TryOpen → SetConfiguration(1) → ClaimInterface → SetAltInterface(0)`。这正是“厂商自定义接口 0xFF + WinUSB 驱动 + Bulk 端点”的自定义 USB 设备。
5. **关键线索**：`channel-demo.lua` 的示例 `apiSend("winusb", string.char(0,4))` 中，`0x00 0x04` 正好是 **CMSIS-DAP 协议的 `DAP_Info` 命令（0x00）+ 固件版本信息 ID（0x04）**。而合宙 Air32F103 的 DAPLink V2 模式正是“厂商自定义接口 0xFF + WinUSB Bulk 端点”的 CMSIS-DAP 设备。作者很可能在调试 DAPLink V2 / 同类 WinUSB 固件时用它发原始协议包、验证端点。

> 推断边界：以上只能确定“面向 WinUSB 自定义 Bulk 设备、作者自用调试”这个定位；“就是为 DAPLink 加的”属于高概率推断，仓库中没有明确文字说明。

## 4. 以后什么情况下可能会用到

### 4.1 自研 USB 数据采集盒 / 测试治具

例：给电表做测试工装，板子用自带 USB 的 STM32 / Air32，采集多路电压电流并快速传给电脑。固件走原生 USB 自定义 Bulk 通道，插上电脑后没有 COM 口。

在还没写专门上位机前，可以用 LLCOM WinUSB 页发“开始采集 / 停止 / 读版本”等命令（Hex 或文本），看返回的原始字节，再用 Lua 脚本做定时、解析和记录。

注意：如果工装用的是 CH340，那直接用串口页即可，不需要本工具。

### 4.2 DAPLink V2 / CMSIS-DAP 验证

DAPLink 类似 ST-Link / J-Link，用于给 ARM 单片机烧录和调试；V1 用 HID，速度较慢，V2 改用 WinUSB 自定义 Bulk 接口提速。CMSIS-DAP 是它和 Keil / PyOCD / OpenOCD 之间的协议。

LLCOM 只用来“验证 USB 通道和协议包”：例如手发 `00 04` 查询固件版本；**真正的烧录调试仍用 Keil / PyOCD / OpenOCD**。不做调试器的话用不上。

### 4.3 WebUSB / WCID 免驱设备

一些开发板（如 ESP32-S3、RP2040、Air32 DAPLink）支持在 Chrome / Edge 网页里直接烧录或配置，这就是 WebUSB。Windows 上浏览器只能访问绑定 WinUSB 的厂商自定义设备；固件带 WCID / Microsoft OS 描述符时 Windows 会自动绑定，看起来免驱。

当网页认不到板子时，可用 WinUSB 页确认设备是否被枚举、端点是否能返回数据，相当于“USB 信号检测笔”。

### 4.4 工业仪器里的厂商自定义 USB 接口

例：USB 逻辑分析仪、USB 采集卡、光谱仪、部分检测仪器的自定义控制盒。设备管理器里没有 COM 口，通常显示为 WinUSB 设备或厂商名称，一般配厂家软件。

LLCOM 适合这些情况：手上有协议文档，需要直接发原始命令 / 看原始返回；厂家软件缺少自动化接口，想用 Lua 做简单批量测试；排查老设备 USB 通道是否正常。没有协议文档、或设备是 U 盘 / 摄像头 / HID 时，WinUSB 页帮不上忙。

### 4.5 永远不会用到它的场景

- CH340 / CP2102 / FT232、USB CDC 虚拟串口 → 串口页；
- HID 键鼠 / HID 仪器（接口类 0x03）→ 专用 HID 工具；
- U 盘（0x08）、摄像头（UVC）、音频（UAC）、DFU（0xFE）等 → 各自专用工具；
- 日常 645 抄表、RS-485、Modbus 调试 → 与它无关。

判断口诀：**不是 COM 口 + 接口类 0xFF + 已绑定 WinUSB + 有 Bulk IN/OUT 端点 + 你知道协议字节**，才轮到它。

## 5. 在 LLCOM 里怎么用

1. 插好设备，确认它已经绑定 WinUSB（固件 WCID 自动绑定，或用 Zadig 等工具把驱动改为 WinUSB，而不是 CH340 / usbser / HID 等）。
2. 打开 WinUSB 页，点「刷新设备」。
3. 在下拉框选择设备（显示接口名、VID、PID、Interface、序列号）。
4. 选择「入端点」（IN，设备 → 电脑，界面读取用）和「出端点」（OUT，电脑 → 设备，界面写入用）。
5. 点「打开」，在发送框输入内容（可勾 Hex）点「发送」。
6. **收发记录不在本页显示**，而是打到主窗口主日志，前缀为 `🔌 WinUSB: ...`。把 WinUSB 页钉成悬浮窗时，接收结果仍需看主窗口主日志。
7. Lua 脚本可把 WinUSB 当通用通道用：`apiSetCb("winusb", function(data) ... end)` 接收、`apiSend("winusb", data)` 发送（示例见 `llcom/DefaultFiles/user_script_run/channel-demo.lua` 第 62–66 行）；未连接时 `apiSend` 返回 `false`。

## 6. 筛选规则与边界（当前实现）

`WinUSBPage.GetUsbList()` 的规则：

- 只枚举 libusb 能 `TryOpen()` 的设备（Windows 上通常意味着设备已绑定 WinUSB 兼容驱动）；
- 只取每个设备的第一个配置（`Configs[0]`）；
- 只保留接口类为 `ClassCode.VendorSpec`（0xFF）的接口；
- 跳过既没有 IN 也没有 OUT 端点的接口。

因此：

- CH340 / CP2102 / FT232、CDC 虚拟串口、HID、U 盘、摄像头、DFU 等标准类设备**不会出现**；
- 即使是 0xFF 接口，如果绑定的是 libusbK / libusb-win32 / 厂商专用驱动而不是 WinUSB，也可能不显示；
- 反过来，某些绑定 WinUSB 的标准类设备也会被这条 0xFF 过滤规则挡住（这是面向自定义固件的简化判断）；
- 设备热插拔不会自动刷新列表，需要手动点「刷新设备」；
- 微软商店（MSIX）版本在代码中被明确禁用该功能。

## 7. 代码现状与已知问题（仅记录，未修改）

继承自上游，整体可用但比较粗糙：

- **列表为空没有任何提示**：首次打开只看到空白下拉框，页内也没有“需要 WinUSB 驱动 / 仅列出厂商自定义接口”的说明；帮助窗口只有一句话。
- **单向端点设备有崩溃风险**：连接时 `(ReadEndpointID)UsbInComboBox.SelectedItem` / `(WriteEndpointID)UsbOutComboBox.SelectedItem` 直接对可能为 `null` 的 `SelectedItem` 拆箱，设备只有 IN 或只有 OUT 端点时会抛 `NullReferenceException`。
- **接口索引边界判断笔误**：`if (interfaceList.Count < target.Interface - 1) continue;` 基本起不到保护作用（应为 `target.Interface >= interfaceList.Count` 之类）。
- **连接流程无重试**：`ResetDevice()` 后立即 `TryOpen()`，个别设备重枚举慢时可能偶发打开失败。
- **Lua 发送队列缺少加锁**：注册的发送回调直接 `toSendBuffer.Add(data)`，发送线程和界面发送处则使用 `lock (toSendBuffer)`，存在轻微并发风险。
- **日志位置**：只写主日志，钉成悬浮窗时不能在本页直接看接收。
- 未做回归验证：`docs/03-test-checklist.md` 中只有“WinUSB：列表刷新、连接/断开、收发（无设备时至少不崩溃）”一项。

如果后续要改进，按性价比排序建议：

1. **P0 文档/体验**：页内补一句用途与前置条件说明、空列表提示（以及帮助窗口补全说明）。
2. **P1 健壮性**：连接前校验 IN/OUT 端点非空并提示；修正接口索引判断；给 Lua 发送队列加锁。
3. 不建议删除该工具：保留成本低，对少部分自定义 USB 设备是无可替代的轻量调试口；不熟悉时忽略即可。
