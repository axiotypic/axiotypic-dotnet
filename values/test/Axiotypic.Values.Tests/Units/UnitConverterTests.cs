// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Units;

public class UnitConverterTests
{
    [Fact]
    public void EqualityComparesTheStoredAmountAndUnit()
    {
        var seconds = new DecimalQuantity(60m, KnownUnits.Second);
        var minutes = new DecimalQuantity(1m, KnownUnits.Minute);
        Assert.NotEqual(seconds, minutes);
        Assert.NotEqual(seconds, new DecimalQuantity(60m, KnownUnits.Minute));
        Assert.NotEqual(seconds, new DecimalQuantity(1m, KnownUnits.Second));
        var converted = UnitConverter.ConvertExact(seconds, KnownUnits.Minute);
        Assert.Equal(minutes, converted);
        Assert.Equal(minutes.GetHashCode(), converted.GetHashCode());
    }

    [Fact]
    public void ExactPairsRoundTripWithTheRequestedUnit()
    {
        Check(90m, KnownUnits.Second, 1.5m, KnownUnits.Minute);
        Check(12m, KnownUnits.Second, 0.2m, KnownUnits.Minute);
        Check(60m, KnownUnits.Second, 1m, KnownUnits.Minute);
        Check(-7200m, KnownUnits.Second, -2m, KnownUnits.Hour);
        Check(0m, KnownUnits.Minute, 0m, KnownUnits.Hour);
        Check(75m, KnownUnits.Percent, 0.75m, KnownUnits.Fraction);
        Check(1234567m, KnownUnits.Millimetre, 1.234567m, KnownUnits.Kilometre);
        Check(3.5m, KnownUnits.Metre, 350m, KnownUnits.Centimetre);
        Check(-0.0625m, KnownUnits.Kilogram, -62.5m, KnownUnits.Gram);
        Check(1.0000000000000001m, KnownUnits.Fraction, 100.00000000000001m, KnownUnits.Percent);
        Check(1e-28m, KnownUnits.Kilometre, 1e-22m, KnownUnits.Millimetre);
        Check(-5.2m, KnownUnits.Celsius, -5.2m, KnownUnits.Celsius);
        Check(decimal.MaxValue, KnownUnits.One, decimal.MaxValue, KnownUnits.One);
        Check(decimal.MinValue, KnownUnits.Hour, decimal.MinValue, KnownUnits.Hour);
        Check(decimal.MaxValue, KnownUnits.Gram, 79228162514264337593543950.335m, KnownUnits.Kilogram);
        Check(6e28m, KnownUnits.Minute, 1e27m, KnownUnits.Hour);

        static void Check(decimal amount, UnitDefinition source, decimal expected, UnitDefinition target)
        {
            var input = new DecimalQuantity(amount, source);
            Assert.True(UnitConverter.TryConvertExact(input, target, out var result, out var error));
            Assert.Equal(ConversionError.None, error);
            Assert.Same(target, result.Unit);
            Assert.Equal(expected, result.Amount);
            Assert.Equal(input, UnitConverter.ConvertExact(result, source));
        }
    }

    [Fact]
    public void MultiplyingBackCanHideLostPrecision()
    {
        Assert.Equal(100m, 100m / 60m * 60m);
        CheckFailure<ArithmeticException>(100m, KnownUnits.Second, KnownUnits.Minute, ConversionError.Inexact);
    }

    [Fact]
    public void InexactCoversRecurringDecimalsExcessScaleAndExcessCoefficient()
    {
        CheckFailure<ArithmeticException>(1m, KnownUnits.Second, KnownUnits.Minute, ConversionError.Inexact);
        CheckFailure<ArithmeticException>(-1e-28m, KnownUnits.Percent, KnownUnits.Fraction, ConversionError.Inexact);
        CheckFailure<ArithmeticException>(1e-28m, KnownUnits.Millimetre, KnownUnits.Kilometre, ConversionError.Inexact);
        // The quotient ends in .25 but its coefficient at scale two is wider than 96 bits.
        CheckFailure<ArithmeticException>(decimal.MaxValue, KnownUnits.Second, KnownUnits.Minute, ConversionError.Inexact);
        var large = new DecimalQuantity(decimal.MaxValue, KnownUnits.Second);
        Assert.Throws<ArithmeticException>(() =>
            UnitConverter.ConvertRounded(large, KnownUnits.Minute, 2, MidpointRounding.ToEven));
        Assert.Equal(1320469375237738959892399172.2m,
            UnitConverter.ConvertRounded(large, KnownUnits.Minute, 1, MidpointRounding.ToEven).Amount);
    }

    [Fact]
    public void OverflowIsDistinctFromPrecisionLoss()
    {
        CheckFailure<OverflowException>(decimal.MaxValue, KnownUnits.Minute, KnownUnits.Second, ConversionError.Overflow);
        CheckFailure<OverflowException>(decimal.MinValue, KnownUnits.Fraction, KnownUnits.Percent, ConversionError.Overflow);
        var large = new DecimalQuantity(decimal.MaxValue, KnownUnits.Kilometre);
        Assert.Throws<OverflowException>(() =>
            UnitConverter.ConvertRounded(large, KnownUnits.Millimetre, 0, MidpointRounding.ToZero));
    }

    [Fact]
    public void IncompatibleKindsAreRejectedEvenAtZeroAndWithTheSameCode()
    {
        CheckFailure<ArgumentException>(0m, KnownUnits.Kilogram, KnownUnits.Second, ConversionError.WrongKind);
        CheckFailure<ArgumentException>(1m, KnownUnits.One, KnownUnits.Fraction, ConversionError.WrongKind);
        Assert.Throws<ArgumentException>(() =>
            UnitConverter.ConvertRounded(new DecimalQuantity(0m, KnownUnits.One), KnownUnits.Percent, 2, MidpointRounding.ToEven));
    }

    [Fact]
    public void AnIdentityOnlyReadingCannotAcquireAnImplicitScaleFactor()
    {
        // Simulate a second temperature unit without adding it to the public catalogue.
        var another = new UnitDefinition(QuantityKind.Temperature, "K", 1, ConversionKind.Linear);
        CheckFailure<NotSupportedException>(0m, KnownUnits.Celsius, another, ConversionError.UnsupportedConversion);
        CheckFailure<NotSupportedException>(0m, another, KnownUnits.Celsius, ConversionError.UnsupportedConversion);
    }

    [Theory]
    [InlineData(MidpointRounding.ToEven, 2, -2, 4, -4)]
    [InlineData(MidpointRounding.AwayFromZero, 3, -3, 4, -4)]
    [InlineData(MidpointRounding.ToNegativeInfinity, 2, -3, 3, -4)]
    [InlineData(MidpointRounding.ToPositiveInfinity, 3, -2, 4, -3)]
    [InlineData(MidpointRounding.ToZero, 2, -2, 3, -3)]
    public void MidpointsUseSignAndParity(MidpointRounding mode, int positiveEven, int negativeEven,
        int positiveOdd, int negativeOdd)
    {
        Assert.Equal(positiveEven, Minutes(150m, 0, mode));
        Assert.Equal(negativeEven, Minutes(-150m, 0, mode));
        Assert.Equal(positiveOdd, Minutes(210m, 0, mode));
        Assert.Equal(negativeOdd, Minutes(-210m, 0, mode));
    }

    [Fact]
    public void RoundingUsesTheOriginalRatioEvenCloseToAMidpoint()
    {
        Assert.Equal(0.02m, Minutes(1m, 2, MidpointRounding.ToEven));
        Assert.Equal(-0.01m, Minutes(-1m, 2, MidpointRounding.ToZero));
        Assert.Equal(0.3333333333333333333333333333m, Minutes(20m, 28, MidpointRounding.AwayFromZero));
        Assert.Equal(1m, Minutes(30m + 1e-27m, 0, MidpointRounding.ToEven));
        Assert.Equal(0m, Minutes(30m - 1e-27m, 0, MidpointRounding.AwayFromZero));
        Assert.Equal(1e-28m, Minutes(1e-28m, 28, MidpointRounding.ToPositiveInfinity));
        Assert.Equal(-1e-28m, Minutes(-1e-28m, 28, MidpointRounding.ToNegativeInfinity));
        Assert.Equal(0m, Minutes(-1e-28m, 28, MidpointRounding.ToPositiveInfinity));
    }

    [Fact]
    public void RoundingAlsoAppliesWithinOneUnitAndPreservesTheInput()
    {
        var reading = new DecimalQuantity(-5.25m, KnownUnits.Celsius);
        var rounded = UnitConverter.ConvertRounded(reading, KnownUnits.Celsius, 1, MidpointRounding.ToEven);
        Assert.Equal(-5.2m, rounded.Amount);
        Assert.Same(KnownUnits.Celsius, rounded.Unit);
        Assert.Equal(-5.25m, reading.Amount);
    }

    [Fact]
    public void InvalidArgumentsThrowEvenForTryMethods()
    {
        var input = new DecimalQuantity(1m, KnownUnits.Second);
        Assert.Throws<ArgumentNullException>(() => new DecimalQuantity(1m, null!));
        Assert.Throws<ArgumentNullException>(() => UnitConverter.TryConvertExact(null!, KnownUnits.Second, out _, out _));
        Assert.Throws<ArgumentNullException>(() => UnitConverter.TryConvertExact(input, null!, out _, out _));
        Assert.Throws<ArgumentOutOfRangeException>(() => Minutes(1m, -1, MidpointRounding.ToEven));
        Assert.Throws<ArgumentOutOfRangeException>(() => Minutes(1m, 29, MidpointRounding.ToEven));
        Assert.Throws<ArgumentOutOfRangeException>(() => Minutes(1m, 2, (MidpointRounding)99));
    }

    private static decimal Minutes(decimal seconds, int places, MidpointRounding mode) =>
        UnitConverter.ConvertRounded(new DecimalQuantity(seconds, KnownUnits.Second), KnownUnits.Minute, places, mode).Amount;

    private static void CheckFailure<TException>(decimal amount, UnitDefinition source, UnitDefinition target,
        ConversionError expected) where TException : Exception
    {
        var input = new DecimalQuantity(amount, source);
        Assert.False(UnitConverter.TryConvertExact(input, target, out var result, out var error));
        Assert.Null(result);
        Assert.Equal(expected, error);
        Assert.Throws<TException>(() => UnitConverter.ConvertExact(input, target));
    }
}
