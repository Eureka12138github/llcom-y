# 使用统计接入计划：百度统计路线 A（Vercel 静态页 + 隐藏 WebBrowser）

> 状态：**已实现并验证（2026-12-29）**：统计页已部署到 `https://llcom-stats.eurekax.space/`，客户端已接入隐藏 `WebBrowser`、`UsageStatsService`、仅 Release、`usageStats` 开关（默认开，位于「更多设置」）；百度统计已收到访问且 `?v=2.0.0.7` 可按受访页面区分；已随 `v2.0.0.7` 发布。**2026-12-30 完成无感体验加固**（延迟 4 秒、无网络跳过、按需创建隐藏 WebBrowser、25 秒看门狗、窗口关闭清理）。
> 记录：2026-12-17 计划，2026-12-29 完成承载页与客户端实现，2026-12-30 完成无感体验加固。
> 相关：[05-next-steps.md](05-next-steps.md)（发布前待办）、[09-github-publish-plan.md](09-github-publish-plan.md)（安全审计表）、[privacy-policy.md](../privacy-policy.md)。

## 1. 背景与目标

- 目标：能看到 **使用人数（近似）、启动次数、大范围地区（国家 / 省份）**；**下载量**继续用 GitHub Releases 的 `download_count` 看，不依赖百度统计。
- 不关心用户个人使用隐私：不采集串口数据 / 内容，不生成设备标识，只做一次启动页面上报；报表仅维护者登录百度统计后台可见。
- 原版 LLCOM 曾在主窗口用隐藏 IE `WebBrowser` 加载 `https://llcom.papapoi.com/tongji.html?{版本}` 上报百度统计（站点 ID 属于原作者账号），本项目在 `2.0.0.0` 移除了启动统计。git 历史：`3485e45`（2019-11-01 引入 `bdtj.html`）、`a6d3284`（2022-11-08 命名 `TongjiWebBrowser` 并带版本参数）、`4e23383`（2026-10-17 删除）。
- 为什么选路线 A：已有 Vercel 账号与个人博客域名，能托管多数网络可达的统计承载页；客户端改动最小，不需要自建后端 / 数据库；百度统计免费、报表开箱即用。
- **绝不复用**原作者的 `papapoi.com/tongji.html` 与 site id `8b2cebf43cf94b61e722e3a25d0e2130`（数据只会进原作者账号）。

## 2. 能力与口径

| 指标 | 来源 | 说明 |
|---|---|---|
| 启动次数 PV | 百度统计 | 每次启动 Release 版上报一次页面浏览 |
| 使用人数 UV / IP 数 | 百度统计 | 按浏览器 cookie 去重的近似值：同机多次启动算 1 个，重装 / 清 cookie 会重复计 |
| 大范围地区 | 百度统计（IP 推断） | 国家 / 省份，可能到城市 |
| 版本分布 | 百度统计「受访页面」 | 统计页 URL 带 `?v=版本号`，按 URL 参数区分各版本启动量 |
| 系统环境 / 新老访客 / 时段 / 实时访客 | 百度统计 | 辅助参考 |
| 下载次数 | GitHub Releases API `download_count` | 不需要客户端统计；可加 shields.io 徽章；Gitee 发行版页面看附件下载 |
| 活跃度代理 | `autoUpdate.xml` 下载次数 | 客户端自动更新检查会拉取该清单 |

拿不到的：精确人数、下载人数（统计侧）、停留时长 / 在线人数（隐藏页只加载一次）。

> 实测基线（2026-12-17，GitHub Releases API）：`v2.0.0.6` x64.zip=3、x86.zip=1、autoUpdate.xml=21；`v2.0.0.5` autoUpdate.xml=132；Gitee 当时尚无发行版。

## 3. 方案概览

- **承载页**：部署在 Vercel 的静态页面，建议独立子域名（如 `llcom-stats.你的域名`），只放一段百度统计脚本的 `index.html`，加 `noindex`，页面无任何可见内容。独立子域名可避免与博客自身流量混在一起（百度统计的地域分布 / 系统环境无法按页面单独筛选，独立站点数据最干净）。
- **仓库内位置（2026-12-17 已建）**：`llcom-stats/index.html` + `llcom-stats/README.md`；复用 `llcom-y` 仓库，在 Vercel 新建独立项目并把 Root Directory 设为 `llcom-stats`。`build.yml` 已将 `llcom-stats/**` 加入 `paths-ignore`，仅改统计页不触发应用构建。
- **承载页已就绪（2026-12-29）**：`https://llcom-stats.eurekax.space/` 已通过 Vercel 部署并绑定阿里云 CNAME（`5435dd5953bd6d29.vercel-dns-017.com`），HTTPS 返回 200；`index.html` 已填入百度统计 site id。
- **客户端（2026-12-30 加固后）**：不在 XAML 中常驻 `WebBrowser`；`Window_Loaded` 异步初始化完成（`MainGrid.IsEnabled = true`）后调用 `UsageStatsService.ScheduleReport(MainGrid, Tools.Global.setting.usageStats)`。仅 Release、设置开启且存在已连接网络接口时才上报：
  - 延迟 4 秒（`DispatcherTimer`，`Background` 优先级）再复查开关与 `NetworkInterface.GetIsNetworkAvailable()`；离线（或检查异常）直接跳过，不创建 IE 控件。
  - 复查通过后按需创建 `Visibility=Collapsed`、不可聚焦、不参与命中的 `WebBrowser` 加入根 Grid 并设置 `Source`；同时启动 25 秒看门狗，到期或主窗口关闭时从 Grid 移除并 `Dispose`。
  - 全程不等待网络结果、不显示任何 UI、异常静默；Debug 构建或设置关闭时入口即返回，不创建定时器或 IE 控件。
  - 百度统计的 `hm.js` 支持 IE 内核；Vercel 自带的 Web Analytics 使用现代 ES module 脚本，IE 内核无法执行，不能用作承载页。
  - 仅 Release 构建上报（Debug 判定为真时跳过），避免开发调试污染统计。
- **报表**：只有登录维护者自己的百度统计后台（tongji.baidu.com）可见；承载页公开的只是一个空页面，源码里的 site id 无法用于查看任何报表。

## 4. 维护者操作步骤（用户侧）

1. 登录 https://tongji.baidu.com（百度账号，需手机号验证）。
2. 确定统计站点地址（推荐独立子域名，例如 `llcom-stats.<你的域名>`）：在 Vercel 项目 Settings → Domains 添加，按提示到域名服务商加 CNAME。
3. 百度统计后台「管理 → 网站列表 → 新增网站」：
   - 网站域名：`llcom-stats.<你的域名>`（不带协议与路径；保存后不要随意改）
   - 网站首页：`https://llcom-stats.<你的域名>/`
   - 网站名称：如 `LLCOM-Y 客户端`
4. 复制给出的统计代码，记下 `hm.js?` 后面的 32 位 site id；用下方模板部署统计页到 Vercel。
5. 百度统计「代码安装检查」输入 `https://llcom-stats.<你的域名>/`，看到「代码安装正确」即可（数据通常 20 分钟 ~ 几小时内开始出现）；若提示需要验证站点归属，把 `baidu_verify_xxx.html` 放到同一静态目录重新部署。

统计页模板（占位符替换成自己的 site id）：

```html
<!DOCTYPE html>
<html lang="zh-CN">
<head>
  <meta charset="UTF-8">
  <meta name="robots" content="noindex,nofollow">
  <title>LLCOM-Y stats</title>
  <script>
    var _hmt = _hmt || [];
    (function() {
      var hm = document.createElement("script");
      hm.src = "https://hm.baidu.com/hm.js?你的32位siteid";
      var s = document.getElementsByTagName("script")[0];
      s.parentNode.insertBefore(hm, s);
    })();
  </script>
</head>
<body></body>
</html>
```

## 5. 需要维护者提供的信息

1. 最终统计页 URL（如 `https://llcom-stats.<你的域名>/`）
2. 百度统计 site id（或完整统计代码）
3. 博客项目形态（静态 HTML / Next.js / VitePress / Hexo 等）与部署方式；统计页放在哪（独立子域名项目，或博客项目内的 `tongji.html`）
4. 是否增加「匿名使用统计」设置开关（默认开、可关；建议加）
5. 版本归属：已确定并入 `v2.0.0.7`，统计就绪后再打 tag 发布
6. Debug 构建是否上报（建议仅 Release）

## 6. 客户端与仓库改动清单（已实施：2026-12-29；2026-12-30 无感加固）

| 文件 | 改动 |
|---|---|
| `llcom/View/MainWindow.xaml` | 2026-12-29 根 Grid 末尾曾恢复隐藏控件 `<WebBrowser Name="TongjiWebBrowser" Visibility="Collapsed" />`；2026-12-30 移除常驻控件，根 Grid 作为按需挂载宿主 |
| `llcom/View/MainWindow.xaml.cs` | `Window_Loaded` 异步初始化流程里调用 `UsageStatsService.ScheduleReport(MainGrid, Tools.Global.setting.usageStats)`（不等待、不阻塞启动）；`MainWindow_Closing` 调用 `UsageStatsService.Shutdown()` 释放定时器与隐藏控件 |
| `llcom/Services/UsageStatsService.cs`（新建） | 统计 URL 拼装（纯函数可单测）、`ShouldReport`（开关/非 Debug/网络可用）、`ScheduleReport`（延迟 4 秒复查设置与网络后按需创建隐藏 `WebBrowser`）、25 秒看门狗与 `Shutdown`（移除并 `Dispose`，可重复调用） |
| `llcom/Model/Settings.Display.cs` + `Services/ProfileInitializer.cs`（仅加开关时） | 新增 `usageStats` 设置（默认 `true`，旧配置兼容） |
| `llcom/View/SettingWindow.xaml`（仅加开关时） | 在「更多设置」的「更多串口设置」页加「匿名使用统计」复选框及 Tooltip 说明（原误放关于页，已移回设置） |
| `i18n/messages.json` → `llcom/languages/*.xaml` | 新增 1–2 条中英文案，运行 `scripts/generate-i18n.ps1` 并 `-Check` |
| `privacy-policy.md` | 改为：启动时经本项目统计页向百度统计上报一次页面访问（含版本号，地区由 IP 推断），报表仅维护者登录百度统计后台查看；可关闭（若加开关）；其余不变 |
| `docs/09-github-publish-plan.md` | 安全审计表「启动统计」行更新为：项目自有百度统计站点（非原作者） |
| `README.md` / `README_EN.md`、`CHANGES.md`、`docs/improvements/README.md`、`docs/17-improvements-plan.md` | 同步描述与变更记录；发布时更新 `CHANGES.md` 的 2.0.0.7 段落与日期 |
| `tests/llcom.Tests/` | 对统计 URL 拼装（基础 URL + 版本）写单测；新增 `UsageStatsServiceTests` 10 个用例（2026-12-30 增加网络可用性、延迟/超时范围、`Shutdown` 幂等 3 个用例），总测试数 350 → 357 → 360 |

实现记录：`UsageStatsService` 使用固定地址 `https://llcom-stats.eurekax.space/` 与 `?v=版本号`；`ShouldReport(settingEnabled, isDebugBuild)` 纯函数判断，仅 Release 且开关开启时上报；`Window_Loaded` 在 `MainGrid.IsEnabled = true` 后调用，失败通过 `Logger.Swallowed` 记录且不阻塞启动。i18n 新增 `SettingUsageStats` / `SettingUsageStatsTip`（581 → 583 key；原 `AboutUsageStats*` 已随复选框移到「更多设置」重命名）。

2026-12-30 无感加固记录：`ReportDelay = 4s`、`NavigationTimeout = 25s`；`ScheduleReport` 在 `Window_Loaded` UI 可用后安排 `DispatcherTimer(DispatcherPriority.Background)`，到点复查 `Tools.Global.setting.usageStats` 与 `NetworkInterface.GetIsNetworkAvailable()`（异常按离线处理），不满足直接 `Shutdown()`；满足才动态创建隐藏 `WebBrowser` 加入 `MainGrid` 并启动看门狗，超时或 `MainWindow_Closing` 时从 Grid 移除并 `Dispose`。Debug 构建或设置关闭时入口即返回，不创建定时器或 IE 控件。

## 7. 数据查看方式（接入后）

登录 https://tongji.baidu.com → 选择统计站点：

- **网站概况 / 实时访客**：今日 / 昨日 PV（启动次数）、UV（近似使用人数）、IP 数
- **访客分析 → 地域分布**：国家 / 省份
- **访问分析 → 受访页面**：URL 带版本号，查看各版本启动量
- 下载量：GitHub Releases 页面或 API `download_count`；可选给 README 加 shields.io 徽章（`img.shields.io/github/downloads/Eureka12138github/llcom-y/total`）；Gitee 发行版页面看附件下载

## 8. 注意点与风险

1. **统计口径**：每次启动上报一次页面浏览；UV 按 IE 内核 cookie 去重（同机多次启动算 1 个，重装 / 清 cookie 会重复计）；统计侧没有下载量。
2. **独立子域名**：若直接用博客域名，地域分布 / 系统环境无法单独筛出客户端，推荐独立子域名。
3. **国内可达性**：承载页走 Vercel，与博客一致；个别网络差的用户可能漏报，看大趋势够用。`hm.baidu.com` 国内直连稳定。
4. **隐藏 WebBrowser 已改为按需创建**（2026-12-30）：启动后延迟 4 秒并复查开关与网络，满足条件才创建隐藏 IE 控件；离线不创建；弱网/统计页不可达最多约 25 秒后移除并 `Dispose`，主窗口关闭时也会清理；全程异步，不阻塞启动与退出。
5. **统计页 URL 无鉴权**：好奇者直接访问会被算成一次访问（数量极少可忽略；需要时可在百度统计过滤，或让页面仅特定 UA 触发）。
6. **隐私政策必须同步改写**；不复用原作者 site id 与 `papapoi.com` 页面。

## 9. 实施与发布顺序

- [x] 维护者完成第 4 节：百度统计建站、部署统计页（`https://llcom-stats.eurekax.space/`，site id 已写入 `llcom-stats/index.html`）
- [x] 在百度统计后台确认实时访客上报（客户端 Release 真机验证；`?v=2.0.0.7` 在 Top10 受访页面单独统计；自动“代码安装检查”因百度服务器访问 Vercel 不稳定提示无法访问，不影响上报）
- [x] 按第 6 节实施客户端改动；`dotnet build`（x64 / x86）、`dotnet test`（357 个）、`scripts/generate-i18n.ps1 -Check`
- [x] 更新隐私政策、`docs/09` 审计表、README / CHANGES / docs/improvements / docs/17
- [x] 用户确认后提交；打 tag `v2.0.0.7` → `git push origin master`、`git push origin --tags`、`git push gitee master`、`git push gitee --tags`（2026-12-29）
- [x] 2026-12-30 无感体验加固：延迟 4 秒、无网络跳过、按需创建隐藏 WebBrowser、25 秒看门狗、窗口关闭清理；360 个单测、i18n 校验与 Release x86 启动冒烟通过（x64 Release 编译校验通过；正式产物打包待在未运行旧实例时执行）
- [x] 观察 GitHub Actions：GitHub Release 与 Gitee 发行版同步发布（`scripts/gitee-release.ps1`）——`v2.0.0.7` 已完成 GitHub Release 与 Gitee 发行版附件同步（2026-12-29）

## 10. 待确认问题

- [x] 是否增加「匿名使用统计」设置开关（默认开）：**已加**，「更多设置」基本页复选框，默认开启、可关闭
- [x] 统计页放独立子域名还是博客项目内：**独立子域名** `https://llcom-stats.eurekax.space/`（Vercel 独立项目，Root Directory `llcom-stats`）
- [x] Debug 构建是否上报：**仅 Release**，Debug 不上报
- [x] 版本参数形式：**`?v=版本号`**
