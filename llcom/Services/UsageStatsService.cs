using System;
using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using llcom.Tools;

namespace llcom.Services;

/// <summary>
/// 启动时匿名使用统计（百度统计路线 A）：
/// 仅 Release、设置开启且网络可用时，在主窗口显示后延迟创建隐藏 WebBrowser 加载一次统计页；
/// 失败静默忽略，不阻塞启动，超时或窗口关闭时释放隐藏控件，不上传串口数据或任何本地内容。
/// </summary>
internal static class UsageStatsService
{
    /// <summary>项目自有的百度统计承载页（Vercel）。</summary>
    internal const string StatsPageUrl = "https://llcom-stats.eurekax.space/";

    /// <summary>主窗口显示后延迟多久再开始上报，避开首屏与启动初始化。</summary>
    internal static readonly TimeSpan ReportDelay = TimeSpan.FromSeconds(4);

    /// <summary>隐藏统计控件最长存活时间；到期停止导航并释放，避免弱网下长期占用后台资源。</summary>
    internal static readonly TimeSpan NavigationTimeout = TimeSpan.FromSeconds(25);

    private static Panel? _host;
    private static WebBrowser? _browser;
    private static DispatcherTimer? _delayTimer;
    private static DispatcherTimer? _timeoutTimer;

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
        ShouldReport(settingEnabled, isDebugBuild, isNetworkAvailable: true);

    /// <summary>是否需要上报：设置开启、非 Debug，且当前存在已连接的网络接口。</summary>
    internal static bool ShouldReport(
        bool settingEnabled,
        bool isDebugBuild,
        bool isNetworkAvailable
    ) => settingEnabled && !isDebugBuild && isNetworkAvailable;

    /// <summary>
    /// 当前是否存在已连接的网络接口；检查失败按离线处理，避免统计逻辑影响启动。
    /// 只能过滤“完全没有网络接口”的情况，无法判断接口是否真的能访问外网。
    /// </summary>
    internal static bool IsNetworkAvailable()
    {
        try
        {
            return NetworkInterface.GetIsNetworkAvailable();
        }
        catch
        {
            return false;
        }
    }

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
    /// 在主窗口加载完成后安排一次统计上报：延迟执行、无网络跳过、按需创建隐藏 WebBrowser、
    /// 超时释放。必须在 UI 线程调用；全程不等待网络结果，也不显示任何 UI。
    /// </summary>
    internal static void ScheduleReport(Panel host, bool settingEnabled)
    {
        Shutdown();
        if (host == null || !ShouldReport(settingEnabled, IsDebugBuild))
            return;

        _host = host;
        _delayTimer = new DispatcherTimer(DispatcherPriority.Background, host.Dispatcher)
        {
            Interval = ReportDelay,
        };
        _delayTimer.Tick += DelayTimer_Tick;
        _delayTimer.Start();
    }

    private static void DelayTimer_Tick(object? sender, EventArgs e)
    {
        StopTimer(ref _delayTimer);
        var settingEnabled =
            _host != null
            && Tools.Global.setting != null
            && Tools.Global.setting.usageStats;
        if (!ShouldReport(settingEnabled, IsDebugBuild, IsNetworkAvailable()))
        {
            Shutdown();
            return;
        }
        StartReport();
    }

    private static void StartReport()
    {
        var host = _host;
        if (host == null)
            return;

        try
        {
            var url = BuildStatsUrl(StatsPageUrl, GetAppVersion());
            if (url.Length == 0)
            {
                Shutdown();
                return;
            }

            var browser = new WebBrowser
            {
                Visibility = Visibility.Collapsed,
                Focusable = false,
                IsHitTestVisible = false,
            };
            _browser = browser;
            host.Children.Add(browser);

            _timeoutTimer = new DispatcherTimer(
                DispatcherPriority.Background,
                host.Dispatcher
            )
            {
                Interval = NavigationTimeout,
            };
            _timeoutTimer.Tick += TimeoutTimer_Tick;
            _timeoutTimer.Start();

            browser.Source = new Uri(url, UriKind.Absolute);
        }
        catch (Exception ex)
        {
            Logger.Swallowed("usage stats", ex);
            Shutdown();
        }
    }

    private static void TimeoutTimer_Tick(object? sender, EventArgs e) => Shutdown();

    /// <summary>
    /// 取消尚未开始的上报、停止导航并销毁隐藏统计控件；可重复调用。
    /// 导航超时与主窗口关闭时调用，避免后台导航或定时器拖慢退出。
    /// </summary>
    internal static void Shutdown()
    {
        StopTimer(ref _delayTimer);
        StopTimer(ref _timeoutTimer);

        var browser = _browser;
        _browser = null;
        if (browser != null)
        {
            try
            {
                if (browser.Parent is Panel parent)
                    parent.Children.Remove(browser);
            }
            catch (Exception ex)
            {
                Logger.Swallowed("usage stats", ex);
            }

            try
            {
                browser.Dispose();
            }
            catch (Exception ex)
            {
                Logger.Swallowed("usage stats", ex);
            }
        }
        _host = null;
    }

    private static void StopTimer(ref DispatcherTimer? timer)
    {
        if (timer == null)
            return;
        timer.Stop();
        timer = null;
    }
}
