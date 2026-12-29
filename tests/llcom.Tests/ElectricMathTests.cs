using System;
using llcom.Services;
using Xunit;

namespace llcom.Tests
{
    public class ElectricMathTests
    {
        [Fact]
        public void TryCalculatePower_DcUsesVoltageTimesCurrent()
        {
            Assert.True(
                ElectricMath.TryCalculatePower(ElectricPhase.Dc, 12, 2, 1, out var result)
            );
            Assert.Equal(24, result.Active, 9);
            Assert.Equal(24, result.Apparent, 9);
            Assert.Equal(0, result.Reactive, 9);
        }

        [Fact]
        public void TryCalculatePower_SinglePhaseAcUsesPowerTriangle()
        {
            Assert.True(
                ElectricMath.TryCalculatePower(
                    ElectricPhase.SinglePhaseAc,
                    220,
                    5,
                    0.8,
                    out var result
                )
            );
            Assert.Equal(1100, result.Apparent, 9);
            Assert.Equal(880, result.Active, 9);
            Assert.Equal(660, result.Reactive, 9);
        }

        [Fact]
        public void TryCalculatePower_ThreePhaseBalancedMultipliesBySqrt3()
        {
            Assert.True(
                ElectricMath.TryCalculatePower(
                    ElectricPhase.ThreePhaseAc,
                    380,
                    10,
                    0.8,
                    out var result
                )
            );
            var apparent = 3800 * Math.Sqrt(3);
            Assert.Equal(apparent, result.Apparent, 6);
            Assert.Equal(apparent * 0.8, result.Active, 6);
            Assert.Equal(apparent * 0.6, result.Reactive, 6);
        }

        [Theory]
        [InlineData(0.0, 0.0, 1100.0)]
        [InlineData(1.0, 1100.0, 0.0)]
        [InlineData(-1.0, -1100.0, 0.0)]
        [InlineData(-0.8, -880.0, 660.0)]
        public void TryCalculatePower_PowerFactorBoundaries(
            double pf,
            double expectedActive,
            double expectedReactive
        )
        {
            Assert.True(
                ElectricMath.TryCalculatePower(
                    ElectricPhase.SinglePhaseAc,
                    220,
                    5,
                    pf,
                    out var result
                )
            );
            Assert.Equal(expectedActive, result.Active, 9);
            Assert.Equal(expectedReactive, result.Reactive, 9);
        }

        [Theory]
        [InlineData(-1.0, 5.0, 0.8)]
        [InlineData(220.0, -5.0, 0.8)]
        [InlineData(220.0, 5.0, -1.1)]
        [InlineData(220.0, 5.0, 1.1)]
        public void TryCalculatePower_RejectsOutOfRangeInputs(
            double voltage,
            double current,
            double pf
        )
        {
            Assert.False(
                ElectricMath.TryCalculatePower(
                    ElectricPhase.SinglePhaseAc,
                    voltage,
                    current,
                    pf,
                    out _
                )
            );
        }

        [Fact]
        public void TryCalculatePower_RejectsNaNOrInfinity()
        {
            Assert.False(
                ElectricMath.TryCalculatePower(ElectricPhase.Dc, double.NaN, 1, 1, out _)
            );
            Assert.False(
                ElectricMath.TryCalculatePower(
                    ElectricPhase.SinglePhaseAc,
                    220,
                    double.PositiveInfinity,
                    0.8,
                    out _
                )
            );
            Assert.False(
                ElectricMath.TryCalculatePower(
                    ElectricPhase.SinglePhaseAc,
                    220,
                    5,
                    double.NaN,
                    out _
                )
            );
        }

        [Theory]
        [InlineData("12", 12.0)]
        [InlineData(" 12.5 ", 12.5)]
        [InlineData("0", 0.0)]
        [InlineData("1e3", 1000.0)]
        [InlineData("+2.5", 2.5)]
        public void TryParseNonNegative_AcceptsNonNegativeNumbers(string text, double expected)
        {
            Assert.True(ElectricMath.TryParseNonNegative(text, out var value));
            Assert.Equal(expected, value, 9);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("-1")]
        [InlineData("abc")]
        [InlineData("1e")]
        [InlineData("NaN")]
        [InlineData("Infinity")]
        public void TryParseNonNegative_RejectsInvalidInput(string text)
        {
            Assert.False(ElectricMath.TryParseNonNegative(text, out _));
        }

        [Theory]
        [InlineData("220*10", 2200.0)]
        [InlineData("110*2", 220.0)]
        [InlineData("(220+10)*2", 460.0)]
        [InlineData("1000/4", 250.0)]
        [InlineData("2^10", 1024.0)]
        [InlineData("7%4", 3.0)]
        [InlineData("1+2*3", 7.0)]
        [InlineData("220×10", 2200.0)]
        [InlineData(" 12.5 ", 12.5)]
        [InlineData("1e3", 1000.0)]
        [InlineData("-5", -5.0)]
        public void TryParseQuantity_AcceptsNumberOrExpression(string text, double expected)
        {
            Assert.True(ElectricMath.TryParseQuantity(text, out var value));
            Assert.Equal(expected, value, 9);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("abc")]
        [InlineData("1/0")]
        [InlineData("1+")]
        [InlineData("NaN")]
        [InlineData("Infinity")]
        public void TryParseQuantity_RejectsInvalidInput(string text)
        {
            Assert.False(ElectricMath.TryParseQuantity(text, out _));
        }

        [Theory]
        [InlineData("220*10", 2200.0)]
        [InlineData("330/(1+2)", 110.0)]
        [InlineData("(220+10)*2", 460.0)]
        [InlineData("2^8", 256.0)]
        public void TryParseNonNegative_AcceptsExpressions(string text, double expected)
        {
            Assert.True(ElectricMath.TryParseNonNegative(text, out var value));
            Assert.Equal(expected, value, 9);
        }

        [Theory]
        [InlineData("-220*10")]
        [InlineData("1/0")]
        [InlineData("220/0")]
        [InlineData("220*")]
        public void TryParseNonNegative_RejectsInvalidOrNegativeExpressions(string text)
        {
            Assert.False(ElectricMath.TryParseNonNegative(text, out _));
        }

        [Theory]
        [InlineData("0", 0.0)]
        [InlineData("0.8", 0.8)]
        [InlineData("1", 1.0)]
        [InlineData("-1", -1.0)]
        [InlineData("-0.5", -0.5)]
        [InlineData(" 0.95 ", 0.95)]
        public void TryParsePowerFactor_AcceptsMinusOneToOne(string text, double expected)
        {
            Assert.True(ElectricMath.TryParsePowerFactor(text, out var value));
            Assert.Equal(expected, value, 9);
        }

        [Theory]
        [InlineData("")]
        [InlineData("abc")]
        [InlineData("-1.1")]
        [InlineData("1.01")]
        [InlineData("NaN")]
        [InlineData("Infinity")]
        public void TryParsePowerFactor_RejectsOutOfRange(string text)
        {
            Assert.False(ElectricMath.TryParsePowerFactor(text, out _));
        }

        [Theory]
        [InlineData("PowerFactor", "-0.5", -0.5)]
        [InlineData("CosAngle", "60", 0.5)]
        [InlineData("CosAngle", "0", 1.0)]
        [InlineData("CosAngle", "120", -0.5)]
        [InlineData("CosAngle", "180", -1.0)]
        [InlineData("CosAngle", "90", 0.0)]
        [InlineData("CosAngle", "270", 0.0)]
        [InlineData("CosAngle", "-90", 0.0)]
        [InlineData("CosAngle", "450", 0.0)]
        [InlineData("SinAngle", "30", 0.5)]
        [InlineData("SinAngle", "-30", -0.5)]
        [InlineData("SinAngle", "90", 1.0)]
        [InlineData("SinAngle", "0", 0.0)]
        [InlineData("SinAngle", "180", 0.0)]
        [InlineData("SinAngle", "360", 0.0)]
        public void TryParsePowerFactor_ModeConvertsAngleOrDirectValue(
            string mode,
            string text,
            double expected
        )
        {
            var inputMode = (PowerFactorInputMode)Enum.Parse(typeof(PowerFactorInputMode), mode);
            Assert.True(ElectricMath.TryParsePowerFactor(inputMode, text, out var value));
            Assert.Equal(expected, value, 9);
        }

        [Fact]
        public void TryParsePowerFactor_ModeRejectsInvalidInput()
        {
            Assert.False(
                ElectricMath.TryParsePowerFactor(PowerFactorInputMode.PowerFactor, "1.2", out _)
            );
            Assert.False(
                ElectricMath.TryParsePowerFactor(PowerFactorInputMode.CosAngle, "", out _)
            );
            Assert.False(
                ElectricMath.TryParsePowerFactor(PowerFactorInputMode.CosAngle, "abc", out _)
            );
            Assert.False(
                ElectricMath.TryParsePowerFactor(PowerFactorInputMode.SinAngle, "NaN", out _)
            );
            Assert.False(ElectricMath.TryParsePowerFactor((PowerFactorInputMode)99, "30", out _));
        }

        [Fact]
        public void TryParsePowerFactor_AcceptsExpressions()
        {
            Assert.True(ElectricMath.TryParsePowerFactor("1100/2200", out var pf));
            Assert.Equal(0.5, pf, 9);
            Assert.True(
                ElectricMath.TryParsePowerFactor(PowerFactorInputMode.CosAngle, "30*2", out var cosPf)
            );
            Assert.Equal(0.5, cosPf, 9);
        }

        [Fact]
        public void CosAngleInput_DrivesPowerCalculation()
        {
            Assert.True(
                ElectricMath.TryParsePowerFactor(PowerFactorInputMode.CosAngle, "60", out var pf)
            );
            Assert.True(
                ElectricMath.TryCalculatePower(
                    ElectricPhase.SinglePhaseAc,
                    220,
                    5,
                    pf,
                    out var result
                )
            );
            Assert.Equal(1100, result.Apparent, 9);
            Assert.Equal(550, result.Active, 9);
        }

        [Fact]
        public void CosAngle90_ProducesExactZeroActivePower()
        {
            Assert.True(
                ElectricMath.TryParsePowerFactor(PowerFactorInputMode.CosAngle, "90", out var pf)
            );
            Assert.Equal(0.0, pf);
            Assert.True(
                ElectricMath.TryCalculatePower(
                    ElectricPhase.SinglePhaseAc,
                    220,
                    1.5,
                    pf,
                    out var result
                )
            );
            Assert.Equal(0.0, result.Active);
            Assert.Equal(330, result.Apparent, 9);
            Assert.Equal(330, result.Reactive, 9);
        }

        [Fact]
        public void TrySolveEnergyPowerTime_EnergyFromPowerAndTime()
        {
            // 1 kW × 2 h = 2 kWh
            Assert.True(
                ElectricMath.TrySolveEnergyPowerTime(
                    ElectricSolveTarget.Energy,
                    1,
                    1,
                    0,
                    1,
                    2,
                    2,
                    out var result,
                    out var unit
                )
            );
            Assert.Equal(2, result, 9);
            Assert.Equal(1, unit);

            // 100 W × 3600 s = 100 Wh
            Assert.True(
                ElectricMath.TrySolveEnergyPowerTime(
                    ElectricSolveTarget.Energy,
                    100,
                    0,
                    0,
                    0,
                    3600,
                    0,
                    out result,
                    out unit
                )
            );
            Assert.Equal(100, result, 9);
            Assert.Equal(0, unit);

            // 2 kW × 30 min = 1 kWh
            Assert.True(
                ElectricMath.TrySolveEnergyPowerTime(
                    ElectricSolveTarget.Energy,
                    2,
                    1,
                    0,
                    1,
                    30,
                    1,
                    out result,
                    out unit
                )
            );
            Assert.Equal(1, result, 9);
            Assert.Equal(1, unit);
        }

        [Fact]
        public void TrySolveEnergyPowerTime_PowerFromEnergyAndTime()
        {
            // 1 kWh / 30 min = 2 kW
            Assert.True(
                ElectricMath.TrySolveEnergyPowerTime(
                    ElectricSolveTarget.Power,
                    0,
                    1,
                    1,
                    1,
                    30,
                    1,
                    out var result,
                    out var unit
                )
            );
            Assert.Equal(2, result, 9);
            Assert.Equal(1, unit);

            // 100 Wh / 3600 s = 100 W
            Assert.True(
                ElectricMath.TrySolveEnergyPowerTime(
                    ElectricSolveTarget.Power,
                    0,
                    0,
                    100,
                    0,
                    3600,
                    0,
                    out result,
                    out unit
                )
            );
            Assert.Equal(100, result, 9);
            Assert.Equal(0, unit);
        }

        [Fact]
        public void TrySolveEnergyPowerTime_TimeFromEnergyAndPower()
        {
            // 1 kWh / 100 W = 10 h
            Assert.True(
                ElectricMath.TrySolveEnergyPowerTime(
                    ElectricSolveTarget.Time,
                    100,
                    0,
                    1,
                    1,
                    0,
                    2,
                    out var result,
                    out var unit
                )
            );
            Assert.Equal(10, result, 9);
            Assert.Equal(2, unit);

            // 1 kWh / 1 kW = 3600 s
            Assert.True(
                ElectricMath.TrySolveEnergyPowerTime(
                    ElectricSolveTarget.Time,
                    1,
                    1,
                    1,
                    1,
                    0,
                    0,
                    out result,
                    out unit
                )
            );
            Assert.Equal(3600, result, 9);
            Assert.Equal(0, unit);
        }

        [Fact]
        public void TrySolveEnergyPowerTime_RejectsInvalidInputs()
        {
            // 求电能 / 求功率时时间必须大于 0
            Assert.False(
                ElectricMath.TrySolveEnergyPowerTime(
                    ElectricSolveTarget.Energy,
                    1,
                    1,
                    0,
                    1,
                    0,
                    2,
                    out _,
                    out _
                )
            );
            Assert.False(
                ElectricMath.TrySolveEnergyPowerTime(
                    ElectricSolveTarget.Power,
                    0,
                    1,
                    1,
                    1,
                    0,
                    1,
                    out _,
                    out _
                )
            );

            // 求时间时功率必须大于 0
            Assert.False(
                ElectricMath.TrySolveEnergyPowerTime(
                    ElectricSolveTarget.Time,
                    0,
                    0,
                    1,
                    1,
                    0,
                    2,
                    out _,
                    out _
                )
            );

            // 负数
            Assert.False(
                ElectricMath.TrySolveEnergyPowerTime(
                    ElectricSolveTarget.Energy,
                    -1,
                    1,
                    0,
                    1,
                    1,
                    2,
                    out _,
                    out _
                )
            );

            // 单位索引越界
            Assert.False(
                ElectricMath.TrySolveEnergyPowerTime(
                    ElectricSolveTarget.Energy,
                    1,
                    ElectricMath.PowerUnitFactors.Length,
                    0,
                    1,
                    1,
                    2,
                    out _,
                    out _
                )
            );

            // 溢出
            Assert.False(
                ElectricMath.TrySolveEnergyPowerTime(
                    ElectricSolveTarget.Energy,
                    double.MaxValue,
                    1,
                    0,
                    1,
                    1,
                    2,
                    out _,
                    out _
                )
            );
        }

        [Fact]
        public void TrySolveEnergyPowerTime_ZeroEnergyYieldsZeroTime()
        {
            Assert.True(
                ElectricMath.TrySolveEnergyPowerTime(
                    ElectricSolveTarget.Time,
                    1,
                    1,
                    0,
                    1,
                    0,
                    2,
                    out var result,
                    out var unit
                )
            );
            Assert.Equal(0, result, 9);
            Assert.Equal(2, unit);
        }

        [Fact]
        public void EnergySolve_AcceptsExpressionInput()
        {
            Assert.True(ElectricMath.TryParseNonNegative("220*10", out var power));
            Assert.True(ElectricMath.TryParseNonNegative("15", out var time));
            Assert.True(
                ElectricMath.TrySolveEnergyPowerTime(
                    ElectricSolveTarget.Energy,
                    power,
                    0,
                    0,
                    0,
                    time,
                    1,
                    out var energy,
                    out var unit
                )
            );
            Assert.Equal(550, energy, 9);
            Assert.Equal(0, unit);
        }

        [Theory]
        [InlineData(0.0, "0")]
        [InlineData(0.1 + 0.2, "0.3")]
        [InlineData(1100.0, "1100")]
        [InlineData(1.0 / 3.0, "0.333333333333333")]
        public void FormatNumber_UsesFifteenSignificantDigits(double value, string expected)
        {
            Assert.Equal(expected, ElectricMath.FormatNumber(value));
        }

        [Fact]
        public void FormatNumber_InvalidValuesReturnPlaceholder()
        {
            Assert.Equal("—", ElectricMath.FormatNumber(double.NaN));
            Assert.Equal("—", ElectricMath.FormatNumber(double.PositiveInfinity));
        }

        [Fact]
        public void TryFromUnit_ConvertsVoltageAndCurrentUnitsToBase()
        {
            Assert.True(ElectricMath.TryFromUnit(220, ElectricMath.VoltageUnitFactors, 0, out var volts));
            Assert.Equal(220, volts, 9);
            Assert.True(ElectricMath.TryFromUnit(220000, ElectricMath.VoltageUnitFactors, 1, out var mv));
            Assert.Equal(220, mv, 9);
            Assert.True(ElectricMath.TryFromUnit(0.22, ElectricMath.VoltageUnitFactors, 2, out var kv));
            Assert.Equal(220, kv, 9);

            Assert.True(ElectricMath.TryFromUnit(2, ElectricMath.CurrentUnitFactors, 0, out var amps));
            Assert.Equal(2, amps, 9);
            Assert.True(ElectricMath.TryFromUnit(500, ElectricMath.CurrentUnitFactors, 1, out var ma));
            Assert.Equal(0.5, ma, 9);
            Assert.True(ElectricMath.TryFromUnit(0.01, ElectricMath.CurrentUnitFactors, 2, out var ka));
            Assert.Equal(10, ka, 9);
        }

        [Fact]
        public void TryFromUnit_InvalidInputsReturnFalse()
        {
            Assert.False(ElectricMath.TryFromUnit(-1, ElectricMath.VoltageUnitFactors, 0, out _));
            Assert.False(ElectricMath.TryFromUnit(double.NaN, ElectricMath.VoltageUnitFactors, 0, out _));
            Assert.False(ElectricMath.TryFromUnit(1, ElectricMath.VoltageUnitFactors, -1, out _));
            Assert.False(ElectricMath.TryFromUnit(1, ElectricMath.VoltageUnitFactors, 3, out _));
            Assert.False(ElectricMath.TryFromUnit(double.MaxValue, ElectricMath.VoltageUnitFactors, 2, out _));
        }

        [Fact]
        public void FormatFromBase_ConvertsResultToSelectedUnit()
        {
            Assert.Equal("220", ElectricMath.FormatFromBase(220, ElectricMath.VoltageUnitFactors, 0));
            Assert.Equal("220000", ElectricMath.FormatFromBase(220, ElectricMath.VoltageUnitFactors, 1));
            Assert.Equal("0.22", ElectricMath.FormatFromBase(220, ElectricMath.VoltageUnitFactors, 2));
            Assert.Equal("330", ElectricMath.FormatFromBase(330, ElectricMath.PowerUnitFactors, 0));
            Assert.Equal("1.1", ElectricMath.FormatFromBase(1100, ElectricMath.PowerUnitFactors, 1));
            Assert.Equal("-1.1", ElectricMath.FormatFromBase(-1100, ElectricMath.PowerUnitFactors, 1));
            Assert.Equal("—", ElectricMath.FormatFromBase(double.NaN, ElectricMath.PowerUnitFactors, 0));
            Assert.Equal("—", ElectricMath.FormatFromBase(1000, ElectricMath.PowerUnitFactors, -1));
            Assert.Equal("—", ElectricMath.FormatFromBase(1000, ElectricMath.PowerUnitFactors, 2));
        }

        [Fact]
        public void PowerWithSelectedUnits_MatchesBaseUnitResult()
        {
            Assert.True(ElectricMath.TryFromUnit(0.38, ElectricMath.VoltageUnitFactors, 2, out var voltage));
            Assert.True(ElectricMath.TryFromUnit(10000, ElectricMath.CurrentUnitFactors, 1, out var current));
            Assert.True(
                ElectricMath.TryCalculatePower(
                    ElectricPhase.ThreePhaseAc,
                    voltage,
                    current,
                    0.8,
                    out var power
                )
            );

            Assert.Equal(380 * 10 * Math.Sqrt(3), power.Apparent, 6);
            Assert.Equal(380 * 10 * Math.Sqrt(3) * 0.8, power.Active, 6);
            Assert.StartsWith(
                "5.265",
                ElectricMath.FormatFromBase(power.Active, ElectricMath.PowerUnitFactors, 1)
            );
        }
    }
}
