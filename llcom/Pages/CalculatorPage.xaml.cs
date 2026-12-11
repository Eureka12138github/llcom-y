using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using FontAwesomeControl = FontAwesome.WPF.FontAwesome;
using FontAwesomeIcon = FontAwesome.WPF.FontAwesomeIcon;
using llcom.Services;

namespace llcom.Pages;

/// <summary>
/// 计算器小工具：多进制同步显示、IEEE-754 浮点解析、位运算。
/// 核心换算逻辑在 <see cref="CalculatorMath"/>，本类只处理界面状态。
/// </summary>
public partial class CalculatorPage : Page
{
    private ulong _value;
    private int _width = 32;
    private int _inputBase = 16;
    private bool _ready;
    private bool _suppressInput;

    //复制成功后的短暂反馈（绿色对勾 + 「已复制」提示）
    private readonly DispatcherTimer _copyFeedbackTimer = new()
    {
        Interval = TimeSpan.FromMilliseconds(1200),
    };
    private Button? _copyFeedbackButton;
    private FontAwesomeControl? _copyFeedbackIcon;

    public CalculatorPage()
    {
        InitializeComponent();

        _copyFeedbackTimer.Tick += (_, _) => ResetCopyFeedback();
        Unloaded += (_, _) => ResetCopyFeedback();

        _ready = true;
        Width32Radio.IsChecked = true;
        BigEndianRadio.IsChecked = true;
        InputBaseBox.SelectedIndex = 0;

        UpdateDisplays();
        UpdateInputText();
        UpdateFloatResults();
        UpdateFloatToHexResults();
    }

    private ulong Mask => CalculatorMath.Mask(_width);

    private void Width_Checked(object sender, RoutedEventArgs e)
    {
        if (!_ready || sender is not RadioButton radio || radio.Tag is not string tag)
            return;
        if (!int.TryParse(tag, NumberStyles.Integer, CultureInfo.InvariantCulture, out var bits))
            return;

        _width = bits;
        _value &= Mask;
        UpdateDisplays();
        UpdateInputText();
    }

    private void InputBase_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready || InputBaseBox.SelectedItem is not ComboBoxItem item)
            return;
        if (!int.TryParse(item.Tag?.ToString(), out var baseValue))
            return;

        _inputBase = baseValue;
        UpdateInputText();
        ClearError();
    }

    private void InputBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_ready || _suppressInput)
            return;

        var text = InputBox.Text;
        if (string.IsNullOrWhiteSpace(text))
        {
            //清空输入框时归零，避免下方各进制残留上一次的有效值
            _value = 0;
            ClearError();
            UpdateDisplays();
            return;
        }

        if (CalculatorMath.TryParseValue(text, _inputBase, out var parsed))
        {
            _value = parsed & Mask;
            ClearError();
            UpdateDisplays();
        }
        else
        {
            ShowError(TryFindResource("CalculatorInvalid") as string ?? "Invalid input");
        }
    }

    private void FloatInput_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_ready)
            return;

        //不要在 TextChanged 里反复改写输入文本：WPF 的 MaxLength、光标位置和
        //重入事件叠加时，长按按键可能触发异常。解析函数会自行忽略空格/分隔符，
        //非法输入只显示「—」。
        UpdateFloatResults();
    }

    private void FloatToHexInput_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_ready)
            return;

        UpdateFloatToHexResults();
    }

    private void Endian_Checked(object sender, RoutedEventArgs e)
    {
        if (_ready)
        {
            UpdateFloatResults();
            UpdateFloatToHexResults();
        }
    }

    private void ExpressionBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_ready)
            UpdateExpressionResult();
    }

    private void UpdateExpressionResult()
    {
        if (string.IsNullOrWhiteSpace(ExpressionBox.Text))
        {
            ExpressionResult.Text = "—";
            ExpressionErrorText.Visibility = Visibility.Collapsed;
            return;
        }

        if (ExpressionEvaluator.TryEvaluate(ExpressionBox.Text, out var value, out var error))
        {
            ExpressionResult.Text = value.ToString("G15", CultureInfo.InvariantCulture);
            ExpressionErrorText.Visibility = Visibility.Collapsed;
            return;
        }

        ExpressionResult.Text = "—";
        ExpressionErrorText.Text =
            error == ExpressionError.DivideByZero
                ? TryFindResource("CalculatorDivideByZero") as string ?? "Division by zero"
                : TryFindResource("CalculatorExpressionInvalid") as string ?? "Invalid expression";
        ExpressionErrorText.Visibility = Visibility.Visible;
    }

    private void CopyValue_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.Tag is not TextBox box)
            return;
        if (string.IsNullOrEmpty(box.Text))
            return;

        try
        {
            Clipboard.SetText(box.Text);
            ShowCopyFeedback(button);
        }
        catch (Exception ex)
        {
            Tools.Logger.Swallowed("calculator clipboard", ex);
        }
    }

    /// <summary>复制成功后把图标短暂变成绿色对勾，并把提示改为「已复制」。</summary>
    private void ShowCopyFeedback(Button button)
    {
        ResetCopyFeedback();
        if (button.Content is not FontAwesomeControl icon)
            return;

        _copyFeedbackButton = button;
        _copyFeedbackIcon = icon;
        icon.Icon = FontAwesomeIcon.Check;
        icon.SetResourceReference(TextBlock.ForegroundProperty, "Brush.State.Success");
        button.ToolTip = TryFindResource("CalculatorCopied") as string ?? "Copied";
        _copyFeedbackTimer.Start();
    }

    private void ResetCopyFeedback()
    {
        _copyFeedbackTimer.Stop();

        if (_copyFeedbackIcon != null)
        {
            _copyFeedbackIcon.Icon = FontAwesomeIcon.Copy;
            _copyFeedbackIcon.SetResourceReference(
                TextBlock.ForegroundProperty,
                "Brush.Icon.Neutral"
            );
        }

        _copyFeedbackButton?.ClearValue(FrameworkElement.ToolTipProperty);
        _copyFeedbackButton = null;
        _copyFeedbackIcon = null;
    }

    private void BitOp_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button)
            return;

        var op = button.Tag?.ToString() ?? "";
        var operand = 0UL;
        if (op != "not")
        {
            if (!CalculatorMath.TryParseValue(OperandBox.Text, _inputBase, out operand))
            {
                ShowError(
                    TryFindResource("CalculatorInvalidOperand") as string ?? "Invalid operand"
                );
                return;
            }
        }

        if (!CalculatorMath.TryApplyBitOp(_value, operand, op, _width, out var result))
            return;

        _value = result;
        ClearError();
        UpdateDisplays();
        UpdateInputText();
    }

    private void UpdateDisplays()
    {
        HexBox.Text = CalculatorMath.FormatHex(_value, _width);
        BinBox.Text = CalculatorMath.FormatBin(_value, _width);
        OctBox.Text = CalculatorMath.FormatOct(_value, _width);
        DecBox.Text = _value.ToString(CultureInfo.InvariantCulture);
    }

    private void UpdateInputText()
    {
        _suppressInput = true;
        InputBox.Text = _inputBase switch
        {
            10 => _value.ToString(CultureInfo.InvariantCulture),
            8 => CalculatorMath.ToBaseString(_value, 8),
            2 => CalculatorMath.ToBaseString(_value, 2),
            _ => _value.ToString("X", CultureInfo.InvariantCulture),
        };
        _suppressInput = false;
    }

    private void UpdateFloatResults()
    {
        var bigEndian = BigEndianRadio.IsChecked == true;

        Float32Result.Text = CalculatorMath.FormatFloat(
            Float32Input.Text,
            4,
            bigEndian,
            out _
        );
        Float64Result.Text = CalculatorMath.FormatFloat(
            Float64Input.Text,
            8,
            bigEndian,
            out _
        );
    }

    private void UpdateFloatToHexResults()
    {
        var bigEndian = BigEndianRadio.IsChecked == true;

        Float32ToHexResult.Text = CalculatorMath.FormatFloatToHex(
            Float32ToHexInput.Text,
            4,
            bigEndian,
            out _
        );
        Float64ToHexResult.Text = CalculatorMath.FormatFloatToHex(
            Float64ToHexInput.Text,
            8,
            bigEndian,
            out _
        );
    }

    private void ShowError(string message)
    {
        InputErrorText.Text = message;
        InputErrorText.Visibility = Visibility.Visible;
    }

    private void ClearError()
    {
        InputErrorText.Visibility = Visibility.Collapsed;
    }
}