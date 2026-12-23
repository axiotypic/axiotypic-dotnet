// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Axiotypic.Numerics;

public class NaScalarsDateTime64Tests
{
    // 2021-05-01T00:00:00Z
    private const long Sample = 1619827200000L;
    private const long MinMilliseconds = -62135596800000L;
    private const long MaxMilliseconds = 253402300799999L;

    private static readonly CultureInfo s_invariant = CultureInfo.InvariantCulture;

    private static DateTime64 Apply(string op, DateTime64 x, DateTime64 y)
    {
        return op switch
        {
            "+" => NaScalarsMath.Add(x, y),
            "Add" => x.Add(y),
            "-" => NaScalarsMath.Subtract(x, y),
            "*" => NaScalarsMath.Multiply(x, y),
            "/" => NaScalarsMath.Divide(x, y),
            "%" => x % y,
            "Remainder" => DateTime64.Remainder(x, y),
            "&" => NaScalarsMath.BitwiseAnd(x, y),
            "|" => NaScalarsMath.BitwiseOr(x, y),
            "^" => NaScalarsMath.BitwiseXor(x, y),
            "MaxMagnitude" => NaScalarsMath.MaxMagnitude(x, y),
            "MaxMagnitudeNumber" => NaScalarsMath.MaxMagnitudeNumber(x, y),
            "MinMagnitude" => NaScalarsMath.MinMagnitude(x, y),
            "MinMagnitudeNumber" => NaScalarsMath.MinMagnitudeNumber(x, y),
            _ => throw new ArgumentOutOfRangeException(nameof(op), op, "Unknown operator."),
        };
    }

    [Theory]
    [InlineData(MinMilliseconds - 1)]
    [InlineData(MaxMilliseconds + 1)]
    [InlineData(long.MinValue)]
    [InlineData(long.MaxValue)]
    public void Constructor_MillisecondsOutsideTheSupportedRange_ThrowsArgumentOutOfRangeException(long milliseconds)
    {
        var exception = Assert.Throws<ArgumentOutOfRangeException>(() => new DateTime64(milliseconds));
        Assert.Equal("millisecondsSinceUnixEpoch", exception.ParamName);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => DateTime64.FromUnixTimeMilliseconds(milliseconds));
    }

    [Fact]
    public void Constructor_DateTimeOffset_UsesTheInstantAndDropsSubMillisecondTicks()
    {
        var utc = new DateTimeOffset(2021, 5, 1, 0, 0, 0, TimeSpan.Zero);
        var sameInstantOtherOffset = new DateTimeOffset(2021, 5, 1, 1, 0, 0, TimeSpan.FromHours(1));

        Assert.Equal(Sample, new DateTime64(utc).TotalMilliseconds);
        Assert.Equal(Sample, new DateTime64(sameInstantOtherOffset).TotalMilliseconds);
        Assert.Equal(Sample + 1, new DateTime64(utc.AddTicks(12345)).TotalMilliseconds);
        Assert.Equal(Sample, DateTime64.FromDateTimeOffset(sameInstantOtherOffset).TotalMilliseconds);
    }

    [Fact]
    public void DateProperties_ReturnTheUtcDateAndTime()
    {
        var value = new DateTime64(Sample + (5 * 3600 * 1000) + 123);

        Assert.Equal(new DateTime(2021, 5, 1), value.Date);
        Assert.Equal(new DateTime(2021, 5, 1, 5, 0, 0, 123, DateTimeKind.Utc), value.UtcDateTime);
        Assert.Equal(DateTimeKind.Utc, value.UtcDateTime.Kind);
        Assert.Equal(TimeSpan.Zero, value.ToDateTimeOffset().Offset);
        Assert.Equal(value.TotalMilliseconds, value.ToDateTimeOffset().ToUnixTimeMilliseconds());
    }

    [Fact]
    public void MinValueAndMaxValue_SpanTheFirstToTheLastSupportedMillisecond()
    {
        Assert.Equal(MinMilliseconds, DateTime64.MinValue.TotalMilliseconds);
        Assert.Equal(MaxMilliseconds, DateTime64.MaxValue.TotalMilliseconds);
        Assert.Equal(DateTime.MinValue, DateTime64.MinValue.UtcDateTime);
        Assert.Equal(new DateTime(9999, 12, 31, 23, 59, 59, 999, DateTimeKind.Utc), DateTime64.MaxValue.UtcDateTime);
        Assert.Equal(DateTime64.MinValue, NaScalarsMath.MinValue<DateTime64>());
        Assert.Equal(DateTime64.MaxValue, NaScalarsMath.MaxValue<DateTime64>());
    }

    [Fact]
    public void NowAndUtcNow_ReturnTheCurrentInstant()
    {
        var before = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var utcNow = DateTime64.UtcNow;
        var now = DateTime64.Now;
        var after = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        Assert.InRange(utcNow.TotalMilliseconds, before, after);
        Assert.InRange(now.TotalMilliseconds, before, after);
    }

    [Fact]
    public void FromUnixTime_ConvertsSecondsAndMilliseconds()
    {
        Assert.Equal(Sample, DateTime64.FromUnixTimeMilliseconds(Sample).TotalMilliseconds);
        Assert.Equal(Sample, DateTime64.FromUnixTimeSeconds(Sample / 1000).TotalMilliseconds);
        Assert.Equal(-5000L, DateTime64.FromUnixTimeSeconds(-5).TotalMilliseconds);
        _ = Assert.Throws<OverflowException>(() => DateTime64.FromUnixTimeSeconds(long.MaxValue));
        _ = Assert.Throws<ArgumentOutOfRangeException>(
            () => DateTime64.FromUnixTimeSeconds((MaxMilliseconds / 1000) + 1));
    }

    [Fact]
    public void ImplicitConversions_RoundTripThroughDateTimeOffset()
    {
        var offset = new DateTimeOffset(2021, 5, 1, 12, 30, 15, 250, TimeSpan.FromHours(-4));

        DateTime64 value = offset;
        DateTimeOffset roundTripped = value;

        Assert.Equal(offset.ToUnixTimeMilliseconds(), value.TotalMilliseconds);
        Assert.Equal(offset.UtcDateTime, roundTripped.UtcDateTime);
        Assert.Equal(TimeSpan.Zero, roundTripped.Offset);
    }

    [Fact]
    public void Identities_AreZeroAndOneMillisecond()
    {
        Assert.Equal(0L, DateTime64.Zero.TotalMilliseconds);
        Assert.Equal(1L, DateTime64.One.TotalMilliseconds);
        Assert.Equal(0L, NaScalarsMath.Zero<DateTime64>().TotalMilliseconds);
        Assert.Equal(1L, NaScalarsMath.One<DateTime64>().TotalMilliseconds);
        Assert.Equal(0L, NaScalarsMath.AdditiveIdentity<DateTime64>().TotalMilliseconds);
        Assert.Equal(1L, NaScalarsMath.MultiplicativeIdentity<DateTime64>().TotalMilliseconds);
        Assert.Equal(2, NaScalarsMath.Radix<DateTime64>());
    }

    [Theory]
    [InlineData(0L, true, false, false, false, true, true)]
    [InlineData(4L, true, false, true, false, true, false)]
    [InlineData(7L, false, false, true, true, true, false)]
    [InlineData(-3L, false, true, true, true, false, false)]
    [InlineData(MinMilliseconds, true, true, true, false, false, false)]
    [InlineData(MaxMilliseconds, false, false, true, true, true, false)]
    public void Predicates_DescribeTheMillisecondCount(
        long milliseconds,
        bool isEven,
        bool isNegative,
        bool isNormal,
        bool isOdd,
        bool isPositive,
        bool isZero)
    {
        var value = new DateTime64(milliseconds);

        Assert.Equal(isEven, NaScalarsMath.IsEvenInteger(value));
        Assert.Equal(isNegative, NaScalarsMath.IsNegative(value));
        Assert.Equal(isNormal, NaScalarsMath.IsNormal(value));
        Assert.Equal(isOdd, NaScalarsMath.IsOddInteger(value));
        Assert.Equal(isPositive, NaScalarsMath.IsPositive(value));
        Assert.Equal(isZero, NaScalarsMath.IsZero(value));

        Assert.True(NaScalarsMath.IsCanonical(value));
        Assert.True(NaScalarsMath.IsFinite(value));
        Assert.True(NaScalarsMath.IsInteger(value));
        Assert.True(NaScalarsMath.IsRealNumber(value));
        Assert.False(NaScalarsMath.IsComplexNumber(value));
        Assert.False(NaScalarsMath.IsImaginaryNumber(value));
        Assert.False(NaScalarsMath.IsInfinity(value));
        Assert.False(NaScalarsMath.IsNaN(value));
        Assert.False(NaScalarsMath.IsNegativeInfinity(value));
        Assert.False(NaScalarsMath.IsPositiveInfinity(value));
        Assert.False(NaScalarsMath.IsSubnormal(value));
    }

    [Theory]
    [InlineData("+", 3L, 4L, 7L)]
    [InlineData("Add", 3L, 4L, 7L)]
    [InlineData("Add", Sample, -Sample, 0L)]
    [InlineData("-", 3L, 4L, -1L)]
    [InlineData("*", 3L, -4L, -12L)]
    [InlineData("/", 12L, 4L, 3L)]
    [InlineData("/", -7L, 2L, -3L)]
    [InlineData("%", 7L, 4L, 3L)]
    [InlineData("Remainder", -7L, 4L, -3L)]
    [InlineData("&", 6L, 3L, 2L)]
    [InlineData("|", 6L, 3L, 7L)]
    [InlineData("^", 6L, 3L, 5L)]
    [InlineData("MaxMagnitude", 3L, -7L, -7L)]
    [InlineData("MaxMagnitudeNumber", 3L, -7L, -7L)]
    [InlineData("MinMagnitude", 3L, -7L, 3L)]
    [InlineData("MinMagnitudeNumber", 3L, -7L, 3L)]
    public void BinaryOperator_OperatesOnTheMillisecondCounts(string op, long left, long right, long expected)
    {
        var result = Apply(op, new DateTime64(left), new DateTime64(right));

        Assert.Equal(expected, result.TotalMilliseconds);
    }

    [Fact]
    public void Multiply_WhenTheProductWrapsToTheEpoch_ThrowsOverflowException()
    {
        var value = new DateTime64(1L << 32);

        _ = Assert.Throws<OverflowException>(() => NaScalarsMath.Multiply(value, value));
    }

    [Theory]
    [InlineData("+", MaxMilliseconds, 1L)]
    [InlineData("Add", MaxMilliseconds, 1L)]
    [InlineData("-", MinMilliseconds, 1L)]
    [InlineData("*", MaxMilliseconds, 2L)]
    [InlineData("/", MaxMilliseconds, -1L)]
    [InlineData("&", MinMilliseconds, -(1L << 45))]
    [InlineData("|", MaxMilliseconds, long.MaxValue >> 16)]
    [InlineData("^", MaxMilliseconds, -1L)]
    public void BinaryOperator_WithAResultOutsideTheSupportedRange_ThrowsOverflowException(string op, long left, long right)
    {
        _ = Assert.Throws<OverflowException>(() => Apply(op, new DateTime64(left), new DateTime64(right)));
    }

    [Fact]
    public void UnaryOperatorAndShift_WithAResultOutsideTheSupportedRange_ThrowOverflowException()
    {
        _ = Assert.Throws<OverflowException>(() => NaScalarsMath.Negate(DateTime64.MaxValue));
        _ = Assert.Throws<OverflowException>(() => NaScalarsMath.OnesComplement(DateTime64.MaxValue));
        _ = Assert.Throws<OverflowException>(() => NaScalarsMath.Increment(DateTime64.MaxValue));
        _ = Assert.Throws<OverflowException>(() => NaScalarsMath.Decrement(DateTime64.MinValue));
        _ = Assert.Throws<OverflowException>(() => NaScalarsMath.ShiftLeft(DateTime64.MaxValue, 1));
        _ = Assert.Throws<OverflowException>(() => NaScalarsMath.ShiftRightUnsigned(new DateTime64(-1), 1));
    }

    [Fact]
    public void ArithmeticThroughOtherTypes_OutsideTheSupportedRange_ThrowsOverflowException()
    {
        _ = Assert.Throws<OverflowException>(() => NaInt<DateTime64>.MaxValue + new DateTime64(2));
        _ = Assert.Throws<OverflowException>(() => Series.Create([DateTime64.MaxValue, DateTime64.One]).Sum());
    }

    [Fact]
    public void DivisionAndRemainder_ByZero_ThrowDivideByZeroException()
    {
        var five = new DateTime64(5);

        _ = Assert.Throws<DivideByZeroException>(() => NaScalarsMath.Divide(five, DateTime64.Zero));
        _ = Assert.Throws<DivideByZeroException>(() => five % DateTime64.Zero);
        _ = Assert.Throws<DivideByZeroException>(() => DateTime64.Remainder(five, DateTime64.Zero));
    }

    [Theory]
    [InlineData(5L, -5L, 6L, 4L, -6L, 5L)]
    [InlineData(-8L, 8L, -7L, -9L, 7L, 8L)]
    [InlineData(0L, 0L, 1L, -1L, -1L, 0L)]
    public void UnaryOperators_OperateOnTheMillisecondCount(
        long milliseconds,
        long negated,
        long incremented,
        long decremented,
        long complement,
        long absolute)
    {
        var value = new DateTime64(milliseconds);

        Assert.Equal(milliseconds, NaScalarsMath.Plus(value).TotalMilliseconds);
        Assert.Equal(negated, NaScalarsMath.Negate(value).TotalMilliseconds);
        Assert.Equal(incremented, NaScalarsMath.Increment(value).TotalMilliseconds);
        Assert.Equal(decremented, NaScalarsMath.Decrement(value).TotalMilliseconds);
        Assert.Equal(complement, NaScalarsMath.OnesComplement(value).TotalMilliseconds);
        Assert.Equal(absolute, NaScalarsMath.Abs(value).TotalMilliseconds);
    }

    [Theory]
    [InlineData(5L, 2, 20L, 1L, 1L)]
    [InlineData(40L, 3, 320L, 5L, 5L)]
    [InlineData(-8L, 1, -16L, -4L, null)]
    [InlineData(-8L, 60, null, -1L, 15L)]
    public void ShiftOperators_OperateOnTheMillisecondCount(
        long milliseconds,
        int shiftAmount,
        long? shiftedLeft,
        long shiftedRight,
        long? shiftedRightUnsigned)
    {
        // A null expectation marks a shift whose result is outside the supported range.
        var value = new DateTime64(milliseconds);

        Assert.Equal(shiftedRight, NaScalarsMath.ShiftRight(value, shiftAmount).TotalMilliseconds);

        if (shiftedLeft is { } left)
        {
            Assert.Equal(left, NaScalarsMath.ShiftLeft(value, shiftAmount).TotalMilliseconds);
        }

        if (shiftedRightUnsigned is { } rightUnsigned)
        {
            Assert.Equal(rightUnsigned, NaScalarsMath.ShiftRightUnsigned(value, shiftAmount).TotalMilliseconds);
        }
    }

    [Theory]
    [InlineData(1L, 2L, true, true, false, false)]
    [InlineData(2L, 2L, false, true, false, true)]
    [InlineData(3L, 2L, false, false, true, true)]
    [InlineData(MinMilliseconds, MaxMilliseconds, true, true, false, false)]
    public void ComparisonAndEquality_UseTheMillisecondCount(
        long left,
        long right,
        bool lessThan,
        bool lessThanOrEqual,
        bool greaterThan,
        bool greaterThanOrEqual)
    {
        var x = new DateTime64(left);
        var y = new DateTime64(right);
        var equal = left == right;

        Assert.Equal(lessThan, x < y);
        Assert.Equal(lessThanOrEqual, x <= y);
        Assert.Equal(greaterThan, x > y);
        Assert.Equal(greaterThanOrEqual, x >= y);
        Assert.Equal(left.CompareTo(right), x.CompareTo(y));
        Assert.Equal(left.CompareTo(right), x.CompareTo((object)y));

        Assert.Equal(equal, x == y);
        Assert.Equal(!equal, x != y);
        Assert.Equal(equal, NaScalarsMath.AreEqual(x, y));
        Assert.Equal(!equal, NaScalarsMath.AreNotEqual(x, y));
        Assert.Equal(equal, x.Equals(y));
        Assert.Equal(equal, x.Equals((object)y));

        if (equal)
        {
            Assert.Equal(x.GetHashCode(), y.GetHashCode());
        }
    }

    [Fact]
    public void CompareTo_Object_NullSortsFirstAndOtherTypesThrow()
    {
        var value = new DateTime64(5);

        Assert.Equal(1, value.CompareTo(null));
        _ = Assert.Throws<ArgumentException>(() => value.CompareTo(5L));
        _ = Assert.Throws<ArgumentException>(() => value.CompareTo((object)DateTimeOffset.UnixEpoch));
        Assert.False(value.Equals((object)5L));
        Assert.False(value.Equals((object?)null));
    }

    [Fact]
    public void Sort_OrdersChronologically()
    {
        DateTime64[] values = [new(Sample), DateTime64.MaxValue, new(-1), DateTime64.MinValue, DateTime64.Zero];

        Array.Sort(values);

        long[] expected = [MinMilliseconds, -1, 0, Sample, MaxMilliseconds];
        Assert.Equal(expected, values.Select(static v => v.TotalMilliseconds).ToArray());
    }

    [Theory]
    [InlineData("1619827200000", Sample)]
    [InlineData("-1", -1L)]
    [InlineData(" 42 ", 42L)]
    [InlineData("0", 0L)]
    [InlineData("253402300799999", MaxMilliseconds)]
    [InlineData("-62135596800000", MinMilliseconds)]
    public void ParseAndTryParse_MillisecondCount_ReturnValueFromEveryOverload(string text, long expected)
    {
        Assert.Equal(expected, DateTime64.Parse(text, s_invariant).TotalMilliseconds);
        Assert.Equal(expected, DateTime64.Parse(text.AsSpan(), s_invariant).TotalMilliseconds);
        Assert.Equal(expected, DateTime64.Parse(text, NumberStyles.Integer, s_invariant).TotalMilliseconds);
        Assert.Equal(expected, DateTime64.Parse(text.AsSpan(), NumberStyles.Integer, s_invariant).TotalMilliseconds);

        Assert.True(DateTime64.TryParse(text, s_invariant, out var fromString));
        Assert.Equal(expected, fromString.TotalMilliseconds);
        Assert.True(DateTime64.TryParse(text.AsSpan(), s_invariant, out var fromSpan));
        Assert.Equal(expected, fromSpan.TotalMilliseconds);
        Assert.True(DateTime64.TryParse(text, NumberStyles.Integer, s_invariant, out var fromStyledString));
        Assert.Equal(expected, fromStyledString.TotalMilliseconds);
        Assert.True(DateTime64.TryParse(text.AsSpan(), NumberStyles.Integer, s_invariant, out var fromStyledSpan));
        Assert.Equal(expected, fromStyledSpan.TotalMilliseconds);
    }

    [Theory]
    [InlineData("1,619,827,200,000", NumberStyles.AllowThousands, "", Sample)]
    [InlineData("1.619.827.200.000", NumberStyles.AllowThousands, "de-DE", Sample)]
    [InlineData("FF", NumberStyles.HexNumber, "", 255L)]
    [InlineData("(42)", NumberStyles.AllowParentheses, "", -42L)]
    public void ParseAndTryParse_WithStylesAndCulture_HonorBoth(
        string text,
        NumberStyles style,
        string cultureName,
        long expected)
    {
        var culture = CultureInfo.GetCultureInfo(cultureName);

        Assert.Equal(expected, DateTime64.Parse(text, style, culture).TotalMilliseconds);
        Assert.Equal(expected, DateTime64.Parse(text.AsSpan(), style, culture).TotalMilliseconds);
        Assert.True(DateTime64.TryParse(text, style, culture, out var fromString));
        Assert.Equal(expected, fromString.TotalMilliseconds);
        Assert.True(DateTime64.TryParse(text.AsSpan(), style, culture, out var fromSpan));
        Assert.Equal(expected, fromSpan.TotalMilliseconds);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("")]
    [InlineData("1.5")]
    [InlineData("2021-05-01")]
    public void ParseAndTryParse_InvalidText_ThrowFormatExceptionOrReturnFalse(string text)
    {
        _ = Assert.Throws<FormatException>(() => DateTime64.Parse(text, s_invariant));
        _ = Assert.Throws<FormatException>(() => DateTime64.Parse(text.AsSpan(), s_invariant));
        _ = Assert.Throws<FormatException>(() => DateTime64.Parse(text, NumberStyles.Integer, s_invariant));
        _ = Assert.Throws<FormatException>(() => DateTime64.Parse(text.AsSpan(), NumberStyles.Integer, s_invariant));

        AssertTryParseFails(text);
    }

    [Theory]
    [InlineData("253402300800000")]
    [InlineData("-62135596800001")]
    [InlineData("9223372036854775807")]
    [InlineData("99999999999999999999")]
    public void TryParse_NumberOutsideTheSupportedRange_ReturnsFalseWithDefault(string text)
    {
        AssertTryParseFails(text);
    }

    private static void AssertTryParseFails(string text)
    {
        Assert.False(DateTime64.TryParse(text, s_invariant, out var fromString));
        Assert.Equal(default, fromString);
        Assert.False(DateTime64.TryParse(text.AsSpan(), s_invariant, out var fromSpan));
        Assert.Equal(default, fromSpan);
        Assert.False(DateTime64.TryParse(text, NumberStyles.Integer, s_invariant, out var fromStyledString));
        Assert.Equal(default, fromStyledString);
        Assert.False(DateTime64.TryParse(text.AsSpan(), NumberStyles.Integer, s_invariant, out var fromStyledSpan));
        Assert.Equal(default, fromStyledSpan);
    }

    [Fact]
    public void ParseAndTryParse_NullString_ThrowOrReturnFalse()
    {
        _ = Assert.Throws<ArgumentNullException>(() => DateTime64.Parse((string)null!, s_invariant));
        _ = Assert.Throws<ArgumentNullException>(
            () => DateTime64.Parse((string)null!, NumberStyles.Integer, s_invariant));
        Assert.False(DateTime64.TryParse((string?)null, s_invariant, out var fromString));
        Assert.Equal(default, fromString);
        Assert.False(DateTime64.TryParse((string?)null, NumberStyles.Integer, s_invariant, out var fromStyledString));
        Assert.Equal(default, fromStyledString);
    }

    [Fact]
    public void Parse_NumberOutsideInt64_ThrowsOverflowException()
    {
        _ = Assert.Throws<OverflowException>(() => DateTime64.Parse("99999999999999999999", s_invariant));
        _ = Assert.Throws<OverflowException>(
            () => DateTime64.Parse("99999999999999999999".AsSpan(), NumberStyles.Integer, s_invariant));
    }

    [Theory]
    [InlineData("253402300800000")]
    [InlineData("-62135596800001")]
    public void Parse_NumberOutsideTheSupportedRange_ThrowsOverflowException(string text)
    {
        _ = Assert.Throws<OverflowException>(() => DateTime64.Parse(text, s_invariant));
        _ = Assert.Throws<OverflowException>(() => DateTime64.Parse(text.AsSpan(), s_invariant));
        _ = Assert.Throws<OverflowException>(() => DateTime64.Parse(text, NumberStyles.Integer, s_invariant));
        _ = Assert.Throws<OverflowException>(() => DateTime64.Parse(text.AsSpan(), NumberStyles.Integer, s_invariant));
    }

    [Theory]
    [InlineData(Sample, "", "", "1619827200000")]
    [InlineData(Sample, "N0", "", "1,619,827,200,000")]
    [InlineData(Sample, "N0", "de-DE", "1.619.827.200.000")]
    [InlineData(-42L, "D5", "", "-00042")]
    [InlineData(255L, "X", "", "FF")]
    [InlineData(0L, "", "", "0")]
    public void TryFormatAndToString_UseTheFormatAndCulture(
        long milliseconds,
        string format,
        string cultureName,
        string expected)
    {
        var value = new DateTime64(milliseconds);
        var culture = CultureInfo.GetCultureInfo(cultureName);
        ArgumentNullException.ThrowIfNull(expected);
        Span<char> exact = stackalloc char[expected.Length];
        Span<char> tooSmall = stackalloc char[expected.Length - 1];

        Assert.Equal(expected, value.ToString(format, culture));

        Assert.True(value.TryFormat(exact, out var written, format, culture));
        Assert.Equal(expected.Length, written);
        Assert.Equal(expected, exact.ToString());

        Assert.False(value.TryFormat(tooSmall, out written, format, culture));
        Assert.Equal(0, written);
    }

    [Fact]
    public void InterpolatedString_WritesTheMillisecondCount()
    {
        var value = new DateTime64(Sample);

        Assert.Equal("1619827200000", string.Create(s_invariant, $"{value}"));
        Assert.Equal("1.619.827.200.000", string.Create(CultureInfo.GetCultureInfo("de-DE"), $"{value:N0}"));
    }

    [Theory]
    [InlineData((byte)42)]
    [InlineData((sbyte)42)]
    [InlineData((short)42)]
    [InlineData((ushort)42)]
    [InlineData(42)]
    [InlineData(42u)]
    [InlineData(42L)]
    [InlineData(42UL)]
    [InlineData(42.9f)]
    [InlineData(42.9d)]
    [InlineData('*')]
    public void Create_FromPrimitive_ConvertsToMilliseconds<T>(T value)
        where T : INumberBase<T>
    {
        Assert.Equal(42L, NaScalarsMath.CreateChecked<DateTime64, T>(value).TotalMilliseconds);
        Assert.Equal(42L, NaScalarsMath.CreateSaturating<DateTime64, T>(value).TotalMilliseconds);
        Assert.Equal(42L, NaScalarsMath.CreateTruncating<DateTime64, T>(value).TotalMilliseconds);
    }

    [Fact]
    public void Create_FromWideAndNativeTypes_ConvertsToMilliseconds()
    {
        Assert.Equal(42L, NaScalarsMath.CreateChecked<DateTime64, Int128>(42).TotalMilliseconds);
        Assert.Equal(42L, NaScalarsMath.CreateSaturating<DateTime64, UInt128>(42).TotalMilliseconds);
        Assert.Equal(42L, NaScalarsMath.CreateTruncating<DateTime64, Half>((Half)42.5f).TotalMilliseconds);
        Assert.Equal(42L, NaScalarsMath.CreateChecked<DateTime64, decimal>(42.9m).TotalMilliseconds);
        Assert.Equal(42L, NaScalarsMath.CreateSaturating<DateTime64, nint>(42).TotalMilliseconds);
        Assert.Equal(42L, NaScalarsMath.CreateTruncating<DateTime64, nuint>(42).TotalMilliseconds);
        Assert.Equal(42L, NaScalarsMath.CreateChecked<DateTime64, BigInteger>(42).TotalMilliseconds);
        Assert.Equal(42L, NaScalarsMath.CreateSaturating<DateTime64, BFloat16>((BFloat16)42.5f).TotalMilliseconds);
        Assert.Equal(42L, NaScalarsMath.CreateChecked<DateTime64, NFloat>((NFloat)42.5).TotalMilliseconds);
        Assert.Equal(42L, NaScalarsMath.CreateSaturating<DateTime64, Decimal64>((Decimal64)42.5m).TotalMilliseconds);
    }

    [Fact]
    public void Create_FromTypesTheHelperDoesNotKnow_FallsBackToTheSourceType()
    {
        Assert.Equal(42L, NaScalarsMath.CreateChecked<DateTime64, NaInt<long>>(42L).TotalMilliseconds);
        Assert.Equal(42L, NaScalarsMath.CreateSaturating<DateTime64, NaInt<int>>(42).TotalMilliseconds);
        Assert.Equal(42L, NaScalarsMath.CreateTruncating<DateTime64, NaFloat<double>>(42.9).TotalMilliseconds);
    }

    [Fact]
    public void CreateChecked_OutsideTheSupportedRange_ThrowsOverflowException()
    {
        _ = Assert.Throws<OverflowException>(() => NaScalarsMath.CreateChecked<DateTime64, double>(1e30));
        _ = Assert.Throws<OverflowException>(() => NaScalarsMath.CreateChecked<DateTime64, double>(double.NaN));
        _ = Assert.Throws<OverflowException>(() => NaScalarsMath.CreateChecked<DateTime64, ulong>(ulong.MaxValue));
        _ = Assert.Throws<OverflowException>(() => NaScalarsMath.CreateChecked<DateTime64, Int128>(Int128.MinValue));
        _ = Assert.Throws<OverflowException>(
            () => NaScalarsMath.CreateChecked<DateTime64, double>(MaxMilliseconds + 1.0));
        _ = Assert.Throws<OverflowException>(
            () => NaScalarsMath.CreateChecked<DateTime64, NaInt<long>>(NaInt<long>.Na));
    }

    [Fact]
    public void CreateSaturating_OutsideTheSupportedRange_ClampsToMinValueOrMaxValue()
    {
        Assert.Equal(DateTime64.MaxValue, NaScalarsMath.CreateSaturating<DateTime64, long>(long.MaxValue));
        Assert.Equal(DateTime64.MinValue, NaScalarsMath.CreateSaturating<DateTime64, long>(long.MinValue));
        Assert.Equal(DateTime64.MaxValue, NaScalarsMath.CreateSaturating<DateTime64, long>(MaxMilliseconds + 1));
        Assert.Equal(DateTime64.MinValue, NaScalarsMath.CreateSaturating<DateTime64, long>(MinMilliseconds - 1));
        Assert.Equal(DateTime64.MaxValue, NaScalarsMath.CreateSaturating<DateTime64, ulong>(ulong.MaxValue));
        Assert.Equal(DateTime64.MaxValue, NaScalarsMath.CreateSaturating<DateTime64, double>(double.PositiveInfinity));
        Assert.Equal(DateTime64.MinValue, NaScalarsMath.CreateSaturating<DateTime64, double>(double.NegativeInfinity));
        Assert.Equal(DateTime64.Zero, NaScalarsMath.CreateSaturating<DateTime64, double>(double.NaN));
    }

    [Fact]
    public void CreateTruncating_OutsideTheSupportedRange_ClampsToMinValueOrMaxValue()
    {
        Assert.Equal(DateTime64.MaxValue, NaScalarsMath.CreateTruncating<DateTime64, long>(long.MaxValue));
        Assert.Equal(DateTime64.MinValue, NaScalarsMath.CreateTruncating<DateTime64, long>(long.MinValue));
        Assert.Equal(DateTime64.MaxValue, NaScalarsMath.CreateTruncating<DateTime64, double>(1e30));
        Assert.Equal(DateTime64.MinValue, NaScalarsMath.CreateTruncating<DateTime64, double>(-1e30));
        Assert.Equal(DateTime64.Zero, NaScalarsMath.CreateTruncating<DateTime64, double>(double.NaN));
    }

    [Fact]
    public void ConvertTo_NumericTypes_UsesTheMillisecondCount()
    {
        var value = new DateTime64(42);

        Assert.Equal(42, int.CreateChecked(value));
        Assert.Equal(42, int.CreateSaturating(value));
        Assert.Equal(42, int.CreateTruncating(value));
        Assert.Equal((short)42, short.CreateChecked(value));
        Assert.Equal(42.0, double.CreateChecked(value));
        Assert.Equal(42.0f, float.CreateSaturating(value));
        Assert.Equal((Int128)42, Int128.CreateTruncating(value));
        Assert.Equal(42L, (long)NaScalarsMath.CreateChecked<NaInt<long>, DateTime64>(value));
        Assert.Equal(42.0, (double)NaScalarsMath.CreateSaturating<NaFloat<double>, DateTime64>(value));
    }

    [Fact]
    public void ConvertTo_NarrowerType_HandlesOverflowByMode()
    {
        var value = new DateTime64(Sample);

        _ = Assert.Throws<OverflowException>(() => int.CreateChecked(value));
        Assert.Equal(int.MaxValue, int.CreateSaturating(value));
        Assert.Equal(unchecked((int)Sample), int.CreateTruncating(value));
        Assert.Equal(short.MinValue, short.CreateSaturating(new DateTime64(-Sample)));
    }

    [Theory]
    [InlineData(0b1011L, 3L, 0L, 4)]
    [InlineData(8L, 1L, 3L, 4)]
    [InlineData(0L, 0L, 64L, 0)]
    [InlineData(-1L, 64L, 0L, 1)]
    public void BinaryIntegerCounts_MatchInt64(
        long milliseconds,
        long popCount,
        long trailingZeroCount,
        int shortestBitLength)
    {
        var value = new DateTime64(milliseconds);

        Assert.Equal(popCount, NaScalarsMath.PopCount(value).TotalMilliseconds);
        Assert.Equal(trailingZeroCount, NaScalarsMath.TrailingZeroCount(value).TotalMilliseconds);
        Assert.Equal(shortestBitLength, NaScalarsMath.GetShortestBitLength(value));
        Assert.Equal(sizeof(long), NaScalarsMath.GetByteCount(value));
    }

    [Theory]
    [InlineData(1L, true, 0L)]
    [InlineData(8L, true, 3L)]
    [InlineData(9L, false, 3L)]
    [InlineData(Sample, false, 40L)]
    public void IsPow2AndLog2_MatchInt64(long milliseconds, bool isPow2, long log2)
    {
        var value = new DateTime64(milliseconds);

        Assert.Equal(isPow2, NaScalarsMath.IsPow2(value));
        Assert.Equal(log2, NaScalarsMath.Log2(value).TotalMilliseconds);
    }

    [Fact]
    public void TryWriteAndTryRead_RoundTripInBothByteOrders()
    {
        var value = new DateTime64(0x0102030405L);
        Span<byte> buffer = stackalloc byte[sizeof(long)];
        byte[] bigEndian = [0, 0, 0, 1, 2, 3, 4, 5];
        byte[] littleEndian = [5, 4, 3, 2, 1, 0, 0, 0];

        Assert.True(NaScalarsMath.TryWriteBigEndian(value, buffer, out var written));
        Assert.Equal(sizeof(long), written);
        Assert.Equal(bigEndian, buffer.ToArray());
        Assert.True(NaScalarsMath.TryReadBigEndian<DateTime64>(buffer, isUnsigned: false, out var fromBig));
        Assert.Equal(value, fromBig);

        Assert.True(NaScalarsMath.TryWriteLittleEndian(value, buffer, out written));
        Assert.Equal(sizeof(long), written);
        Assert.Equal(littleEndian, buffer.ToArray());
        Assert.True(NaScalarsMath.TryReadLittleEndian<DateTime64>(buffer, isUnsigned: false, out var fromLittle));
        Assert.Equal(value, fromLittle);
    }

    [Fact]
    public void TryWrite_DestinationTooSmall_ReturnsFalse()
    {
        var value = new DateTime64(Sample);
        Span<byte> buffer = stackalloc byte[sizeof(long) - 1];

        Assert.False(NaScalarsMath.TryWriteBigEndian(value, buffer, out var written));
        Assert.Equal(0, written);
        Assert.False(NaScalarsMath.TryWriteLittleEndian(value, buffer, out written));
        Assert.Equal(0, written);
    }

    [Fact]
    public void TryRead_ValueOutsideTheSupportedRange_ReturnsFalseWithDefault()
    {
        ReadOnlySpan<byte> int64MaxBigEndian = [0x7F, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF];
        ReadOnlySpan<byte> int64MaxLittleEndian = [0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x7F];
        ReadOnlySpan<byte> tooWideBigEndian = [1, 0, 0, 0, 0, 0, 0, 0, 0];
        ReadOnlySpan<byte> tooWideLittleEndian = [0, 0, 0, 0, 0, 0, 0, 0, 1];

        Assert.False(NaScalarsMath.TryReadBigEndian<DateTime64>(int64MaxBigEndian, isUnsigned: false, out var value));
        Assert.Equal(default, value);
        Assert.False(NaScalarsMath.TryReadLittleEndian<DateTime64>(int64MaxLittleEndian, isUnsigned: false, out value));
        Assert.Equal(default, value);
        Assert.False(NaScalarsMath.TryReadBigEndian<DateTime64>(tooWideBigEndian, isUnsigned: true, out value));
        Assert.Equal(default, value);
        Assert.False(NaScalarsMath.TryReadLittleEndian<DateTime64>(tooWideLittleEndian, isUnsigned: true, out value));
        Assert.Equal(default, value);
    }

    [Theory]
    [InlineData(MinMilliseconds)]
    [InlineData(-1L)]
    [InlineData(0L)]
    [InlineData(Sample)]
    [InlineData(MaxMilliseconds)]
    public void Json_RoundTripsAsANumber(long milliseconds)
    {
        var value = new DateTime64(milliseconds);

        var json = JsonSerializer.Serialize(value);
        var roundTripped = JsonSerializer.Deserialize<DateTime64>(json);

        Assert.Equal(milliseconds.ToString(s_invariant), json);
        Assert.Equal(value, roundTripped);
    }

    [Theory]
    [InlineData("1.0", 1)]
    [InlineData("-1e3", -1000)]
    [InlineData("2534023007999990e-1", 253402300799999)]
    public void Json_AcceptsExactWholeMilliseconds(string json, long milliseconds)
    {
        Assert.Equal(new DateTime64(milliseconds), JsonSerializer.Deserialize<DateTime64>(json));
    }

    [Theory]
    [InlineData("253402300800000")]
    [InlineData("-62135596800001")]
    [InlineData("9223372036854775807")]
    public void Json_NumberOutsideTheSupportedRange_ThrowsJsonException(string json)
    {
        var exception = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<DateTime64>(json));

        Assert.Contains(nameof(DateTime64), exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"1619827200000\"")]
    [InlineData("1.5")]
    [InlineData("true")]
    public void Json_NotAnIntegerNumber_ThrowsJsonException(string json)
    {
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<DateTime64>(json));
    }
}
