# LLCOM-Y 使用统计页

本目录只放一个静态页，用于 LLCOM-Y 客户端启动时通过隐藏 `WebBrowser` 上报百度统计（路线 A）。
**与主程序 / 博客均无构建依赖**，在 Vercel 中作为独立静态项目部署。

完整背景与客户端接入方案见 [docs/23-baidu-tongji-plan.md](../docs/23-baidu-tongji-plan.md)。

## 当前状态

- `index.html` 已填入项目自己的百度统计 site id（2026-12-29）；
- 已部署到 Vercel 并绑定子域名：`https://llcom-stats.eurekax.space/`（DNS 在阿里云管理）；
- 百度统计站点域名：`llcom-stats.eurekax.space`。

## 1. 百度统计建站

1. 登录 <https://tongji.baidu.com>；
2. **管理 → 网站列表 → 新增网站**；
3. 填写：
   - 网站域名：`llcom-stats.eurekax.space`
   - 网站首页：`https://llcom-stats.eurekax.space/`
   - 网站名称：`LLCOM-Y 客户端`
4. 保存后点“获取代码”，从 `hm.js?xxxxxxxx` 取出 32 位 site id；
5. 用它替换 `index.html` 中的 `YOUR_SITE_ID`。

## 2. Vercel 项目

复用 `llcom-y` 仓库，新建一个独立 Vercel 项目：

- Project Name：`llcom-stats`
- **Root Directory：`llcom-stats`**（必须设置）
- Framework Preset：`Other`
- Build Command / Output Directory / Install Command：留空
- 部署后进入 **Settings → Domains**，添加 `llcom-stats.eurekax.space`

> 不要把这个域名加到博客项目里；不要把 Root Directory 留空。

## 3. 阿里云 DNS

在阿里云 `eurekax.space` 的解析设置中新增：

| 字段 | 值 |
|---|---|
| 记录类型 | CNAME |
| 主机记录 | `llcom-stats` |
| 解析线路 | 默认 |
| 记录值 | Vercel 添加域名后显示的目标（如 `xxxx.vercel-dns-017.com`，以 Vercel 页面为准） |
| TTL | 10 分钟或默认 |

不要复用博客那条 `b7d93f7ee44d92d5.vercel-dns-017.com`，也不要改 `www` / `@` 记录。

## 4. 验证

- 打开 `https://llcom-stats.eurekax.space/`：应返回空白页；
- 查看页面源代码，包含 `hm.js?<site id>`；
- 百度统计后台“代码安装检查”通过，实时访客能看到访问；
- 客户端 Release 启动后，实时访客出现带 `?v=版本号` 的访问。

> site id 会出现在公开页面源码中，这不是密钥；不要在本目录放百度账号密码或 Vercel token。
