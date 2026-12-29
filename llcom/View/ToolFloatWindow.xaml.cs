using System;
using System.Windows;
using System.Windows.Controls;
using llcom.Services;
using llcom.Services.Tooling;

namespace llcom.View;

/// <summary>
/// 小工具悬浮窗：承载从侧边栏移出的同一个工具 Frame，始终置顶。
/// 关闭窗口（标题栏关闭按钮或「收回侧边栏」）后由 MainWindow 把 Frame 放回侧边栏。
/// </summary>
public partial class ToolFloatWindow : Window
{
    public ToolFloatWindow(ToolDefinition tool, Frame page)
    {
        InitializeComponent();
        Tool = tool;
        Page = page;
        ToolContentHost.Children.Add(page);
        SetToolTitle(tool.FallbackTitle);
    }

    public ToolDefinition Tool { get; }

    public Frame Page { get; }

    /// <summary>更新窗口标题和标题条文字（创建时与切换语言时调用）。</summary>
    public void SetToolTitle(string toolTitle)
    {
        ToolTitleText.Text = toolTitle;
        var pattern =
            (TryFindResource("ToolFloatWindowTitle") as string)
            ?? (Application.Current?.TryFindResource("ToolFloatWindowTitle") as string);
        Title = string.IsNullOrWhiteSpace(pattern)
            ? toolTitle
            : pattern!.Replace("{0}", toolTitle);
    }

    /// <summary>把工具页从窗口移除（收回侧边栏时由 MainWindow 调用）。</summary>
    public void DetachContent() => ToolContentHost.Children.Remove(Page);

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ThemeService.ApplyWindowChrome(this);
    }

    private void DockButton_Click(object sender, RoutedEventArgs e) => Close();
}
