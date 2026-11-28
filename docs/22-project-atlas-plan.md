# Project Atlas：AI 辅助开发下的项目认知范式（规划）

> 状态：**仅规划，未实现**（2026-11-28）。  
> 定位：这是一个**跨项目复用**的工程能力，不绑定 LLCOM-Y；LLCOM-Y 作为第一个试点项目。  
> 优先级：高于普通功能优化。它解决的是“AI 在写代码，人却逐渐失去对项目的理解与控制”的问题。

---

## 1. 问题定义

AI 编程可以显著提高产出，但也会产生一种不容易被测试和构建发现的问题：

- 代码能跑、测试能过，但人说不清系统为什么这样设计；
- 一个需求来了，不知道应该改哪里、会影响什么；
- 出问题时只能让 AI “再猜一次”，人没有能力判断方向对不对；
- 项目知识集中在 AI 会话和少数人脑中，换一个 AI 或换一个人就重新开始；
- 代码越写越多，理解越来越浅，最后失去对项目的掌控。

业界把这类问题称为 **cognitive debt / comprehension debt / intent debt**：代码资产在增长，但人对系统的理解没有同步增长，甚至在被稀释。

Project Atlas 的目标不是“阻止 AI 写代码”，而是**让 AI 在写代码的同时，持续产出可验证、可维护、人能读懂的项目认知资产**。

---

## 2. 调研结论

### 2.1 业界共识

- 2026 年多项调查和讨论指出：AI 生成代码的速度超过了团队建立理解的速度；代码质量、review 深度和维护能力都可能下降。
- IBM 2026 年文章引用调研：约 55% 的工程负责人担心团队正在失去对代码库演进的共同理解。
- 研究者提出的应对手段集中在：
  - **comprehension gate**：不能解释的代码不合入；
  - **review-sized changes**：一次只改人能在一次 review 中真正理解的量；
  - **externalize intent**：用 spec、ADR、设计文档记录“为什么”；
  - **executable guardrails**：测试、构建、静态检查、运行时验证；
  - **knowledge-sharing rituals**：架构图 + “谁能解释这个模块”的复盘。

### 2.2 上手陌生项目的方法

较有效的顺序不是“按文件树读”，而是：

1. 先让项目跑起来，读构建/运行/测试入口；
2. 找一个真实请求或数据流，做**纵向切片**，从入口走到出口；
3. 读测试，理解预期行为；
4. 用 `git log` / `git blame` 回答“为什么在这里”；
5. 找出 seams（可替换点）、领域模型和关键不变量；
6. 最后才是补全模块图。

核心结论：**理解来自改动和验证，不只是阅读。**

### 2.3 现成工具能借鉴什么

| 工具/实践 | 可借鉴点 | 局限 |
|---|---|---|
| C4 + Mermaid skill | Context / Container / Component 分层；单图不超过约 20 个元素 | 图只是结构，不能代替行为和意图 |
| 代码知识图谱（Understand-Anything、CodeAtlas、CodeCompass、DeepWiki 等） | 快速定位文件、符号、依赖、调用关系 | 擅长“在哪”，不擅长“为什么” |
| Spec-Driven Development / GitHub Spec Kit | 先写意图、约束、验收标准，再让 AI 实现 | 更适合新功能，不直接解决遗留项目理解 |
| ADR（架构决策记录） | 记录选择、取舍、被拒绝的方案 | 需要团队持续维护 |
| 纵向切片 + 测试 + git history | 用真实行为建立心智模型 | 需要人工判断哪些流程值得追 |

### 2.4 一个必须记住的警告

AI 生成的架构图和解释，可能“看起来很专业，但内容是猜的”。实践者总结得很直接：

> AI 擅长定位代码，不擅长解释设计；一个自信但错误的解释，比没有解释更危险。

因此 Atlas 中的每个重要结论都应带**证据**和**置信度**，并且能通过代码、测试或运行结果复核。

---

## 3. 目标与非目标

### 目标

- 让接手者在一小时内建立项目的**宏观心智模型**；
- 让接手者能在需要时下钻到**具体流程和代码位置**；
- 让“改哪里、影响什么、怎么验证”成为可查询的信息；
- 让不同 AI 会话、不同 AI 工具都能复用同一份项目认知资产；
- 让 Atlas 能随代码演进持续更新，而不是一次性文档。

### 非目标

- 不追求一次性画完整个项目；
- 不替代测试、代码审查和运行验证；
- 不把每个文件都写成文档；
- 不把 XMind/图片作为唯一事实来源；
- 不让 Atlas 成为新的维护负担。

---

## 4. 核心设计：Project Atlas

### 4.1 一句话

> **Project Atlas = 分层项目地图 + 证据链 + 变更影响图 + 人的理解门禁。**

### 4.2 四个缩放层级

| 层级 | 回答的问题 | 建议形式 |
|---|---|---|
| **L0 一页纸** | 项目是什么、怎么跑、最重要的概念和流程是什么 | Markdown |
| **L1 系统上下文** | 系统与用户、设备、外部服务的关系 | C4 Context（Mermaid） |
| **L2 容器/模块** | 有哪些进程、页面、服务、存储；谁依赖谁 | C4 Container + 模块图 |
| **L3 纵向流程** | 一个真实请求/数据从入口到出口经过哪里 | Sequence Diagram |
| **L4 代码索引** | 功能对应哪些文件、类、方法、事件 | 表格 + 符号索引 |
| **L5 决策与陷阱** | 为什么这样设计、哪里不能碰 | ADR + invariants + traps |

**L0-L3 解决“看懂”，L4 解决“定位”，L5 解决“改对”。**

### 4.3 建议目录

```text
docs/project-atlas/
├── README.md                 # 使用方式、覆盖范围、最近验证时间
├── 00-one-page.md            # 一页纸总览
├── 01-context.md             # C4 Context
├── 02-containers.md          # C4 Container
├── 03-modules.md             # 模块地图、线程、生命周期
├── 04-flows/
│   ├── <flow-a>.md           # 纵向流程 + 时序图
│   └── <flow-b>.md
├── 05-code-index.md          # 入口、事件、数据结构、文件索引
├── 06-decisions.md           # ADR / 关键取舍
├── 07-invariants.md          # 不能破坏的约束
├── 08-traps.md               # 已知坑、非直觉行为
├── 09-glossary.md            # 领域术语
├── 10-change-map.md          # 症状/需求 → 模块 → 测试
└── 11-quiz-log.md            # 理解门禁问答记录（可选）
```

### 4.4 条目格式

每个重要条目建议包含：

```markdown
### <条目名称>

- 类型：flow / module / invariant / decision / trap
- 置信度：verified / inferred / unknown
- 证据：`path/to/file.cs:123`、测试名、提交号、运行结果
- 最近验证：2026-11-28
- 相关变更：<commit/PR/issue>
- 说明：...
```

---

## 5. Skill 设计：`project-atlas`

### 5.1 放置位置

建议作为 OpenCode skill：

```text
.opencode/skills/project-atlas/
├── SKILL.md
├── references/
│   ├── atlas-format.md
│   ├── evidence-rules.md
│   └── question-bank.md
├── templates/
│   ├── one-page.md
│   ├── flow.md
│   └── decision.md
└── scripts/
    └── check-atlas.ps1       # 未来实现
```

Skill 应尽量**与模型和项目无关**：任何 AI 读取 `docs/project-atlas/` 和 `SKILL.md` 后，都能按同一套流程工作。

### 5.2 工作模式

| 模式 | 作用 |
|---|---|
| **Atlas Init** | 识别技术栈、构建/测试/运行入口，生成 L0 + L1 + 术语表 |
| **Atlas Trace `<flow>`** | 跟踪一个真实流程，输出时序图、关键文件、失败路径、测试 |
| **Atlas Where `<symptom>`** | 从症状反查可能模块、文件、日志点、验证步骤 |
| **Atlas Impact `<change>`** | 输出改动影响面、必须运行的测试、回滚点 |
| **Atlas Quiz** | 针对当前改动出 3~5 个问题，检查人是否能解释 |
| **Atlas Diff** | 代码变化后只更新受影响的地图和流程，标记过期条目 |
| **Atlas Review** | 检查 Atlas 与代码/测试是否一致，找出未验证的结论 |

### 5.3 生成原则

- 先做 **L0 + 2~4 条关键流程**，不要一次画全；
- 每张图控制元素数量，复杂系统拆成多张；
- Mermaid 源文件是唯一事实来源，XMind/图片只是导出；
- 每个节点尽量带文件、测试或运行证据；
- 明确写“不知道”的地方，而不是用推测填满；
- 更新时优先更新 `last_verified` 和受影响的流程，不要全量重写。

---

## 6. 人的理解门禁

Atlas 不是给人“读过”的，而是给人“讲出来”的。

建议在以下场景触发 comprehension gate：

- 架构级改动；
- 新增模块/子系统；
- 修改核心数据流或线程模型；
- 修改持久化格式、协议、更新机制；
- 你准备把某个功能长期交给 AI 维护。

门禁问题示例：

1. 这个改动解决了什么问题？不做什么？
2. 数据从入口到出口经过了哪些模块？
3. 失败时会发生什么？哪里能观察到？
4. 哪些测试/行为不能被破坏？
5. 如果现在要回滚，回滚点在哪里？

答不上来的问题，就是 Atlas 需要补充的地方，也是认知债务的暴露点。

---

## 7. 跨项目复用

为了让范式不绑定 LLCOM-Y，Skill 应做到：

- 不假设语言、框架、目录结构；
- 通过项目根目录的构建/测试文件和入口自动探测技术栈；
- 允许项目提供 `atlas.config.json`（未来）声明：
  - 构建、测试、运行命令；
  - 关键入口；
  - 需要追踪的 3~5 条关键流程；
  - 术语表；
  - 不扫描目录；
- C#/WPF、Rust、Lua、Web、嵌入式等项目可以使用不同的适配提示，但共享同一套 Atlas 格式和证据规则。

---

## 8. 实施路线

### 阶段 1：最小可用（先验证价值）

- [ ] 创建 `project-atlas` skill 的 `SKILL.md` 和基础模板；
- [ ] 在 LLCOM-Y 上生成 L0 一页纸 + C4 Context + 2 条关键流程；
- [ ] 让用户阅读并用自己的话复述；
- [ ] 根据复述中的空白修正 Atlas，而不是继续堆图。

**验收标准**：用户能在 10 分钟内讲清项目的主要模块和一条核心数据流。

### 阶段 2：可维护

- [ ] 增加 `Atlas Impact`、`Atlas Where`、`Atlas Quiz`；
- [ ] 增加 `check-atlas.ps1`：
  - 检查引用的文件和符号是否存在；
  - 检查 Mermaid 代码块是否可解析；
  - 根据 `git diff` 提示可能过期的 Atlas 条目；
- [ ] 在 `AGENTS.md` 中加入“重大改动前读 Atlas，改动后更新受影响条目”。

**验收标准**：一次真实改动后，Atlas 能在同一批提交中同步更新，且过期检查能发现遗漏。

### 阶段 3：可视化与多项目

- [ ] 增加 Mermaid → XMind/图片导出；
- [ ] 增加 C#/WPF、Rust、Lua、Web 的适配提示；
- [ ] 在其他项目上试点，验证范式不是 LLCOM-Y 专用；
- [ ] 评估是否接入代码知识图谱/MCP，但只作为定位器。

**验收标准**：换一个项目，按同一 Skill 能在半天内产出可用的 L0-L3 Atlas。

---

## 9. LLCOM-Y 试点内容

第一版建议只覆盖：

- L0：项目定位、构建/测试命令、主窗口与工具页结构；
- L1：用户、串口设备、MQTT/TCP/UDP 对端、GitHub Releases；
- L2：`Pages`、`ViewModels`、`Services`、`LuaEnv`、`Model`、`Tools`、`serial_monitor_rs`；
- L3：
  1. 串口接收 → 主日志；
  2. Lua `apiAddPoint` → 曲线页；
  3. 设置修改 → `settings.json`；
  4. 645 组帧 → 发送 → 应答解析。

L5 至少记录：

- 串口 SafeHandle 释放问题；
- Lua 回调错误处理；
- WPF Page 属性通知；
- AvalonEdit 文本桥接；
- 曲线容量/线程/刷新策略；
- 设置保存与导入导出边界。

---

## 10. 风险与反模式

- **巨图**：把所有模块塞进一张图，结果没人看；
- **AI 自证**：只让 AI 生成解释，不核对代码/测试；
- **文档漂移**：Atlas 不更新，比没有更危险；
- **过度文档化**：给每个文件写说明，维护成本超过收益；
- **把 XMind 当唯一源**：二进制文件难 review、难 diff；
- **把 Atlas 做成流程负担**：只在架构级/高风险改动强制门禁，小改不必。

---

## 11. 参考资料

- Pragmatic Engineer, *AI's impact on software engineers in 2026: key trends, Part 2*  
  https://newsletter.pragmaticengineer.com/p/ai-impact-on-software-engineers-part-2
- IBM, *How to standardize AI code generation across your development team*  
  https://www.ibm.com/think/insights/standardize-ai-code-generation-across-your-development-team
- Tavantzis et al., *Cognitive Debt in the GenAI Era* (arXiv, 2026)  
  https://arxiv.org/html/2610.37888v1
- LeadDev, *AI coding creates two kinds of debt. You're only measuring one*  
  https://leaddev.com/ai/ai-coding-creates-two-kinds-of-debt-youre-only-measuring-one
- Scrimba, *How to Understand a New Codebase Fast [2026]*  
  https://scrimba.com/articles/how-to-understand-a-new-codebase-fast-2026
- C4 Architecture skill（Mermaid C4 示例与最佳实践）  
  https://github.com/softaworks/agent-toolkit/blob/main/skills/c4-architecture/SKILL.md
- OpenCode Skills 文档  
  https://opencode.ai/docs/skills

---

## 12. 待确认问题

- [ ] Skill 名称用 `project-atlas` 还是更短的名字？
- [ ] Atlas 默认放在项目 `docs/project-atlas/`，还是允许每个项目自定义？
- [ ] 第一版是否需要 `check-atlas.ps1`，还是先手工维护？
- [ ] XMind 导出是否值得做，还是 Mermaid + Markdown 足够？
- [ ] 理解门禁是否只用于架构级改动，还是所有 AI 改动都要求复述？
- [ ] 是否把 Atlas 更新纳入提交规范/CI，还是只靠 Agent 自觉？