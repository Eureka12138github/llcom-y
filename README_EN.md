# LLCOM-Y

> ⚠️ **Unofficial personal build**
>
> Based on [**chenxuuu/LLCOM**](https://github.com/chenxuuu/llcom) (Apache-2.0).
> Original author: chenxuuu and upstream contributors.
> Maintained by [Eureka12138github](https://github.com/Eureka12138github/llcom-y) for personal learning and use.
> **Not the official version**; not affiliated with or endorsed by the original author.
> This is a standalone repository (no longer linked as a GitHub fork); upstream attribution and the Apache-2.0 license are unchanged.
> See [CHANGES.md](CHANGES.md) for changes relative to upstream.

[中文说明](/README.md)

![LLCOM-Y main window](image/shot-main.webp)

A serial port debugger with Lua scripting (personal refactor).

## Scope & risks (read first)

- Personal learning / personal-use project: the main goal was refactoring and everyday usability.
- **Not** an official upstream branch, and behavior may differ from the original.
- **Verified**: x64/x86 builds, 357 unit tests, serial send/receive and log display, send history, quick-send/timers, serial settings, keyboard shortcuts, config export/import, chart tool and 645 ASCII parsing.
- **Not fully regression-tested**: TCP/UDP/MQTT, WinUSB, serial monitor, online scripts, terminal mode. Most of these are inherited from upstream and were only refactored/deduplicated here, so regressions are possible.
- **DL/T 645-2007 tool**: framing, sending, address read, DI management and response parsing are implemented, and printable ASCII data can now be shown/copied directly; exception responses and write operations from different vendors should still be verified on site.
- **Not recommended for production or critical work.** Back up your settings; verify important operations against the original version.
- Maintenance is best-effort; issues are welcome but response time is not guaranteed.

## Features

- Serial send/receive with a configurable log (Abc/Hex per direction, font size, pause / lock / clear / save)
- Virtualized log list; log retention limit (50k entries / 32 MB payload by default; 2M chars in stream mode); multi-select copy and export to file
- Send history (limit 5~200, keyboard input, right-click direct send, one-click clear)
- Quick-send panel (10 pages, per-item timer; import / export / clear / SSCOM data import)
- **Chart tool**: legend / per-line visibility, time axis, wheel zoom regions, history slider, amplitude / interval / frequency measurement, adjacent-peak alignment, PNG/CSV export and copy PNG
- **DL/T 645-2007 meter tool**: frame builder, address read, write data, custom control code, DI management with import/export, main-log -33H, "send to main send box", and response parsing with direct printable-ASCII display/copy
- **Calculator**: HEX/DEC/OCT/BIN sync, bitwise operations, IEEE-754 float decoding (spaced hex and negative values), float → HEX, arithmetic, electrical conversion (DC / single-phase / balanced three-phase power with unit switching, PF -1~1 and cos/sin angle input, expression input, energy-power-time conversion)
- **Floating tool windows**: the thumbtack button next to the star pins the current tool as an always-on-top window (multiple tools can be pinned at once, page state is preserved, dock back to the sidebar anytime; e.g. use 645 parsing side by side with the calculator / encoding converter)
- **Keyboard shortcuts**: toggle port, focus send box, clear log, switch port, cycle common baud rates, open settings, `Alt+M` minimize, `F11` maximize/restore
- **Config export / import**: back up or migrate the whole `settings.json`
- **Multi-line log copy**: multi-select in packet mode + copy via `Ctrl+C` / context menu (with time and direction); the context menu also has "Copy this line"
- **Dark mode**: OpenCode-style dark palette, switch instantly with the 🌙/☀ icon at the bottom-right of the log area
- **Help window**: card-based chapters, table-of-contents jumps and Chinese/English guides
- Dedicated serial-settings tab (port / baud / data bits / parity / stop bits / encoding / auto-reconnect / RTS / DTR / open-close)
- Lua scripting via XLua (send/receive processing and standalone scripts; see [LuaApi.md](LuaApi.md))
- Community scripts: switch between upstream (chenxuuu) and this project (Eureka12138github); project scripts are saved to the right folder (no category labels in the UI) and can be submitted via Discussions
- Inherited tools: TCP/UDP/MQTT, WinUSB, serial monitor, encoding converter (see the risk note above)

## Screenshots

| Chart tool (light) | Quick send |
|---|---|
| ![Chart tool](image/shot-main.webp) | ![Quick send](image/shot-quick.webp) |

| Dark mode | Chart tool (dark) |
|---|---|
| ![Dark mode](image/shot-dark.webp) | ![Chart tool dark](image/shot-plot.webp) |

| 645 text parsing | Help |
|---|---|
| ![645 text parsing](image/shot-645.webp) | ![Help](image/shot-help.webp) |

![About](image/shot-about.webp)

## Download

- **Latest version**: `v2.0.0.6` (2026-11-28); **`v2.0.0.7` in preparation** (includes calculator fixes and electrical conversions, pinned tool floating windows, main-log scrolling/copy improvements, community-script import naming fixes, anonymous usage statistics (on by default, can be disabled in More settings) and Gitee release mirroring; statistics reporting has been verified, will be tagged soon, see [CHANGES.md](CHANGES.md))
- **Portable exe**: [GitHub Releases](https://github.com/Eureka12138github/llcom-y/releases) or [Gitee releases](https://gitee.com/eurekashadow/llcom-y/releases) (China mirror, synced automatically on tag builds) (`llcom-y-x64.zip` / `llcom-y-x86.zip`)
- **Auto-update**: x64 uses `autoUpdate.xml`, x86 uses `autoUpdate-x86.xml`; versions `2.0.0.3` and older require a one-time manual update to `2.0.0.4` or newer, after which auto-update works normally
- **CI snapshot**: [GitHub Actions](https://github.com/Eureka12138github/llcom-y/actions)
- **Upstream official version**: [chenxuuu/llcom](https://github.com/chenxuuu/llcom)

> This fork is not published on the Microsoft Store; the store app is the original author's build.

## Build

Requires .NET Framework 4.6.2 (reference assemblies come from NuGet) and the .NET SDK:

```powershell
dotnet build llcom\llcom.csproj -c Release -p:Platform=x64
dotnet build llcom\llcom.csproj -c Release -p:Platform=x86
dotnet test tests\llcom.Tests\llcom.Tests.csproj -p:Platform=x64
```

Output: `artifacts\Release\{x64|x86}\llcom-y.exe` (single file; managed dependencies are embedded by Costura).
The exe must be named `llcom-y.exe`; settings/scripts/logs live next to it (or in `%LOCALAPPDATA%\llcom\` for MSIX installs).

## Relationship to upstream

- Full upstream git history is preserved; licensed under **Apache-2.0** (see [LICENSE](LICENSE)).
- Original code copyright chenxuuu and contributors; modifications copyright Eureka12138github.
- Detailed changes: [CHANGES.md](CHANGES.md). Upstream release notes: the original project's Releases.
- Auto-update now checks **this project's GitHub Releases** (can be disabled); hot-fix (`hotfix.lua`) and crash reports remain disabled, so nothing is sent to the original author's servers.
- Upgrading from v2.0.0.1 (`llcom.exe`) to 2.0.0.2 requires a one-time manual download because the executable is renamed to `llcom-y.exe`; auto-update works normally afterwards.

## Development & docs

- `docs/`: architecture, maintenance, test checklist and plans; start at [docs/README.md](docs/README.md).
- `tests/llcom.Tests`: xUnit tests.
- Layout: `ViewModels/`, `Services/`, `Model/`, `Pages/`, `LuaEnv/`.

## License & credits

- **Apache-2.0**; original copyright `Copyright 2021 chenxuuu`, modifications `Copyright 2026 Eureka12138github`.
- Thanks to [chenxuuu](https://github.com/chenxuuu) and all [upstream contributors](https://github.com/chenxuuu/llcom/graphs/contributors).
- Third-party: xLua, AdonisUI, AvalonEdit, LibUsbDotNet, Costura.Fody.
