using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.IO.Ports;
using System.Linq;
using System.Management;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.UI.WebControls.WebParts;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;
using System.Xml;
using FontAwesome.WPF;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Folding;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Highlighting.Xshd;
using ICSharpCode.AvalonEdit.Search;
using llcom.LuaEnv;
using llcom.Model;
using llcom.Services;
using llcom.Services.Dlt645;
using llcom.Services.Tooling;
using llcom.Tools;
using llcom.View;
using llcom.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RestSharp;
using Color = System.Windows.Media.Color;

namespace llcom;

/// <summary>
/// MainWindow.xaml 的交互逻辑
/// </summary>
public partial class MainWindow : Window
{
    /// <summary>快捷键：聚焦发送框（Ctrl+L）。</summary>
    public static readonly RoutedUICommand FocusSendBoxCommand =
        new("聚焦发送框", nameof(FocusSendBoxCommand), typeof(MainWindow));

    /// <summary>快捷键：清空日志（Ctrl+K），与日志区垃圾桶按钮相同。</summary>
    public static readonly RoutedUICommand ClearLogCommand =
        new("清空日志", nameof(ClearLogCommand), typeof(MainWindow));

    /// <summary>快捷键：打开“更多设置”窗口（Ctrl+,）。</summary>
    public static readonly RoutedUICommand OpenSettingsCommand =
        new("打开设置", nameof(OpenSettingsCommand), typeof(MainWindow));

    /// <summary>串口控制区 ViewModel（Step 5 MVVM 化）</summary>
    private readonly MainViewModel _vm;

    /// <summary>工具页：注册表定义 → 启动时创建的 Frame（保持原来的“全部 Navigate + 切可见性”行为）。</summary>
    private readonly List<(ToolDefinition Definition, Frame Frame)> _toolPages = new();

    /// <summary>工具下拉的置顶/上次选中状态。</summary>
    private readonly ToolIndexStore _toolIndexStore;

    private ToolIndex _toolIndex = new();

    /// <summary>重建工具下拉时抑制 SelectionChanged 写盘。</summary>
    private bool _suppressToolSelectionSave;

    /// <summary>已固定为悬浮窗的工具：工具 Id → 悬浮窗（同一工具最多一个窗口）。</summary>
    private readonly Dictionary<string, ToolFloatWindow> _toolFloatWindows = new(
        StringComparer.OrdinalIgnoreCase
    );

    /// <summary>侧边栏最近停留过的工具 Id（头部最新），用于固定/收回后切回合适工具。</summary>
    private readonly List<string> _dockedToolHistory = new();

    /// <summary>本次运行内悬浮窗位置尺寸记忆（按工具 Id）。</summary>
    private readonly Dictionary<string, Rect> _toolFloatBounds = new(
        StringComparer.OrdinalIgnoreCase
    );

    /// <summary>悬浮窗关闭前曲线页正在绘制：收回侧边栏后自动恢复绘制。</summary>
    private readonly HashSet<string> _plotResumeOnDock = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>主窗口正在关闭：悬浮窗随主窗关闭时不再把页面放回侧边栏。</summary>
    private bool _closingMainWindow;

    /// <summary>Lua 编辑器折叠刷新定时器（原为后台线程 + 忙等，改 UI 定时器）</summary>
    private readonly System.Windows.Threading.DispatcherTimer _foldingTimer =
        new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };

    /// <summary>Lua 日志缓冲/后台泵（列表批处理与渲染解耦，原为类内字段 + 线程）</summary>
    private readonly LuaLogPump _luaLogPump = new LuaLogPump();

    /// <summary>Lua 日志框保留的最大字符数（超过后从头部裁剪，避免 TextBox 无限膨胀）</summary>
    private const int LuaLogMaxChars = 200_000;

    /// <summary>等待追加到 Lua 日志框的文本（后台线程写入，UI 线程取走）</summary>
    private readonly object _luaLogPendingLock = new object();
    private readonly StringBuilder _luaLogPending = new StringBuilder();
    private bool _luaLogFlushQueued;

    private readonly object _dlt645LogLock = new object();
    private readonly Dlt645LogDecoder _dlt645LogDecoder = new Dlt645LogDecoder();
    private readonly System.Windows.Threading.DispatcherTimer _dlt645FlushTimer =
        new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(150),
        };

    /// <summary>Alt+M 在被最小化时注册的全局热键 ID。</summary>
    private const int MinimizeHotKeyId = 0x4D21;

    /// <summary>Alt+M 恢复用全局热键是否已注册（只在最小化期间注册，避免长期占用）。</summary>
    private bool _minimizeHotKeyRegistered;

    /// <summary>状态栏提示是否折叠成只显示彩色圆点（左键切换）。</summary>
    private bool _noticeTextCollapsed;

    public MainWindow(MainViewModel vm)
    {
        InitializeComponent();
        AttachSerialComboWheel();
        _vm = vm;
        DataContext = _vm;
        _toolIndexStore = ToolIndexStore.CreateDefault();
        InitializeToolSelector();
        StateChanged += (_, _) => UpdateMinimizeHotKey();
        _dlt645FlushTimer.Tick += (_, _) => FlushDlt645Log();
        if (
            Tools.Global.setting.windowHeight != 0
            && Tools.Global.setting.windowWidth != 0
            && Tools.Global.setting.windowLeft >= SystemParameters.VirtualScreenLeft
            && Tools.Global.setting.windowTop >= SystemParameters.VirtualScreenTop
            && Tools.Global.setting.windowLeft
                < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth
            && Tools.Global.setting.windowTop
                < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight
        )
        {
            this.Left = Tools.Global.setting.windowLeft;
            this.Top = Tools.Global.setting.windowTop;
            this.Width = Tools.Global.setting.windowWidth;
            this.Height = Tools.Global.setting.windowHeight;
        }
    }

    /// <summary>
    /// 限制右侧栏最大宽度：始终给主日志留出 MinWidth，避免右栏被拖得过宽后
    /// 整个 Grid 溢出，把跨列的发送区按钮推到窗口外。
    /// </summary>
    private void MainGrid_SizeChanged(object sender, SizeChangedEventArgs e) =>
        ClampSidebarWidth();

    private void Window_SizeChanged(object sender, SizeChangedEventArgs e) =>
        ClampSidebarWidth();

    //窗口非客户区宽度（边框），用于在 Grid 被撑溢出时仍能算出可用客户区宽度
    private double _windowChromeWidth = -1;

    private void ClampSidebarWidth()
    {
        if (WindowState == WindowState.Minimized || MainGrid.ActualWidth <= 0)
            return;

        //MainGrid 正常时用实际差值更新边框宽度；被右栏撑溢出时不采用异常值
        var diff = ActualWidth - MainGrid.ActualWidth;
        if (diff >= 0 && diff < 200)
            _windowChromeWidth = diff;

        var clientWidth =
            _windowChromeWidth >= 0 ? ActualWidth - _windowChromeWidth : MainGrid.ActualWidth;
        var available = clientWidth - LogColumn.MinWidth - SplitterColumn.ActualWidth;
        SidebarColumn.MaxWidth = Math.Max(SidebarColumn.MinWidth, available);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ThemeService.ApplyWindowChrome(this);
        ThemeService.ThemeChanged += (_, _) => ThemeService.ApplyWindowChrome(this);
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        ClampSidebarWidth();
        UpdateQuickSendNoteIcon();
        NotificationService.Initialize(this);
        NotificationService.NoticeAdded += NotificationService_NoticeAdded;
        NotificationService.UnreadChanged += NotificationService_UnreadChanged;
        Activated += MainWindow_Activated;

        //初始化“串口设置”页的下拉参数
        mainDataBitsComboBox.SelectedIndex = Tools.Global.setting.dataBits - 5;
        mainStopBitComboBox.SelectedIndex = Tools.Global.setting.stopBit - 1;
        mainDataCheckComboBox.SelectedIndex = Tools.Global.setting.parity;
        foreach (var en in new List<EncodingInfo>(Encoding.GetEncodings()).OrderBy(x => x.CodePage))
        {
            var item = new ComboBoxItem { Content = $"[{en.CodePage}] {en.Name}", Tag = en.CodePage };
            var idx = mainEncodingComboBox.Items.Add(item);
            if (Tools.Global.setting.encoding == en.CodePage)
                mainEncodingComboBox.SelectedIndex = idx;
        }

        //延迟启动，加快软件第一屏出现速度
        Task.Run(() =>
        {
            this.Dispatcher.Invoke(
                new Action(
                    delegate
                    {
                        //接收到、发送数据成功回调
                        Tools.Global.uart.UartDataRecived += Uart_UartDataRecived;
                        Tools.Global.uart.UartDataSent += Uart_UartDataSent;
                        Tools.Global.SendToMainSendBoxRequested += SendToMainSendBoxRequested;

                        //初始化已在 MainWindow 构造函数中完成（需早于 ViewModel 构造）

                        //重写关闭窗口代码
                        this.Closing += MainWindow_Closing;

                        //窗口置顶事件
                        Tools.Global.setting.MainWindowTop += new EventHandler(topEvent);
                        if (Tools.Global.setting.topmost) //设置窗口置顶
                            this.Topmost = true;

                        //收发数据显示页面
                        dataShowFrame.Navigate(
                            new Uri("Pages/DataShowPage.xaml", UriKind.Relative)
                        );

                        // 绑定事件监听,用于监听HID设备插拔
                        //Lua 编辑器文本桥接（AvalonEdit Text 不可绑定，经回调访问）
                        _vm.LuaEditor.SetTextBridge(
                            () => textEditor.Text,
                            t => textEditor.Text = t
                        );

                        (PresentationSource.FromVisual(this) as HwndSource)?.AddHook(WndProc);
                        //USB 防抖定时器触发：刷新端口列表（含自动重连）
                        _usbDebounceTimer.Tick += (_, _) =>
                        {
                            _usbDebounceTimer.Stop();
                            _vm.OnUsbDeviceChanged();
                        };
                        //刷新设备列表
                        _vm.RefreshPorts();

                        //绑定数据（快捷发送/串口区均通过 MainViewModel 绑定）

                        //快速搜索
                        SearchPanel.Install(textEditor.TextArea);

                        var foldingManager = FoldingManager.Install(textEditor.TextArea);
                        var foldingStrategy = new Model.LuaFolding();

                        _foldingTimer.Tick += (_, _) =>
                        {
                            try
                            {
                                foldingStrategy.UpdateFoldings(foldingManager, textEditor.Document);
                            }
                            catch (System.Exception ex) { Tools.Logger.Swallowed("main window ui", ex); }
                        };
                        _foldingTimer.Start();

                        //嵌入资源的逻辑名由 RootNamespace 决定，不随 AssemblyName/exe 名变化
                        string name = "llcom.Lua.xshd";
                        System.Reflection.Assembly assembly =
                            System.Reflection.Assembly.GetExecutingAssembly();
                        using (System.IO.Stream s = assembly.GetManifestResourceStream(name))
                        {
                            using (XmlTextReader reader = new XmlTextReader(s))
                            {
                                var xshd = HighlightingLoader.LoadXshd(reader);
                                textEditor.SyntaxHighlighting = HighlightingLoader.Load(
                                    xshd,
                                    HighlightingManager.Instance
                                );
                            }
                        }

                        //加载lua日志打印事件
                        LuaEnv.LuaApis.PrintLuaLog += LuaApis_PrintLuaLog;
                        _luaLogPump.FlushRequested += OnLuaLogFlush;
                        //lua代码出错/结束运行事件
                        LuaEnv.LuaRunEnv.LuaRunError += LuaRunEnv_LuaRunError;

                        //在线脚本列表
                        OnlineScriptsFrame.Navigate(
                            new Uri("Pages/OnlineScriptsPage.xaml", UriKind.Relative)
                        );

                        //关于页面
                        aboutFrame.Navigate(new Uri("Pages/AboutPage.xaml", UriKind.Relative));

                        //小工具页面：按 ToolCatalog 统一导航（保持原来的“启动时全部 Navigate”行为）
                        NavigateToolPages();

                        UpdateWindowTitle();

                        _luaLogPump.Start();

                        //加载完了，可以允许点击
                        MainGrid.IsEnabled = true;

                        //匿名使用统计（仅 Release、设置开启且网络可用时；延迟创建隐藏控件，失败静默，不阻塞启动）
                        UsageStatsService.ScheduleReport(
                            MainGrid,
                            Tools.Global.setting.usageStats
                        );

                        //检查更新
                        if (!Tools.Global.IsMSIX())
                        {
                            AppUpdateService.CheckForUpdate(Dispatcher);
                        }

                        //更换标题栏
                        var title = "";
                        title = this.Title;
                        Tools.Global.ChangeTitleEvent += (n, s) =>
                        {
                            this.Dispatcher.Invoke(() => this.Title = title + s);
                        };

                        //热更，防止恶性bug，及时修复
                        AppUpdateService.RunHotfix();

                        Tools.Global.RefreshLuaScriptListEvent += (n, s) =>
                        {
                            this.Dispatcher.Invoke(() => _vm.LuaEditor.RefreshList());
                        };
                    }
                )
            );
        });
        Tools.Global.recvScriptBackup = Tools.Global.setting.recvScript;
        if (string.IsNullOrEmpty(Tools.Global.recvScriptBackup))
            Tools.Global.recvScriptBackup = "default";
    }

    private bool DoInvoke(Action action)
    {
        if (Tools.Global.isMainWindowsClosed)
            return false;
        Dispatcher.Invoke(action);
        return true;
    }

    private void Uart_UartDataSent(object sender, EventArgs e)
    {
        if (sender is byte[] data)
            Tools.Logger.ShowData(data, true);
    }

    private void Uart_UartDataRecived(object sender, EventArgs e)
    {
        if (sender is not byte[] data)
            return;

        if (Dispatcher.HasShutdownStarted)
            return;

        // 645 解码未开启时不需要每包跳 UI 线程：Logger 内部会入队，由
        // DataShowViewModel 批量刷新。高频小包时这能省掉大量 Dispatcher 任务。
        if (!Dlt645ReceiveOptions.Enabled)
        {
            bool hasPending645;
            lock (_dlt645LogLock)
                hasPending645 = _dlt645LogDecoder.HasPending;
            if (!hasPending645)
            {
                Tools.Logger.ShowData(data, false);
                return;
            }
        }

        // 645 解码需要缓冲/切帧，放到 UI 线程统一处理；主日志仍由 Logger 输出。
        Dispatcher.BeginInvoke(new Action(() => ProcessReceivedData(data)));
    }

    private void SendToMainSendBoxRequested(string text)
    {
        if (Dispatcher.HasShutdownStarted)
            return;

        // 645 帧是二进制 HEX，必须使用 Hex 发送且不能追加换行。
        Tools.Global.setting.hexSend = true;
        Tools.Global.setting.appendNewline = 0;
        toSendDataTextBox.Text = text;
        toSendDataTextBox.Focus();
        toSendDataTextBox.CaretIndex = toSendDataTextBox.Text.Length;
        toSendDataTextBox.ScrollToEnd();
    }

    private void ProcessReceivedData(byte[] data)
    {
        if (Dlt645ReceiveOptions.Enabled)
        {
            List<Dlt645LogEntry> entries;
            lock (_dlt645LogLock)
                entries = new List<Dlt645LogEntry>(_dlt645LogDecoder.Append(data));

            foreach (var entry in entries)
                Tools.Logger.ShowData(entry.Data, false);

            if (_dlt645LogDecoder.HasPending)
            {
                _dlt645FlushTimer.Stop();
                _dlt645FlushTimer.Start();
            }
            else
            {
                _dlt645FlushTimer.Stop();
            }
            return;
        }

        FlushDlt645Log();
        Tools.Logger.ShowData(data, false);
    }

    private void FlushDlt645Log()
    {
        _dlt645FlushTimer.Stop();
        List<Dlt645LogEntry> entries;
        lock (_dlt645LogLock)
            entries = new List<Dlt645LogEntry>(_dlt645LogDecoder.Flush());
        foreach (var entry in entries)
            Tools.Logger.ShowData(entry.Data, false);
    }

    /// <summary>USB 热插拔防抖定时器（WM_DEVICECHANGE 会连续触发多次）</summary>
    private readonly System.Windows.Threading.DispatcherTimer _usbDebounceTimer =
        new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        // Alt+M 恢复热键：窗口最小化时才能收到（正常状态由 PreviewKeyDown 处理）
        if (msg == Win32.WmHotKey && wParam.ToInt32() == MinimizeHotKeyId)
        {
            RestoreFromMinimized();
            handled = true;
            return IntPtr.Zero;
        }

        if (msg == 0x219 && !Tools.Global.uart.IsOpen()) // 监听USB设备插拔消息
        {
            //防抖：每次事件都重置定时器，停止触发 800ms 后再刷新端口列表（含自动重连）
            _usbDebounceTimer.Stop();
            _usbDebounceTimer.Start();
            handled = true;
        }
        return IntPtr.Zero;
    }

    /// <summary>
    /// 窗口关闭事件
    /// </summary>
    /// <param name="sender"></param>
    /// <param name="e"></param>
    private void MainWindow_Closing(object sender, System.ComponentModel.CancelEventArgs e)
    {
        _closingMainWindow = true;
        Tools.Global.setting.windowLeft = this.Left;
        Tools.Global.setting.windowTop = this.Top;
        Tools.Global.setting.windowWidth = this.Width;
        Tools.Global.setting.windowHeight = this.Height;
        //自动保存脚本
        _vm.LuaEditor.OnAutoSave();
        _foldingTimer.Stop();
        _usbDebounceTimer.Stop();
        UsageStatsService.Shutdown();
        if (_minimizeHotKeyRegistered)
        {
            var handle = new WindowInteropHelper(this).Handle;
            if (handle != IntPtr.Zero)
                Win32.UnregisterMinimizeHotKey(handle, MinimizeHotKeyId);
            _minimizeHotKeyRegistered = false;
        }
        Tools.Global.isMainWindowsClosed = true;
        NotificationService.Shutdown();
        NotificationService.NoticeAdded -= NotificationService_NoticeAdded;
        NotificationService.UnreadChanged -= NotificationService_UnreadChanged;
        Activated -= MainWindow_Activated;
        foreach (Window win in App.Current.Windows.Cast<Window>().ToList())
        {
            if (win != this)
            {
                win.Close();
            }
        }
        e.Cancel = false; //正常关闭
    }

    Window settingPage = new SettingWindow();

    private void MoreSettingButton_Click(object sender, RoutedEventArgs e) =>
        ShowSettingsWindow();

    /// <summary>打开“更多设置”窗口（按钮与 Ctrl+, 快捷键共用）。</summary>
    private void ShowSettingsWindow()
    {
        //让“更多设置”成为主窗口的子窗口：始终显示在主窗口之上，避免切换置顶时被压到后面
        settingPage.Owner = this;
        settingPage.Show();
        settingPage.Activate();
    }

    /// <summary>Ctrl+L：把焦点移到发送框，光标停在末尾。</summary>
    private void FocusSendBox_Executed(object sender, ExecutedRoutedEventArgs e)
    {
        toSendDataTextBox.Focus();
        toSendDataTextBox.CaretIndex = toSendDataTextBox.Text.Length;
        toSendDataTextBox.ScrollToEnd();
    }

    /// <summary>Ctrl+K：清空日志（与日志区垃圾桶按钮一致）。</summary>
    private void ClearLog_Executed(object sender, ExecutedRoutedEventArgs e) =>
        Tools.Logger.ClearData();

    /// <summary>Ctrl+Shift+S：打开“更多设置”窗口。</summary>
    private void OpenSettings_Executed(object sender, ExecutedRoutedEventArgs e) =>
        ShowSettingsWindow();

    /// <summary>
    /// 主窗口快捷键（预览阶段处理，焦点在输入框里也能生效）：
    /// Alt+M 最小化；F11 最大化 / 还原；
    /// Ctrl+↑/↓ 切换串口，Ctrl+←/→ 切换常用波特率。
    /// 运行脚本页的代码编辑器保留 Ctrl+←/→ 的按词移动光标。
    /// </summary>
    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        // Alt+字母在 WPF 里 e.Key 是 Key.System，真实按键在 SystemKey
        var key = e.Key == Key.System ? e.SystemKey : e.Key;

        if (key == Key.F11)
        {
            ToggleMaximizeRestore();
            e.Handled = true;
            return;
        }

        if (key == Key.M && Keyboard.Modifiers == ModifierKeys.Alt)
        {
            ToggleMinimizeRestore();
            e.Handled = true;
            return;
        }

        if (Keyboard.Modifiers != ModifierKeys.Control)
            return;

        switch (key)
        {
            case Key.Up:
                _vm.SelectPreviousPort();
                e.Handled = true;
                break;
            case Key.Down:
                _vm.SelectNextPort();
                e.Handled = true;
                break;
            case Key.Left:
                if (textEditor.TextArea.IsKeyboardFocusWithin)
                    return;
                _vm.SelectPreviousBaudRate();
                e.Handled = true;
                break;
            case Key.Right:
                if (textEditor.TextArea.IsKeyboardFocusWithin)
                    return;
                _vm.SelectNextBaudRate();
                e.Handled = true;
                break;
        }
    }

    /// <summary>F11：在最大化和还原之间切换（“全屏显示”）。</summary>
    private void ToggleMaximizeRestore()
    {
        WindowState =
            WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    /// <summary>Alt+M：最小化 / 从最小化恢复（切换）。</summary>
    private void ToggleMinimizeRestore()
    {
        if (WindowState == WindowState.Minimized)
            RestoreFromMinimized();
        else
            WindowState = WindowState.Minimized;
    }

    private void RestoreFromMinimized()
    {
        WindowState = WindowState.Normal;
        Activate();
    }

    /// <summary>
    /// 最小化期间注册 Alt+M 全局热键，恢复后立刻注销。
    /// 窗口最小化后收不到键盘事件，只有全局热键才能再次触发恢复。
    /// </summary>
    private void UpdateMinimizeHotKey()
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero)
            return;

        if (WindowState == WindowState.Minimized)
        {
            if (!_minimizeHotKeyRegistered)
                _minimizeHotKeyRegistered = Win32.RegisterAltM(handle, MinimizeHotKeyId);
        }
        else if (_minimizeHotKeyRegistered)
        {
            Win32.UnregisterMinimizeHotKey(handle, MinimizeHotKeyId);
            _minimizeHotKeyRegistered = false;
        }
    }

    /// <summary>
    /// 响应其他代码传来的窗口置顶事件
    /// </summary>
    /// <param name="sender"></param>
    /// <param name="e"></param>
    private void topEvent(object sender, EventArgs e)
    {
        this.Topmost = (bool)sender;
        //主窗口置顶切换后，重新把“更多设置”窗口带回前台，避免它被压到主窗口后面/失焦
        if (settingPage.IsVisible)
            settingPage.Activate();
    }

    /// <summary>日志底栏右端热区：鼠标进入时显示 帮助/设置/语言</summary>
    private void LogCornerZone_MouseEnter(object sender, MouseEventArgs e) =>
        ShowLogCornerTools(true);

    /// <summary>日志底栏右端热区：鼠标离开时隐藏</summary>
    private void LogCornerZone_MouseLeave(object sender, MouseEventArgs e) =>
        ShowLogCornerTools(false);

    /// <summary>淡入/淡出两按钮；隐藏时同时禁用点击，避免误触。</summary>
    private void ShowLogCornerTools(bool show)
    {
        LogCornerTools.IsHitTestVisible = show;
        LogCornerTools.BeginAnimation(
            OpacityProperty,
            new System.Windows.Media.Animation.DoubleAnimation(
                show ? 1.0 : 0.0,
                TimeSpan.FromMilliseconds(show ? 120 : 200)
            )
        );
    }

    /// <summary>状态栏显示最近一条脚本提示（气泡错过时的兜底，绿=完成 / 红=报错）。</summary>
    private void NotificationService_NoticeAdded(Notice notice)
    {
        Dispatcher.BeginInvoke(
            new Action(() =>
            {
                noticeText.Text = $"{notice.Time:HH:mm:ss}  {notice.Title}：{notice.Message}";
                var detail = string.IsNullOrWhiteSpace(notice.Message)
                    ? $"{notice.Time:HH:mm:ss}  {notice.Title}"
                    : $"{notice.Time:HH:mm:ss}  {notice.Title}\n{notice.Message}";
                var actionHint = TryFindResource("NoticeActionHint") as string;
                noticePanel.ToolTip = string.IsNullOrEmpty(actionHint)
                    ? detail
                    : detail + "\n" + actionHint;
                noticeDot.Fill = ThemeService.GetBrush(
                    notice.IsError ? "Brush.State.Error" : "Brush.State.Success",
                    notice.IsError
                        ? Color.FromArgb(0xFF, 0xEF, 0x44, 0x44)
                        : Color.FromArgb(0xFF, 0x22, 0xC5, 0x5E)
                );
                _noticeTextCollapsed = false;
                noticeText.Visibility = Visibility.Visible;
                noticePanel.Visibility = Visibility.Visible;
            })
        );
    }

    /// <summary>未读时把状态栏提示加粗，读过恢复常规字重。</summary>
    private void NotificationService_UnreadChanged()
    {
        Dispatcher.BeginInvoke(
            new Action(() =>
                noticeText.FontWeight = NotificationService.HasUnread
                    ? FontWeights.Bold
                    : FontWeights.Normal
            )
        );
    }

    private void NoticePanel_MouseLeftButtonUp(object sender, MouseButtonEventArgs e) =>
        ToggleNoticeText();

    private void NoticePanel_MouseRightButtonUp(object sender, MouseButtonEventArgs e) =>
        DismissNotice();

    /// <summary>左键：在“完整提示 / 只留彩色圆点”之间切换；圆点保留，便于再次展开。</summary>
    private void ToggleNoticeText()
    {
        _noticeTextCollapsed = !_noticeTextCollapsed;
        noticeText.Visibility = _noticeTextCollapsed
            ? Visibility.Collapsed
            : Visibility.Visible;
        NotificationService.MarkAllRead();
    }

    /// <summary>右键：直接清除这条提示（同时清掉托盘未读角标）。</summary>
    private void DismissNotice()
    {
        _noticeTextCollapsed = false;
        noticePanel.Visibility = Visibility.Collapsed;
        noticePanel.ToolTip = null;
        noticeText.Visibility = Visibility.Visible;
        noticeText.Text = "";
        noticeText.FontWeight = FontWeights.Normal;
        NotificationService.MarkAllRead();
    }

    private void MainWindow_Activated(object? sender, EventArgs e) =>
        NotificationService.MarkAllRead();

    Window? helpWindow;

    /// <summary>顶栏 “?”：打开使用说明窗口（单实例；关闭后可再次打开）。</summary>
    private void HelpButton_Click(object sender, RoutedEventArgs e)
    {
        if (helpWindow == null)
        {
            helpWindow = new HelpWindow();
            helpWindow.Owner = this;
            helpWindow.Closed += (_, _) => helpWindow = null;
        }
        helpWindow.Show();
        helpWindow.Activate();
    }

    /// <summary>初始化工具注册表：创建页面 Frame、构建下拉项、恢复上次选中。</summary>
    private void InitializeToolSelector()
    {
        _toolIndex = _toolIndexStore.Load();

        foreach (var tool in ToolCatalog.Tools)
        {
            var frame = new Frame
            {
                NavigationUIVisibility = NavigationUIVisibility.Hidden,
                Visibility = Visibility.Collapsed,
            };
            ToolPageHost.Children.Add(frame);
            _toolPages.Add((tool, frame));
        }

        RebuildToolSelector(_toolIndex.LastSelected);
    }

    /// <summary>启动时一次性导航所有工具页（保持原有生命周期，避免懒加载改变页面行为）。</summary>
    private void NavigateToolPages()
    {
        foreach (var (tool, frame) in _toolPages)
        {
            if (frame.Content == null)
                frame.Navigate(new Uri(tool.PageUri, UriKind.Relative));
        }
    }

    /// <summary>当前下拉选中的工具。</summary>
    private ToolDefinition? CurrentTool =>
        (ToolSelector.SelectedItem as ComboBoxItem)?.Tag as ToolDefinition;

    /// <summary>置顶优先，其余保持注册表顺序（OrderBy 是稳定排序）。</summary>
    private IEnumerable<ToolDefinition> OrderedTools() =>
        ToolCatalog.Tools.OrderBy(tool =>
            _toolIndex.Favorites.Any(id =>
                string.Equals(id, tool.Id, StringComparison.OrdinalIgnoreCase)
            )
                ? 0
                : 1
        );

    /// <summary>按当前置顶状态重建下拉，并恢复选中项（重建期间不写 lastSelected）。</summary>
    private void RebuildToolSelector(string? selectId = null)
    {
        var targetId = selectId ?? CurrentTool?.Id ?? _toolIndex.LastSelected;
        _suppressToolSelectionSave = true;
        try
        {
            ToolSelector.Items.Clear();
            foreach (var tool in OrderedTools())
            {
                var item = new ComboBoxItem { Tag = tool };
                if (!string.IsNullOrEmpty(tool.TitleKey))
                    item.SetResourceReference(ContentControl.ContentProperty, tool.TitleKey);
                else
                    item.Content = tool.FallbackTitle;
                ToolSelector.Items.Add(item);
                if (string.Equals(tool.Id, targetId, StringComparison.OrdinalIgnoreCase))
                    ToolSelector.SelectedItem = item;
            }
            if (ToolSelector.SelectedItem == null && ToolSelector.Items.Count > 0)
                ToolSelector.SelectedIndex = 0;
        }
        finally
        {
            _suppressToolSelectionSave = false;
        }
        ApplyToolSelection();
    }

    /// <summary>右侧栏 Tab 切换：快捷发送页的便签图标仅在选中时显示黄色，未选中与文字同色。</summary>
    private void MainTabControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!ReferenceEquals(e.OriginalSource, mainTabControl))
            return;
        UpdateQuickSendNoteIcon();
    }

    private void UpdateQuickSendNoteIcon()
    {
        if (QuickSendNoteIcon == null)
            return;
        // 未选中只显示同色的空心便签；选中时才显示黄色填充
        QuickSendNoteIcon.Opacity = mainTabControl.SelectedIndex == 1 ? 1 : 0;

        // 便签背景跟随 Tab 头部：未选中用 AdonisUI Layer0，选中用 FlatTabItem 的 Surface
        if (QuickSendMenu != null)
        {
            QuickSendMenu.SetResourceReference(
                Control.BackgroundProperty,
                mainTabControl.SelectedIndex == 1
                    ? "Brush.Surface"
                    : AdonisUI.Brushes.Layer0BackgroundBrush
            );
        }
    }

    /// <summary>工具选择器：切换到对应工具页（各页在 Window_Loaded 已 Navigate 一次，这里只切可见性）。</summary>
    private void ToolSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressToolSelectionSave)
            return;
        ApplyToolSelection();
    }

    private void ApplyToolSelection()
    {
        var selected = CurrentTool;
        if (selected != null && IsToolFloating(selected))
        {
            // 选到已固定工具：激活其悬浮窗，侧边栏继续显示上一个未固定的工具
            ActivateToolFloatWindow(selected);
            RestoreDockedToolSelection(selected.Id);
            return;
        }

        foreach (var (tool, frame) in _toolPages)
        {
            if (IsToolFloating(tool))
                continue;
            frame.Visibility = ReferenceEquals(tool, selected)
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        ToolDockPlaceholder.Visibility =
            selected == null && _toolFloatWindows.Count > 0
                ? Visibility.Visible
                : Visibility.Collapsed;

        UpdatePinButton(selected);
        UpdateFloatButton(selected);

        if (selected != null)
            RememberDockedTool(selected.Id);

        if (_suppressToolSelectionSave || selected == null)
            return;
        if (!string.Equals(_toolIndex.LastSelected, selected.Id, StringComparison.OrdinalIgnoreCase))
        {
            _toolIndex.LastSelected = selected.Id;
            _toolIndexStore.Save(_toolIndex);
        }
    }

    private void UpdatePinButton(ToolDefinition? tool)
    {
        var pinned =
            tool != null
            && _toolIndex.Favorites.Any(id =>
                string.Equals(id, tool.Id, StringComparison.OrdinalIgnoreCase)
            );
        PinToolButton.IsChecked = pinned;
        PinToolButton.IsEnabled = tool != null;
    }

    private void PinToolButton_Click(object sender, RoutedEventArgs e)
    {
        var tool = CurrentTool;
        if (tool == null)
            return;

        var removed = _toolIndex.Favorites.RemoveAll(id =>
            string.Equals(id, tool.Id, StringComparison.OrdinalIgnoreCase)
        );
        if (removed == 0)
            _toolIndex.Favorites.Add(tool.Id);

        _toolIndexStore.Save(_toolIndex);
        RebuildToolSelector(tool.Id);
    }

    private void UpdateFloatButton(ToolDefinition? tool)
    {
        FloatToolButton.IsEnabled = tool != null;
    }

    private void FloatToolButton_Click(object sender, RoutedEventArgs e)
    {
        var tool = CurrentTool;
        if (tool == null)
            return;
        if (IsToolFloating(tool))
            ActivateToolFloatWindow(tool);
        else
            PinToolToFloatWindow(tool);
    }

    /// <summary>把当前工具页移出侧边栏，装入始终置顶的悬浮窗；侧边栏自动切到上一个未固定工具。</summary>
    private void PinToolToFloatWindow(ToolDefinition tool)
    {
        if (IsToolFloating(tool))
        {
            ActivateToolFloatWindow(tool);
            return;
        }
        var entry = FindToolPage(tool);
        if (entry == null)
            return;
        var frame = entry.Value.Frame;

        // 移出侧边栏会让曲线页判定为不可见并停止绘制，先记下是否需要在新窗口里继续绘制
        var plotWasRunning = frame.Content is Pages.PlotPage plot && plot.PlotEnabled;

        ToolPageHost.Children.Remove(frame);
        frame.Visibility = Visibility.Visible;

        var window = new ToolFloatWindow(tool, frame);
        window.SetToolTitle(ResolveToolTitle(tool));
        ApplyFloatWindowBounds(window, tool.Id);
        window.Closing += (_, _) => RememberFloatWindowState(window);
        window.Closed += ToolFloatWindow_Closed;
        _toolFloatWindows[tool.Id] = window;
        window.Show();

        SchedulePlotResume(frame, plotWasRunning);

        RestoreDockedToolSelection(tool.Id);
        window.Activate();
    }

    /// <summary>悬浮窗关闭（关闭按钮或「收回侧边栏」）后把工具页放回侧边栏并选中。</summary>
    private void ToolFloatWindow_Closed(object? sender, EventArgs e)
    {
        if (sender is not ToolFloatWindow window)
            return;
        var tool = window.Tool;
        _toolFloatWindows.Remove(tool.Id);
        var plotWasRunning = _plotResumeOnDock.Remove(tool.Id);

        var frame = window.Page;
        window.DetachContent();

        if (_closingMainWindow || Tools.Global.isMainWindowsClosed)
            return;

        ToolPageHost.Children.Add(frame);
        frame.Visibility = Visibility.Collapsed;
        RestoreDockedToolSelection(prefer: tool);
        SchedulePlotResume(frame, plotWasRunning);
    }

    /// <summary>在悬浮窗关闭前记录位置尺寸与曲线绘制状态（关闭后页面可能已卸载）。</summary>
    private void RememberFloatWindowState(ToolFloatWindow window)
    {
        var bounds = window.RestoreBounds;
        if (!bounds.IsEmpty && bounds.Width > 0 && bounds.Height > 0)
            _toolFloatBounds[window.Tool.Id] = bounds;
        if (window.Page.Content is Pages.PlotPage plot && plot.PlotEnabled)
            _plotResumeOnDock.Add(window.Tool.Id);
        else
            _plotResumeOnDock.Remove(window.Tool.Id);
    }

    private void ActivateToolFloatWindow(ToolDefinition tool)
    {
        if (!_toolFloatWindows.TryGetValue(tool.Id, out var window))
            return;
        if (window.WindowState == WindowState.Minimized)
            window.WindowState = WindowState.Normal;
        window.Show();
        window.Activate();
    }

    private bool IsToolFloating(ToolDefinition? tool) =>
        tool != null && _toolFloatWindows.ContainsKey(tool.Id);

    private (ToolDefinition Definition, Frame Frame)? FindToolPage(ToolDefinition tool)
    {
        foreach (var entry in _toolPages)
        {
            if (SameToolId(entry.Definition, tool))
                return entry;
        }
        return null;
    }

    private static bool SameToolId(ToolDefinition? left, ToolDefinition? right) =>
        left != null
        && right != null
        && string.Equals(left.Id, right.Id, StringComparison.OrdinalIgnoreCase);

    private void RememberDockedTool(string toolId)
    {
        _dockedToolHistory.RemoveAll(id =>
            string.Equals(id, toolId, StringComparison.OrdinalIgnoreCase)
        );
        _dockedToolHistory.Insert(0, toolId);
        if (_dockedToolHistory.Count > 10)
            _dockedToolHistory.RemoveRange(10, _dockedToolHistory.Count - 10);
    }

    /// <summary>挑选侧边栏要显示的工具：最近停留过的未固定工具，否则按列表顺序取第一个未固定工具。</summary>
    private ToolDefinition? PickDockedTool(string? excludeId = null)
    {
        foreach (var id in _dockedToolHistory)
        {
            if (string.Equals(id, excludeId, StringComparison.OrdinalIgnoreCase))
                continue;
            var historyTool = ToolCatalog.Tools.FirstOrDefault(tool =>
                string.Equals(tool.Id, id, StringComparison.OrdinalIgnoreCase)
            );
            if (historyTool != null && !IsToolFloating(historyTool))
                return historyTool;
        }
        return OrderedTools()
            .FirstOrDefault(tool =>
                !IsToolFloating(tool)
                && !string.Equals(tool.Id, excludeId, StringComparison.OrdinalIgnoreCase)
            );
    }

    private void SelectToolItem(ToolDefinition? tool)
    {
        if (tool != null)
        {
            foreach (var item in ToolSelector.Items)
            {
                if (item is ComboBoxItem combo && SameToolId(combo.Tag as ToolDefinition, tool))
                {
                    ToolSelector.SelectedItem = combo;
                    return;
                }
            }
        }
        ToolSelector.SelectedIndex = -1;
    }

    /// <summary>把侧边栏切到可显示的工具（全部固定时显示占位提示），不触发额外的选择写盘。</summary>
    private void RestoreDockedToolSelection(string? excludeId = null, ToolDefinition? prefer = null)
    {
        var target = prefer != null && !IsToolFloating(prefer) ? prefer : PickDockedTool(excludeId);
        var previousSuppress = _suppressToolSelectionSave;
        _suppressToolSelectionSave = true;
        try
        {
            SelectToolItem(target);
        }
        finally
        {
            _suppressToolSelectionSave = previousSuppress;
        }
        if (!previousSuppress)
            ApplyToolSelection();
    }

    /// <summary>本次运行内恢复该工具上次悬浮窗位置尺寸，首次打开默认贴近主窗口右侧。</summary>
    private void ApplyFloatWindowBounds(ToolFloatWindow window, string toolId)
    {
        var area = GetMainWindowWorkArea();
        if (_toolFloatBounds.TryGetValue(toolId, out var saved))
        {
            var clamped = ToolFloatLayout.Clamp(
                saved.Left,
                saved.Top,
                saved.Width,
                saved.Height,
                area.Left,
                area.Top,
                area.Width,
                area.Height
            );
            window.Left = clamped.Left;
            window.Top = clamped.Top;
            window.Width = clamped.Width;
            window.Height = clamped.Height;
            return;
        }

        var hasMain = WindowState == WindowState.Normal && ActualWidth > 0 && ActualHeight > 0;
        var bounds = ToolFloatLayout.GetDefaultBounds(
            area.Left,
            area.Top,
            area.Width,
            area.Height,
            hasMain ? Left : 0,
            hasMain ? Top : 0,
            hasMain ? ActualWidth : 0,
            hasMain ? ActualHeight : 0,
            _toolFloatWindows.Count
        );
        window.Left = bounds.Left;
        window.Top = bounds.Top;
        window.Width = bounds.Width;
        window.Height = bounds.Height;
    }

    /// <summary>主窗口所在显示器的工作区（WPF 设备无关单位）。</summary>
    private Rect GetMainWindowWorkArea()
    {
        try
        {
            var handle = new WindowInteropHelper(this).Handle;
            var screen =
                handle != IntPtr.Zero
                    ? System.Windows.Forms.Screen.FromHandle(handle)
                    : System.Windows.Forms.Screen.PrimaryScreen;
            if (screen != null)
            {
                var dpi = VisualTreeHelper.GetDpi(this);
                var area = screen.WorkingArea;
                return new Rect(
                    area.Left / dpi.DpiScaleX,
                    area.Top / dpi.DpiScaleY,
                    area.Width / dpi.DpiScaleX,
                    area.Height / dpi.DpiScaleY
                );
            }
        }
        catch (Exception ex)
        {
            Tools.Logger.Swallowed("tool float work area", ex);
        }
        return SystemParameters.WorkArea;
    }

    private string ResolveToolTitle(ToolDefinition tool)
    {
        if (!string.IsNullOrEmpty(tool.TitleKey))
        {
            if (TryFindResource(tool.TitleKey) is string localTitle)
                return localTitle;
            if (Application.Current?.TryFindResource(tool.TitleKey) is string appTitle)
                return appTitle;
        }
        return tool.FallbackTitle;
    }

    /// <summary>曲线页因迁移重新加载会停止绘制，若固定/收回前正在绘制则自动继续。</summary>
    private void SchedulePlotResume(Frame frame, bool wasRunning)
    {
        if (!wasRunning || frame.Content is not Pages.PlotPage plot)
            return;
        Dispatcher.BeginInvoke(
            new Action(plot.ResumeAfterReparent),
            System.Windows.Threading.DispatcherPriority.Loaded
        );
    }

    private void ApiDocumentButton_Click(object sender, RoutedEventArgs e)
    {
        System.Diagnostics.Process.Start(Tools.Global.apiDocumentUrl);
    }

    private void OpenScriptFolderButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            System.Diagnostics.Process.Start(
                "explorer.exe",
                Tools.Global.GetTrueProfilePath() + "user_script_run"
            );
        }
        catch
        {
            Tools.MessageBox.Show(
                $"尝试打开文件夹失败，请自行打开该路径：{Tools.Global.GetTrueProfilePath()}user_script_run"
            );
        }
    }

    private void RefreshScriptListButton_Click(object sender, RoutedEventArgs e)
    {
        _vm.LuaEditor.RefreshList();
    }

    /// <summary>Lua 编辑器失焦自动保存</summary>
    private void TextEditor_LostFocus(object sender, RoutedEventArgs e)
    {
        _vm.LuaEditor.OnAutoSave();
    }

    /// <summary>窗口切换后台自动保存</summary>
    private void Window_Deactivated(object sender, EventArgs e)
    {
        _vm.LuaEditor.OnAutoSave();
    }

    /// <summary>刷新窗口标题里的语言（版本号保留）。</summary>
    private void UpdateWindowTitle()
    {
        var appTitle = TryFindResource("AppTitle") as string ?? "LLCOM-Y";
        var version = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version.ToString();
        Title = $"{appTitle} - {version}";
    }

    /// <summary>切换语言后刷新 ViewModel 里缓存的本地化文本。</summary>
    private void RefreshWindowLocalization()
    {
        UpdateWindowTitle();
        _vm.RefreshLocalization();
        _vm.QuickSend.RefreshLocalization();
        _vm.LuaEditor.RefreshLocalization();
        foreach (var (_, frame) in _toolPages)
        {
            if (frame.Content is llcom.Pages.Dlt645Page dlt645)
                dlt645.RefreshLocalization();
        }
        foreach (var window in _toolFloatWindows.Values)
            window.SetToolTitle(ResolveToolTitle(window.Tool));
    }

    /// <summary>窗口激活时检测外部修改（其他编辑器改过则重新加载）</summary>
    private void Window_Activated(object sender, EventArgs e)
    {
        _vm.LuaEditor.CheckExternalChange();
    }

    /// <summary>清空发送框内容</summary>
    private void ClearSendBoxButton_Click(object sender, RoutedEventArgs e)
    {
        _vm.SendText = "";
    }

    /// <summary>打开“发送记录”弹层（列表固定高度可滚动）。</summary>
    private void SendHistoryButton_Click(object sender, RoutedEventArgs e)
    {
        sendHistoryPopup.IsOpen = true;
    }

    /// <summary>弹层打开时同步上限输入框内容。</summary>
    private void SendHistoryPopup_Opened(object sender, EventArgs e)
    {
        historyLimitBox.Text = _vm.SendHistoryLimit.ToString();
        sendHistoryList.SelectedIndex = -1;
    }

    /// <summary>点击历史项：填回发送框并关闭弹层。</summary>
    private void SendHistoryList_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is not DependencyObject source)
            return;
        if (ItemsControl.ContainerFromElement(sendHistoryList, source) is not ListBoxItem item)
            return;
        if (item.DataContext is not string text || string.IsNullOrEmpty(text))
            return;
        _vm.SendText = text;
        sendHistoryPopup.IsOpen = false;
    }

    /// <summary>
    /// 右键历史项：填回发送框并直接发送（走完整发送管线，含未开串口提示）。
    /// 弹层故意不关闭，方便连续右键发送多条；点弹层外部自然失焦后关闭（StaysOpen="False"）。
    /// </summary>
    private void SendHistoryList_PreviewMouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is not DependencyObject source)
            return;
        if (ItemsControl.ContainerFromElement(sendHistoryList, source) is not ListBoxItem item)
            return;
        if (item.DataContext is not string text || string.IsNullOrEmpty(text))
            return;
        // 不传下去，避免列表项弹出右键菜单或触发左键路径
        e.Handled = true;
        _vm.SendText = text;
        _vm.SendCommand.Execute(null);
    }

    /// <summary>发送记录上限的合法范围（与 Settings / 帮助文档保持一致）</summary>
    private const int SendHistoryLimitMin = 5;
    private const int SendHistoryLimitMax = 200;

    /// <summary>上限输入框：只允许数字</summary>
    private void HistoryLimitBox_PreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        foreach (var c in e.Text)
        {
            if (!char.IsDigit(c))
            {
                e.Handled = true;
                return;
            }
        }
    }

    /// <summary>上限输入框：粘贴内容也必须是纯数字</summary>
    private void HistoryLimitBox_Pasting(object sender, DataObjectPastingEventArgs e)
    {
        if (e.DataObject.GetData(typeof(string)) is not string text)
        {
            e.CancelCommand();
            return;
        }
        foreach (var c in text)
        {
            if (!char.IsDigit(c))
            {
                e.CancelCommand();
                return;
            }
        }
    }

    /// <summary>Enter 应用上限，Esc 关闭弹层</summary>
    private void HistoryLimitBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            ApplySendHistoryLimit();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            sendHistoryPopup.IsOpen = false;
            e.Handled = true;
        }
    }

    private void HistoryLimitBox_LostFocus(object sender, RoutedEventArgs e) =>
        ApplySendHistoryLimit();

    /// <summary>应用上限：非法输入回退到当前值，越界夹到 5~200</summary>
    private void ApplySendHistoryLimit()
    {
        var value = int.TryParse(historyLimitBox.Text, out var parsed)
            ? parsed
            : _vm.SendHistoryLimit;
        value = Math.Max(SendHistoryLimitMin, Math.Min(SendHistoryLimitMax, value));
        _vm.SendHistoryLimit = value;
        historyLimitBox.Text = value.ToString();
    }

    /// <summary>清空发送记录（列表 + 持久化）</summary>
    private void ClearSendHistoryButton_Click(object sender, RoutedEventArgs e)
    {
        _vm.ClearSendHistory();
    }

    // ===== 发送选项（连续发送 / 发送后延时 / 重复次数 / Enter 行为） =====

    private void SendOptionButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.ContextMenu == null)
            return;
        var menu = button.ContextMenu;
        menu.PlacementTarget = button;
        menu.Placement = PlacementMode.Bottom;
        Dispatcher.BeginInvoke(
            new Action(() => menu.IsOpen = true),
            System.Windows.Threading.DispatcherPriority.Background
        );
    }

    private void SendOptionMenu_Opened(object sender, RoutedEventArgs e)
    {
        var s = Tools.Global.setting;
        continuousSendMenuItem.IsChecked = s.continuousSend;
        sendByEnterMenuItem.IsChecked = s.sendByEnter;
        sendByCtrlEnterMenuItem.IsChecked = !s.sendByEnter;
        UpdateContinuousMenuTexts();
    }

    private void UpdateContinuousMenuTexts()
    {
        var s = Tools.Global.setting;
        continuousDelayBox.Text = s.continuousDelayMs.ToString();
        continuousRepeatBox.Text = s.continuousRepeat.ToString();
    }

    private void ContinuousSendMenuItem_Click(object sender, RoutedEventArgs e)
    {
        var s = Tools.Global.setting;
        s.continuousSend = !s.continuousSend;
        continuousSendMenuItem.IsChecked = s.continuousSend;
        if (!s.continuousSend)
            _vm.StopContinuousSending();
    }

    private void ContinuousDelayMinus_Click(object sender, RoutedEventArgs e)
    {
        Tools.Global.setting.continuousDelayMs = MainViewModel.NormalizeInterval(
            Tools.Global.setting.continuousDelayMs - 100
        );
        UpdateContinuousMenuTexts();
    }

    private void ContinuousDelayPlus_Click(object sender, RoutedEventArgs e)
    {
        Tools.Global.setting.continuousDelayMs = MainViewModel.NormalizeInterval(
            Tools.Global.setting.continuousDelayMs + 100
        );
        UpdateContinuousMenuTexts();
    }

    private void ContinuousRepeatMinus_Click(object sender, RoutedEventArgs e)
    {
        Tools.Global.setting.continuousRepeat = Math.Max(
            -1,
            Tools.Global.setting.continuousRepeat - 1
        );
        UpdateContinuousMenuTexts();
    }

    private void ContinuousRepeatPlus_Click(object sender, RoutedEventArgs e)
    {
        Tools.Global.setting.continuousRepeat = Math.Min(
            100000,
            Tools.Global.setting.continuousRepeat + 1
        );
        UpdateContinuousMenuTexts();
    }

    /// <summary>手动输入延时：失焦时校验并夹取到 10~3600000</summary>
    private void ContinuousDelayBox_LostFocus(object sender, RoutedEventArgs e)
    {
        var s = Tools.Global.setting;
        if (int.TryParse(continuousDelayBox.Text, out var v))
            s.continuousDelayMs = MainViewModel.NormalizeInterval(v);
        continuousDelayBox.Text = s.continuousDelayMs.ToString();
    }

    /// <summary>手动输入重复次数：失焦时校验并夹取到 -1~100000</summary>
    private void ContinuousRepeatBox_LostFocus(object sender, RoutedEventArgs e)
    {
        var s = Tools.Global.setting;
        if (int.TryParse(continuousRepeatBox.Text, out var v))
            s.continuousRepeat = v < -1 ? -1 : (v > 100000 ? 100000 : v);
        continuousRepeatBox.Text = s.continuousRepeat.ToString();
    }

    private void SendByEnterMenuItem_Click(object sender, RoutedEventArgs e)
    {
        Tools.Global.setting.sendByEnter = true;
        sendByEnterMenuItem.IsChecked = true;
        sendByCtrlEnterMenuItem.IsChecked = false;
    }

    private void SendByCtrlEnterMenuItem_Click(object sender, RoutedEventArgs e)
    {
        Tools.Global.setting.sendByEnter = false;
        sendByEnterMenuItem.IsChecked = false;
        sendByCtrlEnterMenuItem.IsChecked = true;
    }

    /// <summary>“按 Enter 发送”模式下 Enter 直接发送（Shift+Enter 仍为换行）</summary>
    private void ToSendDataTextBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        // 上下箭头按逻辑行移动光标，目标列尽量保持；Shift/Ctrl/Alt 组合键交给
        // WPF 默认行为（例如 Shift+Up/Down 选择文本），避免破坏原有快捷键。
        if (e.Key == Key.Up || e.Key == Key.Down)
        {
            if (Keyboard.Modifiers != ModifierKeys.None)
                return;

            if (
                TextCaretNavigator.TryMoveVertical(
                    toSendDataTextBox.Text,
                    toSendDataTextBox.CaretIndex,
                    e.Key == Key.Down,
                    out var newCaretIndex,
                    out var targetLine
                )
            )
            {
                toSendDataTextBox.SelectionLength = 0;
                toSendDataTextBox.CaretIndex = newCaretIndex;
                toSendDataTextBox.ScrollToLine(targetLine);
                e.Handled = true;
            }
            return;
        }

        if (e.Key != Key.Enter)
            return;
        if (Tools.Global.setting.sendByEnter && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            e.Handled = true;
            _vm.SendCommand.Execute(null);
        }
    }

    // ===== 快捷发送每条的“定时”下拉（折叠，和主发送框一样） =====

    /// <summary>当前打开“定时”下拉的那一条（± 需要操作它）</summary>
    private ToSendData? _quickTimerItem;

    private void QuickTimerButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.ContextMenu == null)
            return;
        _quickTimerItem = button.DataContext as ToSendData;
        var menu = button.ContextMenu;
        menu.DataContext = _quickTimerItem; //菜单内绑定（定时开关/间隔显示）需要该行数据
        menu.PlacementTarget = button;
        menu.Placement = PlacementMode.Bottom;
        Dispatcher.BeginInvoke(
            new Action(() => menu.IsOpen = true),
            System.Windows.Threading.DispatcherPriority.Background
        );
    }

    private void QuickTimerIntervalMinus_Click(object sender, RoutedEventArgs e)
    {
        if (_quickTimerItem != null)
            _quickTimerItem.timerIntervalMs = MainViewModel.NormalizeInterval(
                _quickTimerItem.timerIntervalMs - 100
            );
    }

    private void QuickTimerIntervalPlus_Click(object sender, RoutedEventArgs e)
    {
        if (_quickTimerItem != null)
            _quickTimerItem.timerIntervalMs = MainViewModel.NormalizeInterval(
                _quickTimerItem.timerIntervalMs + 100
            );
    }

    /// <summary>手动输入间隔：失焦时校验并夹取到 10~3600000</summary>
    private void QuickTimerIntervalBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is not TextBox box || _quickTimerItem == null)
            return;
        if (int.TryParse(box.Text, out var v))
            _quickTimerItem.timerIntervalMs = MainViewModel.NormalizeInterval(v);
        box.Text = _quickTimerItem.timerIntervalMs.ToString();
    }

    private void knowSendDataButton_click(object sender, RoutedEventArgs e)
    {
        //未打开串口则不发送（也不切换接收脚本），仅提示
        if (!_vm.EnsurePortOpenForSend())
            return;

        //发送逻辑已下沉到 MainViewModel.SendQuickItem（定时发送复用同一逻辑）
        if (((Button)sender).Tag is ToSendData data)
            _vm.SendQuickItem(data);
    }

    private void Button_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        // 恢复原有的双击改名功能
        if (sender is not Button button || button.Tag is not ToSendData data)
            return;
        Tuple<bool, string> ret = Tools.InputDialog.OpenDialog(
            TryFindResource("QuickSendSetButton") as string ?? "?!",
            data.commit,
            TryFindResource("QuickSendChangeButton") as string ?? "?!"
        );
        if (ret.Item1)
        {
            button.Content = data.commit = ret.Item2;
        }
    }

    private void NewScriptButton_Click(object sender, RoutedEventArgs e)
    {
        newLuaFileWrapPanel.Visibility = Visibility.Visible;
    }

    private void RunScriptButton_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(_vm.LuaEditor.SelectedFile))
        {
            luaLogTextBox.Clear();
            LuaEnv.LuaRunEnv.New($"user_script_run/{_vm.LuaEditor.SelectedFile}.lua");
            luaScriptEditorGrid.Visibility = Visibility.Collapsed;
            luaLogShowGrid.Visibility = Visibility.Visible;
            luaLogPrintable = true;
        }
        LuaEnv.LuaRunEnv.canRun = true;
    }

    private void NewLuaFilebutton_Click(object sender, RoutedEventArgs e)
    {
        //创建/重名校验与加载都在 VM.CreateNew 内完成
        _vm.LuaEditor.CreateNew(newLuaFileNameTextBox.Text);
        newLuaFileWrapPanel.Visibility = Visibility.Collapsed;
    }

    private void NewLuaFileCancelbutton_Click(object sender, RoutedEventArgs e)
    {
        newLuaFileWrapPanel.Visibility = Visibility.Collapsed;
    }

    //是否可打印标记
    private bool _luaLogPrintable = true;
    private bool luaLogPrintable
    {
        get { return _luaLogPrintable; }
        set
        {
            //暂停/继续按钮的图标必须在 UI 线程更新；但此属性也会被脚本线程设置
            //（LuaRunEnv.StopLua 的报错回调），原来用 Dispatcher.Invoke 同步等 UI，
            //主日志繁忙时会反过来拖住脚本收尾。改为：UI 线程直接改，其它线程异步投递。
            void ApplyUi()
            {
                if (value)
                {
                    pauseLuaPrintButton.ToolTip =
                        TryFindResource("LuaPause") as string ?? "?!";
                    pauseLuaPrintIcon.Icon = FontAwesomeIcon.Pause;
                }
                else
                {
                    pauseLuaPrintButton.ToolTip =
                        TryFindResource("LuaContinue") as string ?? "?!";
                    pauseLuaPrintIcon.Icon = FontAwesomeIcon.Play;
                }
            }

            if (Dispatcher.CheckAccess())
                ApplyUi();
            else
                Dispatcher.BeginInvoke(
                    System.Windows.Threading.DispatcherPriority.Background,
                    new Action(ApplyUi)
                );

            _luaLogPrintable = value;
            _luaLogPump.Printable = value;
        }
    }

    private void LuaApis_PrintLuaLog(object sender, EventArgs e)
    {
        if (sender is string log)
            _luaLogPump.Enqueue(log);
    }

    /// <summary>
    /// Lua 日志一批渲染（由 LuaLogPump 在后台线程触发）。
    /// 先在后台合并多批，再以 Background 优先级异步追加到 UI，
    /// 避免日志刷新和拖拽分隔条/输入抢 UI 线程。
    /// </summary>
    private void OnLuaLogFlush(string logs)
    {
        if (string.IsNullOrEmpty(logs) || Tools.Global.isMainWindowsClosed)
            return;

        lock (_luaLogPendingLock)
        {
            _luaLogPending.Append(logs);
            if (_luaLogFlushQueued)
                return;
            _luaLogFlushQueued = true;
        }

        Dispatcher.BeginInvoke(
            System.Windows.Threading.DispatcherPriority.Background,
            new Action(FlushLuaLogToUi)
        );
    }

    /// <summary>把合并后的 Lua 日志追加到控件（UI 线程执行）。</summary>
    private void FlushLuaLogToUi()
    {
        string logs;
        lock (_luaLogPendingLock)
        {
            logs = _luaLogPending.ToString();
            _luaLogPending.Clear();
            _luaLogFlushQueued = false;
        }
        if (string.IsNullOrEmpty(logs) || Tools.Global.isMainWindowsClosed)
            return;

        //有选中文本时临时禁用，避免 WPF 在追加时反复重排选中区域（原逻辑）
        var hadSelection = luaLogTextBox.SelectionLength > 0;
        if (hadSelection)
            luaLogTextBox.IsEnabled = false;
        try
        {
            if (_luaLogPump.Count >= 1000)
            {
                luaLogTextBox.Clear();
                luaLogTextBox.AppendText(
                    "Lua log too long, auto clear.\r\n" + "more logs see lua log file.\r\n"
                );
                _luaLogPump.Reset();
            }
            luaLogTextBox.AppendText(logs);

            //只在原本就贴着底部时跟随滚动，向上翻看历史时不强行拉回
            if (
                luaLogTextBox.VerticalOffset + luaLogTextBox.ViewportHeight
                >= luaLogTextBox.ExtentHeight - 1
            )
                luaLogTextBox.ScrollToEnd();

            //单行很长的日志（Lua 表等）也要有上限，避免 TextBox 无限膨胀
            if (luaLogTextBox.Text.Length > LuaLogMaxChars)
            {
                var text = luaLogTextBox.Text;
                var keep = LuaLogMaxChars / 2;
                var cut = text.LastIndexOf('\n', text.Length - keep - 1);
                luaLogTextBox.Text =
                    cut >= 0 ? text.Substring(cut + 1) : text.Substring(text.Length - keep);
            }
        }
        finally
        {
            if (hadSelection)
                luaLogTextBox.IsEnabled = true;
        }
    }

    private void luaLogTextBox_MouseLeave(object sender, MouseEventArgs e)
    {
        luaLogTextBox.IsEnabled = true;
    }

    private void StopLuaButton_Click(object sender, RoutedEventArgs e)
    {
        _luaLogPump.Reset();
        if (!LuaEnv.LuaRunEnv.isRunning)
        {
            luaLogTextBox.Clear();
            luaScriptEditorGrid.Visibility = Visibility.Visible;
            luaLogShowGrid.Visibility = Visibility.Collapsed;
            luaLogPrintable = true;

            stopLuaOrExitIcon.Icon = FontAwesomeIcon.Stop;
            stopLuaButton.ToolTip = TryFindResource("LuaStop") as string ?? "?!";
        }
        else
        {
            stopLuaOrExitIcon.Icon = FontAwesomeIcon.SignOut;
            stopLuaButton.ToolTip = TryFindResource("LuaQuit") as string ?? "?!";
        }
        luaLogPrintable = true;
        LuaEnv.LuaRunEnv.StopLua("");

        pauseLuaPrintButton.ToolTip = TryFindResource("LuaOverload") as string ?? "?!";
        pauseLuaPrintIcon.Icon = FontAwesomeIcon.Refresh;
    }

    private void LuaRunEnv_LuaRunError(object sender, EventArgs e)
    {
        luaLogPrintable = true;
    }

    private void PauseLuaPrintButton_Click(object sender, RoutedEventArgs e)
    {
        if (!LuaEnv.LuaRunEnv.isRunning)
        {
            stopLuaOrExitIcon.Icon = FontAwesomeIcon.Stop;
            stopLuaButton.ToolTip = TryFindResource("LuaStop") as string ?? "?!";
            LuaEnv.LuaRunEnv.New($"user_script_run/{_vm.LuaEditor.SelectedFile}.lua");
            LuaEnv.LuaRunEnv.canRun = true;
            luaLogPrintable = true;
        }
        else
        {
            luaLogPrintable = !luaLogPrintable;
        }
    }

    private void SendLuaScriptButton_Click(object sender, RoutedEventArgs e)
    {
        LuaEnv.LuaRunEnv.RunCommand(runOneLineLuaTextBox.Text);
        //runOneLineLuaTextBox.Clear();
    }

    private void RunOneLineLuaTextBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
            LuaEnv.LuaRunEnv.RunCommand(runOneLineLuaTextBox.Text);
    }

    private void ScriptShareButton_Click(object sender, RoutedEventArgs e)
    {
        //切到应用内的「社区脚本」页；页内可切换官方 / 本项目来源
        foreach (TabItem item in mainTabControl.Items)
        {
            if (item.Content == OnlineScriptsFrame)
            {
                mainTabControl.SelectedItem = item;
                return;
            }
        }

        try
        {
            System.Diagnostics.Process.Start(
                "https://github.com/Eureka12138github/llcom-y/tree/master/community-scripts"
            );
        }
        catch (System.Exception ex)
        {
            Tools.Logger.Swallowed("online scripts", ex);
        }
    }

    private void MenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem menuItem && menuItem.Tag is string language)
        {
            Tools.Global.setting.language = language;
            RefreshWindowLocalization();
        }
    }

    //id序号右击事件
    private void TextBlock_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement element || element.Tag is not ToSendData data)
            return;
        Tuple<bool, string> ret = Tools.InputDialog.OpenDialog(
            TryFindResource("QuickSendChangeIdButton") as string ?? "?!",
            data.id.ToString(),
            (TryFindResource("QuickSendChangeIdTitle") as string ?? "?!") + data.id.ToString()
        );

        if (!ret.Item1)
            return;
        var qs = _vm.QuickSend;
        qs.CheckIds();
        if (ret.Item2.Trim().Length == 0) //留空删除该项目
        {
            qs.Items.RemoveAt(data.id - 1);
        }
        else
        {
            int index = -1;
            int.TryParse(ret.Item2, out index);
            if (index == data.id || index <= 0 || index > qs.Items.Count)
                return;
            //移动到指定位置
            var item = qs.Items[data.id - 1];
            qs.Items.RemoveAt(data.id - 1);
            qs.Items.Insert(index - 1, item);
        }
        qs.Save();
    }

    private void sentCountTextBlock_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        Tools.Global.setting.SentCount = 0;
    }

    private void receivedCountTextBlock_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        Tools.Global.setting.ReceivedCount = 0;
    }

    private void QuickListNameStackPanel_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        _vm.QuickSend.RenamePageCommand.Execute(null);
    }

    private void pauseLuaPrintButton_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        luaLogTextBox.Clear();
    }

    private void textEditor_TextChanged(object sender, EventArgs e)
    {
        _vm.LuaEditor.OnTextChanged();
    }

    private void uartDataFlowDocument_GotFocus(object sender, RoutedEventArgs e)
    {
        if (Tools.Global.setting.terminal)
            dataShowFrame.BorderBrush = ThemeService.GetBrush(
            "Brush.State.Success",
            Color.FromRgb(0, 148, 0)
        );
    }

    private void uartDataFlowDocument_LostFocus(object sender, RoutedEventArgs e)
    {
        dataShowFrame.BorderBrush = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0));
    }

    private void uartDataFlowDocument_PreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        if (e.TextComposition.Text.Length < 1 || !Tools.Global.setting.terminal)
            return;
        if (Tools.Global.uart.IsOpen())
            try
            {
                Tools.Global.uart.SendData(Encoding.ASCII.GetBytes(e.TextComposition.Text));
            }
            catch (System.Exception ex) { Tools.Logger.Swallowed("main window ui", ex); }
    }

    private void uartDataFlowDocument_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (
            !(Keyboard.IsKeyDown(Key.LeftCtrl) || Keyboard.IsKeyDown(Key.RightCtrl))
            || !Tools.Global.setting.terminal
        )
            return;
        if (e.Key >= Key.A && e.Key <= Key.Z && Tools.Global.uart.IsOpen())
            try
            {
                Tools.Global.uart.SendData(new byte[] { (byte)((int)e.Key - (int)Key.A + 1) });
            }
            catch (System.Exception ex) { Tools.Logger.Swallowed("main window ui", ex); }
    }

    private void ScriptIcon_Click(object sender, MouseButtonEventArgs e)
    {
        // 点击📜图标时配置接收脚本
        if (sender is not TextBlock icon || icon.Tag is not ToSendData data)
            return;
        recvScriptCombo.ItemsSource = Directory
            .GetFiles(Global.ProfilePath + "user_script_recv_convert", "*.lua")
            .Select(System.IO.Path.GetFileNameWithoutExtension)
            .ToList();
        recvScriptPopup.PlacementTarget = icon;
        recvScriptCombo.Tag = data;
        recvScriptCombo.SelectedItem = data.recvScriptPath ?? "";
        recvScriptCombo.IsDropDownOpen = true;
        recvScriptPopup.IsOpen = false;
        recvScriptPopup.IsOpen = true;

        // 打开对话框，选择接收脚本
        //System.Windows.Forms.OpenFileDialog dialog = new System.Windows.Forms.OpenFileDialog();
        //dialog.Filter = "Lua脚本文件 (*.lua)|*.lua|所有文件 (*.*)|*.*";
        //dialog.InitialDirectory = System.IO.Path.Combine(Tools.Global.ProfilePath, "user_script_recv_convert");

        //if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        //{
        //    data.recvScriptPath = System.IO.Path.GetFileNameWithoutExtension(dialog.FileName);
        //    //SaveSendList(null, EventArgs.Empty);
        //}
    }

    private void ScriptIcon_RightClick(object sender, MouseButtonEventArgs e)
    {
        // 右击📜图标时清除接收脚本
        if (sender is not TextBlock icon || icon.Tag is not ToSendData data)
            return;

        // 清除接收脚本项
        if (!string.IsNullOrEmpty(data.recvScriptPath))
        {
            data.recvScriptPath = "";
            //SaveSendList(null, EventArgs.Empty);
        }
    }

    private void recvScriptCombo_DropDownClosed(object sender, EventArgs e)
    {
        if (sender is not ComboBox me || me.Tag is not ToSendData data)
            return;
        string? newItem = me.SelectedItem as string;
        if (data.recvScriptPath != newItem)
            data.recvScriptPath = newItem ?? "";
        recvScriptPopup.IsOpen = false;
        me.SelectedItem = null;
    }

    [DllImport("user32")]
    public static extern IntPtr SetFocus(IntPtr hWnd);

    private async void ScriptParaIcon_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is not TextBlock icon || icon.Tag is not ToSendData data)
            return;

        recvScriptParaBox.Tag = data;
        recvScriptParaBox.Text = data.recvScriptPara;
        recvScriptParaBox.ScrollToEnd();
        recvScriptParaPopup.PlacementTarget = icon;
        recvScriptParaPopup.IsOpen = false;
        await Task.Yield();
        recvScriptParaPopup.IsOpen = true;
        await Task.Yield();
        if (PresentationSource.FromVisual(recvScriptParaPopup.Child) is not HwndSource source)
            return;
        SetFocus(source.Handle);
        await Task.Yield();
        Keyboard.Focus(recvScriptParaBox);
    }

    private void ScriptParaIcon_RightClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is not TextBlock icon || icon.Tag is not ToSendData data)
            return;

        if (!string.IsNullOrEmpty(data.recvScriptPara))
        {
            data.recvScriptPara = "";
            //SaveSendList(null, EventArgs.Empty);
        }
    }

    private void ScriptParaConfirm_Click(object sender, MouseButtonEventArgs e)
    {
        if (
            sender is not TextBlock icon
            || icon.Tag is not TextEditor t
            || t.Tag is not ToSendData data
        )
            return;

        data.recvScriptPara = t.Text;
        //SaveSendList(null, EventArgs.Empty);
        recvScriptParaPopup.IsOpen = false;
    }

    private void ScriptParaCancel_Click(object sender, MouseButtonEventArgs e)
    {
        recvScriptParaPopup.IsOpen = false;
    }

    // ===== “串口设置”页参数下拉 =====

    /// <summary>
    /// 串口设置里的下拉参数支持“鼠标悬停 + 滚轮”直接切换，不需要先展开下拉。
    /// 字符编码不参与（不常改，滚轮容易误操作）；下拉展开时保持滚轮滚动列表的原行为。
    /// </summary>
    private void AttachSerialComboWheel()
    {
        ComboBox[] combos =
        {
            serialPortsListComboBox,
            baudRateComboBox,
            mainDataBitsComboBox,
            mainDataCheckComboBox,
            mainStopBitComboBox,
        };
        foreach (var combo in combos)
            combo.PreviewMouseWheel += SerialCombo_PreviewMouseWheel;
    }

    private void SerialCombo_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (
            sender is not ComboBox combo
            || !combo.IsEnabled
            || combo.IsDropDownOpen
            || combo.Items.Count == 0
        )
            return;

        var step = e.Delta > 0 ? -1 : 1;
        var index = combo.SelectedIndex;
        if (index < 0)
            index = step > 0 ? -1 : combo.Items.Count;

        var next = index + step;
        if (next >= 0 && next < combo.Items.Count)
            combo.SelectedIndex = next;

        // 滚轮已经用于切换选项，不再让它滚动外层的设置页
        e.Handled = true;
    }

    private void MainDataBitsComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (mainDataBitsComboBox.SelectedItem != null)
            Tools.Global.setting.dataBits = mainDataBitsComboBox.SelectedIndex + 5;
    }

    private void MainStopBitComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (mainStopBitComboBox.SelectedItem != null)
            Tools.Global.setting.stopBit = mainStopBitComboBox.SelectedIndex + 1;
    }

    private void MainDataCheckComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (mainDataCheckComboBox.SelectedItem != null)
            Tools.Global.setting.parity = mainDataCheckComboBox.SelectedIndex;
    }

    private void MainEncodingComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (
            mainEncodingComboBox.SelectedItem is ComboBoxItem c
            && c.Tag is int cp
            && cp != Tools.Global.setting.encoding
        )
            Tools.Global.setting.encoding = cp;
    }
}
