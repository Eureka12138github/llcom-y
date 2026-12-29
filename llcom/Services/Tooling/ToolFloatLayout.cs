using System;

namespace llcom.Services.Tooling;

/// <summary>
/// 工具悬浮窗的默认尺寸、放置位置与工作区限制。
/// 纯数值计算（不依赖 WPF 类型），便于单元测试。
/// </summary>
public static class ToolFloatLayout
{
    public const double DefaultWidth = 440;
    public const double DefaultHeight = 660;
    public const double MinWidth = 320;
    public const double MinHeight = 320;

    /// <summary>窗口与工作区边缘保留的间距。</summary>
    public const double EdgeMargin = 8;

    /// <summary>同时固定多个工具时，每个新窗口相对前一个的错位距离。</summary>
    public const double CascadeStep = 24;

    /// <summary>默认位置：贴近主窗口右侧（原侧边栏位置）。</summary>
    public const double AnchorRightGap = 48;

    /// <summary>默认位置：主窗口顶部向下偏移，避开标题栏。</summary>
    public const double AnchorTopGap = 72;

    public readonly struct Bounds
    {
        public Bounds(double left, double top, double width, double height)
        {
            Left = left;
            Top = top;
            Width = width;
            Height = height;
        }

        public double Left { get; }

        public double Top { get; }

        public double Width { get; }

        public double Height { get; }
    }

    /// <summary>
    /// 计算新悬浮窗的默认位置和尺寸：优先贴近主窗口右侧，多开时依次错开，
    /// 最后限制在工作区内保证整个窗口可见。
    /// 主窗口未处于普通状态（最大化/最小化）时传 0 尺寸，改为贴工作区右侧。
    /// </summary>
    public static Bounds GetDefaultBounds(
        double areaLeft,
        double areaTop,
        double areaWidth,
        double areaHeight,
        double mainLeft,
        double mainTop,
        double mainWidth,
        double mainHeight,
        int cascadeIndex
    )
    {
        var maxWidth = Math.Max(1, areaWidth - EdgeMargin * 2);
        var maxHeight = Math.Max(1, areaHeight - EdgeMargin * 2);
        var width = ClampDimension(DefaultWidth, MinWidth, maxWidth);
        var height = ClampDimension(DefaultHeight, MinHeight, maxHeight);

        var hasMain = mainWidth > 0 && mainHeight > 0;
        var left = hasMain
            ? mainLeft + mainWidth - width - AnchorRightGap
            : areaLeft + areaWidth - width - EdgeMargin - AnchorRightGap;
        var top = (hasMain ? mainTop : areaTop) + AnchorTopGap;

        var offset = Math.Max(0, cascadeIndex) * CascadeStep;
        return Clamp(
            left + offset,
            top + offset,
            width,
            height,
            areaLeft,
            areaTop,
            areaWidth,
            areaHeight
        );
    }

    /// <summary>把给定的窗口位置和尺寸限制在工作区内，并保证不小于最小尺寸（工作区更小时以工作区为准）。</summary>
    public static Bounds Clamp(
        double left,
        double top,
        double width,
        double height,
        double areaLeft,
        double areaTop,
        double areaWidth,
        double areaHeight
    )
    {
        var maxWidth = Math.Max(1, areaWidth - EdgeMargin * 2);
        var maxHeight = Math.Max(1, areaHeight - EdgeMargin * 2);
        var clampedWidth = ClampDimension(width, MinWidth, maxWidth);
        var clampedHeight = ClampDimension(height, MinHeight, maxHeight);

        var minLeft = areaLeft + EdgeMargin;
        var minTop = areaTop + EdgeMargin;
        var maxLeft = Math.Max(minLeft, areaLeft + areaWidth - clampedWidth - EdgeMargin);
        var maxTop = Math.Max(minTop, areaTop + areaHeight - clampedHeight - EdgeMargin);

        return new Bounds(
            Math.Min(Math.Max(left, minLeft), maxLeft),
            Math.Min(Math.Max(top, minTop), maxTop),
            clampedWidth,
            clampedHeight
        );
    }

    private static double ClampDimension(double value, double min, double max)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
            value = min;
        var effectiveMin = Math.Min(min, max);
        return Math.Max(effectiveMin, Math.Min(value, max));
    }
}
