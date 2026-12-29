using System;
using System.Globalization;

namespace llcom.Services;

/// <summary>电参数计算的供电类型。</summary>
internal enum ElectricPhase
{
    Dc,
    SinglePhaseAc,
    ThreePhaseAc,
}

/// <summary>电能-功率-时间换算里要求解的目标量。</summary>
internal enum ElectricSolveTarget
{
    Energy,
    Power,
    Time,
}

/// <summary>功率因数输入方式：直接输入 PF，或按角度（度）取 cos / sin。</summary>
internal enum PowerFactorInputMode
{
    PowerFactor,
    CosAngle,
    SinAngle,
}

/// <summary>一次功率计算的结果：有功（可为负）、视在、无功大小（单位分别为 W / VA / var）。</summary>
internal readonly struct ElectricPowerResult
{
    public ElectricPowerResult(double active, double apparent, double reactive)
    {
        Active = active;
        Apparent = apparent;
        Reactive = reactive;
    }

    public double Active { get; }
    public double Apparent { get; }
    public double Reactive { get; }
}

/// <summary>
/// 计算器小工具的电参数换算：直流 / 单相交流 / 三相平衡功率，以及电能-功率-时间互换。
/// 独立出来便于单元测试，页面只负责界面状态。
/// </summary>
internal static class ElectricMath
{
    private const double Sqrt3 = 1.7320508075688772;

    /// <summary>电压单位倍率：V、mV、kV。</summary>
    public static readonly double[] VoltageUnitFactors = { 1, 0.001, 1000 };

    /// <summary>电流单位倍率：A、mA、kA。</summary>
    public static readonly double[] CurrentUnitFactors = { 1, 0.001, 1000 };

    /// <summary>功率单位倍率：W、kW（同样适用于 VA / kVA 与 var / kvar）。</summary>
    public static readonly double[] PowerUnitFactors = { 1, 1000 };

    /// <summary>电能单位倍率：Wh、kWh。</summary>
    public static readonly double[] EnergyUnitFactors = { 1, 1000 };

    /// <summary>时间单位倍率：s、min、h。</summary>
    public static readonly double[] TimeUnitFactors = { 1, 60, 3600 };

    /// <summary>
    /// 解析数值或四则运算表达式（如 "220*10"）：先按普通数字解析（支持科学计数法），
    /// 失败时用 ExpressionEvaluator 求值；非法、除零或非有限值返回 false。
    /// </summary>
    public static bool TryParseQuantity(string? text, out double value)
    {
        value = 0;
        if (TryParseFinite(text, out value))
            return true;
        if (string.IsNullOrWhiteSpace(text))
            return false;
        if (ExpressionEvaluator.TryEvaluate(text!, out var evaluated, out _))
        {
            value = evaluated;
            return true;
        }

        value = 0;
        return false;
    }

    /// <summary>解析非负数值或四则运算表达式（U / I / P / E / t），空串、负数、非法表达式返回 false。</summary>
    public static bool TryParseNonNegative(string? text, out double value)
    {
        value = 0;
        if (!TryParseQuantity(text, out var parsed) || parsed < 0)
            return false;

        value = parsed;
        return true;
    }

    /// <summary>解析功率因数 PF（支持四则运算表达式），允许 -1~1（负值表示有功为负）。</summary>
    public static bool TryParsePowerFactor(string? text, out double value)
    {
        value = 0;
        if (!TryParseQuantity(text, out var parsed) || parsed < -1 || parsed > 1)
            return false;

        value = parsed;
        return true;
    }

    /// <summary>
    /// 按输入模式解析功率因数：PowerFactor 直接输入 PF（-1~1）；
    /// CosAngle / SinAngle 输入角度（度，可为四则运算表达式），分别取 cos / sin 作为 PF。
    /// </summary>
    public static bool TryParsePowerFactor(
        PowerFactorInputMode mode,
        string? text,
        out double value
    )
    {
        value = 0;
        if (mode == PowerFactorInputMode.PowerFactor)
            return TryParsePowerFactor(text, out value);
        if (mode != PowerFactorInputMode.CosAngle && mode != PowerFactorInputMode.SinAngle)
            return false;
        if (!TryParseQuantity(text, out var degrees))
            return false;

        var parsed = EvaluateTrigAngle(degrees, mode == PowerFactorInputMode.CosAngle);
        if (double.IsNaN(parsed) || double.IsInfinity(parsed))
            return false;

        value = Math.Max(-1.0, Math.Min(1.0, parsed));
        return true;
    }

    /// <summary>
    /// 计算功率：直流只用有功 P = U×I；交流 S = U×I、P = S×PF（PF 取 -1~1，可为负）、
    /// Q = S×√(1−PF²)（大小），三相平衡（线电压 / 线电流）时 S / P / Q 各乘 √3。
    /// </summary>
    public static bool TryCalculatePower(
        ElectricPhase phase,
        double voltage,
        double current,
        double powerFactor,
        out ElectricPowerResult result
    )
    {
        result = default;
        if (!IsFiniteNonNegative(voltage) || !IsFiniteNonNegative(current))
            return false;

        if (phase == ElectricPhase.Dc)
        {
            var active = voltage * current;
            if (!IsFiniteNonNegative(active))
                return false;

            result = new ElectricPowerResult(active, active, 0);
            return true;
        }

        if (phase != ElectricPhase.SinglePhaseAc && phase != ElectricPhase.ThreePhaseAc)
            return false;
        if (!IsFinite(powerFactor) || powerFactor < -1 || powerFactor > 1)
            return false;

        var factor = phase == ElectricPhase.ThreePhaseAc ? Sqrt3 : 1;
        var apparent = voltage * current * factor;
        var activePower = apparent * powerFactor;
        var reactive = apparent * Math.Sqrt(Math.Max(0, 1 - powerFactor * powerFactor));
        if (
            !IsFiniteNonNegative(apparent)
            || !IsFinite(activePower)
            || !IsFiniteNonNegative(reactive)
        )
            return false;

        result = new ElectricPowerResult(activePower, apparent, reactive);
        return true;
    }

    /// <summary>
    /// 电能-功率-时间互换（E = P×t）。输入值按各自单位换算成 W / Wh / s 计算，结果换算回目标量所选单位。
    /// 求电能 / 求功率要求时间 &gt; 0；求时间要求功率 &gt; 0。非法参数或溢出返回 false。
    /// </summary>
    public static bool TrySolveEnergyPowerTime(
        ElectricSolveTarget target,
        double power,
        int powerUnit,
        double energy,
        int energyUnit,
        double time,
        int timeUnit,
        out double result,
        out int resultUnit
    )
    {
        result = 0;
        resultUnit = 0;
        if (
            powerUnit < 0
            || powerUnit >= PowerUnitFactors.Length
            || energyUnit < 0
            || energyUnit >= EnergyUnitFactors.Length
            || timeUnit < 0
            || timeUnit >= TimeUnitFactors.Length
        )
            return false;

        switch (target)
        {
            case ElectricSolveTarget.Energy:
            {
                if (!IsFiniteNonNegative(power) || !IsFiniteNonNegative(time) || time <= 0)
                    return false;
                resultUnit = energyUnit;
                var pW = power * PowerUnitFactors[powerUnit];
                var tSec = time * TimeUnitFactors[timeUnit];
                return Finish(pW * tSec / 3600 / EnergyUnitFactors[energyUnit], out result);
            }

            case ElectricSolveTarget.Power:
            {
                if (!IsFiniteNonNegative(energy) || !IsFiniteNonNegative(time) || time <= 0)
                    return false;
                resultUnit = powerUnit;
                var eWh = energy * EnergyUnitFactors[energyUnit];
                var tSeconds = time * TimeUnitFactors[timeUnit];
                return Finish(
                    eWh * 3600 / tSeconds / PowerUnitFactors[powerUnit],
                    out result
                );
            }

            case ElectricSolveTarget.Time:
            {
                if (!IsFiniteNonNegative(energy) || !IsFiniteNonNegative(power) || power <= 0)
                    return false;
                resultUnit = timeUnit;
                var energyWh = energy * EnergyUnitFactors[energyUnit];
                var powerW = power * PowerUnitFactors[powerUnit];
                var seconds = energyWh * 3600 / powerW;
                return Finish(seconds / TimeUnitFactors[timeUnit], out result);
            }

            default:
                return false;
        }
    }

    /// <summary>
    /// 把以所选单位输入的数值换算为基准单位（V / A / W 等）；非法输入或单位索引越界返回 false。
    /// </summary>
    public static bool TryFromUnit(
        double value,
        double[] unitFactors,
        int unitIndex,
        out double baseValue
    )
    {
        baseValue = 0;
        if (!IsFiniteNonNegative(value) || unitIndex < 0 || unitIndex >= unitFactors.Length)
            return false;

        var converted = value * unitFactors[unitIndex];
        if (!IsFiniteNonNegative(converted))
            return false;

        baseValue = converted;
        return true;
    }

    /// <summary>把基准单位的结果换算为所选单位并格式化（允许负值）；非法值或单位索引越界返回占位符「—」。</summary>
    public static string FormatFromBase(double baseValue, double[] unitFactors, int unitIndex)
    {
        if (!IsFinite(baseValue) || unitIndex < 0 || unitIndex >= unitFactors.Length)
            return "—";
        return FormatNumber(baseValue / unitFactors[unitIndex]);
    }

    /// <summary>按 G15 有效数字输出，去掉多余尾零；非法值返回占位符「—」。</summary>
    public static string FormatNumber(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
            return "—";
        if (value == 0)
            return "0";
        return value.ToString("G15", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// 角度（度）求 cos / sin；对 90° 的整数倍直接返回精确值，
    /// 避免 Math.Cos(90°)、Math.Sin(180°) 等产生 6.12e-17 之类的浮点误差。
    /// </summary>
    private static double EvaluateTrigAngle(double degrees, bool isCos)
    {
        var normalized = degrees % 360.0;
        if (normalized < 0)
            normalized += 360.0;

        var remainder = normalized % 90.0;
        if (remainder < 1e-12 || 90.0 - remainder < 1e-12)
        {
            var quarter = (int)Math.Round(normalized / 90.0) % 4;
            if (isCos)
            {
                if (quarter == 0)
                    return 1;
                if (quarter == 2)
                    return -1;
                return 0;
            }
            if (quarter == 1)
                return 1;
            if (quarter == 3)
                return -1;
            return 0;
        }

        var radians = normalized * (Math.PI / 180.0);
        return isCos ? Math.Cos(radians) : Math.Sin(radians);
    }

    private static bool TryParseFinite(string? text, out double value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text))
            return false;
        var trimmed = text!.Trim();
        if (
            !double.TryParse(
                trimmed,
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out var parsed
            )
        )
            return false;
        if (double.IsNaN(parsed) || double.IsInfinity(parsed))
            return false;

        value = parsed;
        return true;
    }

    private static bool Finish(double value, out double result)
    {
        result = 0;
        if (!IsFiniteNonNegative(value))
            return false;
        result = value;
        return true;
    }

    private static bool IsFinite(double value) =>
        !double.IsNaN(value) && !double.IsInfinity(value);

    private static bool IsFiniteNonNegative(double value) => IsFinite(value) && value >= 0;
}
