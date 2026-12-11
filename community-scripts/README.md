# 本项目社区脚本

这里收录 **Eureka12138github/llcom-y** 的社区脚本。App 的「在线脚本」页右上角可以切换：

- **官方**：`chenxuuu/llcom` 的 Discussions 社区脚本（保持原实现）；
- **本项目**：读取本目录的 `index.json` 和对应 `.lua` 文件。

## 目录结构

```
community-scripts/
├─ index.json      # 脚本索引（App 读取）
├─ crc16.lua       # 示例：发送处理脚本
└─ ...
```

## index.json 格式

```json
{
  "schema": 1,
  "scripts": [
    {
      "name": "脚本名称",
      "author": "作者署名",
      "description": "一句话简介",
      "version": 1,
      "saveTo": "send",
      "note": "备注 / 使用说明",
      "file": "example.lua",
      "url": "https://github.com/Eureka12138github/llcom-y/blob/master/community-scripts/example.lua"
    }
  ]
}
```

字段说明：

| 字段 | 必填 | 说明 |
|---|---|---|
| `name` | 是 | 脚本名称 |
| `author` | 否 | 作者署名 |
| `description` | 否 | 列表里显示的一句话简介 |
| `version` | 否 | 整数，默认 1 |
| `saveTo` | 否 | 下载后保存到哪个目录：`run` / `send` / `recv`，默认 `run`；**不在界面显示为分类标签** |
| `note` | 否 | 备注/使用说明 |
| `file` | 是* | 本目录下的 `.lua` 文件名；也可填完整 URL |
| `script` | 否* | 也可以直接把 Lua 代码内联到 JSON |
| `url` | 否 | “打开来源页面”按钮的地址；不填则自动生成 GitHub 链接 |

\* `file` 和 `script` 至少填一个。

### 保存位置（仅内部用途）

界面当前不显示“运行/发送/接收”分类标签；`saveTo` 只用于决定下载后保存到哪个目录，避免用户把脚本放错位置。

| `saveTo` | 含义 | 下载后保存到 |
|---|---|---|
| `run` | 独立运行脚本 | `user_script_run/` |
| `send` | 发送处理脚本 | `user_script_send_convert/` |
| `recv` | 接收处理脚本 | `user_script_recv_convert/` |

> 以后如果要做真正的脚本分类/标签，会单独设计字段，不复用这里的保存位置。

## 投稿

App 的「在线脚本」页切到「本项目」后，点右上角 **投稿脚本**，会打开 GitHub Discussions 的「Script submissions」分类表单（**不是 Issues**）。表单填写：

- 脚本名、作者署名、保存位置、版本、简介、备注；
- Lua 代码；
- 原创/分享授权确认。

提交后由维护者审核。维护者在 Discussion 评论 **`/import`** 后，`Import community script` Action 会自动：

- 解析表单字段与 Lua 代码；
- 生成本目录下的 `.lua` 文件：文件名保留投稿中的脚本名称（中文也保留），只替换文件系统非法字符；同名时自动追加 `-2`、`-3`；
- 更新 `index.json`；
- 创建分支和 PR（不会自动合并，也不会执行 Lua 代码）。

维护者审核 PR 后合并即可；也可以继续手动提 PR。

> `/import` 只接受仓库维护者（OWNER / MEMBER / COLLABORATOR）触发；普通评论不会触发自动导入。

> 如果 Action 推送了分支但创建 PR 失败，请在仓库 **Settings → Actions → General → Workflow permissions** 勾选 **Allow GitHub Actions to create and approve pull requests**，然后重新评论 `/import`。

> 自动清理：`community-scripts/import-*` 分支在 PR 关闭/合并后由 `Cleanup import branch` workflow 删除；创建 PR 失败时导入脚本也会尝试删除本次失败分支。仍建议在仓库 Settings → General → Pull Requests 开启 **Automatically delete head branches**。

> 维护者一次性设置：在仓库 Discussions 中创建分类 **Script submissions**（slug 为 `script-submissions`）。  
> 分类表单文件是 `.github/DISCUSSION_TEMPLATE/script-submissions.yml`；文件名必须和分类 slug 一致。

## 审核与安全

- 社区脚本可能调用串口、文件等 API，**运行前请自行审查代码**；
- 投稿请确认你有权分享，且不包含恶意代码、密钥、个人隐私；
- 维护者保留不收录/下架的权利。

## 当前收录

- `Modbus CRC16`（`saveTo: send`）：发送前追加 Modbus CRC16，和 `llcom/DefaultFiles/user_script_send_convert/crc16.lua` 内容一致。
- `电表上下电循环测试`（`saveTo: run`）：`上下电测试.lua`，通过 Modbus 控制继电器 DO 通断，循环执行电表上下电测试。
- `定时修改时间（月）`（`saveTo: run`）：`定时修改时间（月）.lua`，按月批量写入电表时间（0x0500），用于整点/月冻结数据测试。
- `多回路直流电能表精度测试`（`saveTo: run`）：`多回路直流电能表精度测试.lua`，支持单回路/多回路直流电能表电能精度测试。
