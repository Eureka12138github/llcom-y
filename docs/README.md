# LLCOM 文档索引

本目录是重构后的项目文档集，**编号即推荐阅读顺序**。

| 文档 | 内容 | 适用场景 |
|---|---|---|
| [01-refactor-summary.md](01-refactor-summary.md) | 重构总结：做了什么、提交历史、修复的 bug、成果数字 | 了解重构全貌 |
| [02-architecture.md](02-architecture.md) | 架构说明：目录结构、模块职责、数据流、关键设计决策 | 上手维护 |
| [03-test-checklist.md](03-test-checklist.md) | 全功能冒烟测试清单（每项可勾选） | 发布前/改动后回归 |
| [04-maintenance.md](04-maintenance.md) | 维护指南：构建命令、代码格式、依赖、踩坑记录 | 日常开发 |
| [05-next-steps.md](05-next-steps.md) | 下一步计划：路线图、新功能/发布流程、历史评估归档 | 规划下一步 |
| [06-skills.md](06-skills.md) | 已安装 agent skills 的说明与触发方式 | 使用 agent skill |
| [07-refactor-continue-status.md](07-refactor-continue-status.md) | 「继续重构」进度与已完成记录（含当前分支基线） | 交接 / 追溯 |
| [08-code-quality-audit.md](08-code-quality-audit.md) | 代码质量审计与网络工具页去重进展 | 质量改进 |
| [09-github-publish-plan.md](09-github-publish-plan.md) | GitHub 发布与归因计划：Fork 流程、Apache-2.0 合规清单、README/CHANGES 草稿 | 准备对外发布时 |
| [10-ui-layout-plan.md](10-ui-layout-plan.md) | UI/交互优化完整计划 + 逐轮改动记录（含待办/待确认项） | 继续做界面与交互调整 |
| [11-ui-fixes-plan.md](11-ui-fixes-plan.md) | 问题 9–15 的修复计划（底栏三按钮/串口开关/发送记录弹层/日志性能） | 本轮修复实施 |
| [12-serial-monitor-plan.md](12-serial-monitor-plan.md) | 串口监听改进计划：位数支持、已打开端口接管、32 位助手、验收清单 | 后续做监听增强时 |
| [13-msix-packaging.md](13-msix-packaging.md) | MSIX 打包与签名说明（**暂缓**：不上架商店、不发布 MSIX；需要时再按文档执行） | 以后要做安装版时 |
| [14-dark-mode-plan.md](14-dark-mode-plan.md) | 黑暗模式可行性评估、调色板设计、分阶段实施与验收清单（**仅计划，未改代码**） | 以后做深色主题时 |
| [15-new-requirements-plan.md](15-new-requirements-plan.md) | 新需求 #18–#26 的难度评估、推荐顺序、实现方案与待确认项（部分已实现） | 规划下一批改动时 |
| [16-dlt645-tool-design.md](16-dlt645-tool-design.md) | DL/T 645-2007 组帧工具设计：向导/高级、自动读表地址、应答解析、协议与分支计划（**Phase 0–1 已实现**） | 后续做 645 组帧时 |
| [17-improvements-plan.md](17-improvements-plan.md) | 2026-11-09 新增 14 条改进建议的可行性、优先级、依赖与批次计划 | 评估/排期改进项时 |
| [18-dlt645-frame-parser.md](18-dlt645-frame-parser.md) | DL/T 645-2007 帧解析基础：帧结构、控制码、ERR、常用功能数据域与 80% 实现范围 | 做 645 帧解析前先读 |
| [19-serial-monitor-bypass-plan.md](19-serial-monitor-bypass-plan.md) | 串口监听旁路方案计划：B′ com0com + hub4com 分流（先做）/ C USBPcap 抓包（兜底）/ E′ 485 旁听（备查），含现状归因、开源同类软件调研、风险（com0com 签名）与验收清单（**仅计划，未改代码**） | 做抗反注入的串口监听时 |
| [20-log-format-hex-string-plan.md](20-log-format-hex-string-plan.md) | 日志文件区分 Hex / 字符串与 TX/RX 方向的改进计划：现状、原因、两种格式方案与验收标准（**仅计划，未改代码**） | 改进日志可读性时 |
| [21-verification-playbook.md](21-verification-playbook.md) | Agent 可用的验证手段、限制、自动/手动分工约定与标准模板 | 每次改动后决定怎么验证 |
| [22-project-atlas-plan.md](22-project-atlas-plan.md) | Project Atlas：AI 辅助开发下的项目认知范式规划（分层地图、证据链、变更影响、理解门禁；**仅规划**） | 建立可复用的项目上手范式时 |
| [23-baidu-tongji-plan.md](23-baidu-tongji-plan.md) | 使用统计接入计划（百度统计路线 A）：Vercel 静态统计页 + 隐藏 WebBrowser 上报、维护者准备步骤、客户端改动清单与发布顺序（**仅计划，未改代码**） | 接入使用统计时 |
| [ideas/](ideas/README.md) | 想法与遐想：未立项、未验证、可能不做的方向（**不是计划**，验证后才考虑提炼） | 记录/回顾长期想法 |
| [improvements/](improvements/README.md) | 使用过程中的需求、体验问题与优化方向记录（持续收集） | 记录/评估改进建议 |

## 分支说明

- **上游重构**：`origin/refactor`——WPF + net462 的 MVVM 渐进重构（上帝类拆分、去 Fody、修 8 个 bug，对应 01–06 号文档）。
- **当前开发分支**：`feature/refactor-continue`——基于 `origin/refactor` 继续工程化与架构深化（对应 07、08 号文档）。
- **全新重写路线**：`origin/next`——net10 + Avalonia + NLua（v2.0，功能未对齐，暂不采用）。

> 各步骤独立提交，可回退。构建与测试命令见 [04-maintenance.md](04-maintenance.md)。