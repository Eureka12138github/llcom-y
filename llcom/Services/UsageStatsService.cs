using System;
using System.Windows.Controls;
using llcom.Tools;

namespace llcom.Services;

/// <summary>
/// 启动时匿名使用统计（百度统计路线 A）：
/// 仅 Release、且设置开启时，通过隐藏 WebBrowser 加载一次项目自己的统计页；
/// 失败静默忽略，不阻塞启动，不上传串口数据或任何本地内容。
/// </summary>
internal static class UsageStatsService
{
    /// <summary>项目自有的百度统计承载页（Vercel）。</summary>
    internal const string StatsPageUrl = "https://llcom-stats.eurekax.space/";

    /// <summary>当前是否为 Debug 构建（Debug 不上报，避免开发调试污染统计）。</summary>
    internal static bool IsDebugBuild
    {
#if DEBUG
        get => true;
#else
        get => false;
#endif
    }

    /// <summary>是否需要上报：设置开启且不是 Debug 构建。</summary>
    internal static bool ShouldReport(bool settingEnabled, bool isDebugBuild) =>
        settingEnabled && !isDebugBuild;

    /// <summary>
    /// 拼装统计页 URL：基础地址 + 版本查询参数（?v=版本号）。
    /// 纯函数，便于单元测试。
    /// </summary>
    internal static string BuildStatsUrl(string baseUrl, string version)
    {
        var trimmedBase = (baseUrl ?? "").Trim();
        if (trimmedBase.Length == 0)
            return "";

        var separator = trimmedBase.Contains("?") ? "&" : "?";
        var trimmedVersion = (version ?? "").Trim();
        return $"{trimmedBase}{separator}v={Uri.EscapeDataString(trimmedVersion)}";
    }

    /// <summary>当前程序集版本号（如 2.0.0.7）。</summary>
    internal static string GetAppVersion()
    {
        try
        {
            return typeof(UsageStatsService).Assembly.GetName().Version?.ToString() ?? "";
        }
        catch
        {
            return "";
        }
    }

    /// <summary>
    /// 尝试上报一次启动统计。必须在 UI 线程调用；不等待页面加载，异常静默。
    /// </summary>
    internal static void TryReport(WebBrowser browser, bool settingEnabled)
    {
        if (browser == null || !ShouldReport(settingEnabled, IsDebugBuild))
            return;

        try
        {
            var url = BuildStatsUrl(StatsPageUrl, GetAppVersion());
            if (url.Length == 0)
                return;
            browser.Source = new Uri(url, UriKind.Absolute);
        }
        catch (Exception ex)
        {
            Logger.Swallowed("usage stats", ex);
        }
    }
}
