// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public class NaScalarsNaIntOperatorTests
{
    private static NaInt<int> Apply(string op, NaInt<int> x, NaInt<int> y)
    {
        return op switch
        {
            "+" => x + y,
            "checked +" => checked(x + y),
            "-" => x - y,
            "checked -" => checked(x - y),
            "*" => x * y,
            "checked *" => checked(x * y),
            "/" => x / y,
            "checked /" => checked(x / y),
            "%" => x % y,
            "&" => x & y,
            "|" => x | y,
            "^" => x ^ y,
            "MaxMagnitude" => NaInt<int>.MaxMagnitude(x, y),
            "MinMagnitude" => NaInt<int>.MinMagnitude(x, y),
            _ => throw new ArgumentOutOfRangeException(nameof(op), op, "Unknown operator."),
        };
    }

    private static NaInt<int> ApplyRaw(string op, NaInt<int> x, int y)
    {
        return op switch
        {
            "+" => x + y,
            "checked +" => checked(x + y),
            "-" => x - y,
            "checked -" => checked(x - y),
            "*" => x * y,
            "checked *" => checked(x * y),
            "/" => x / y,
            "checked /" => checked(x / y),
            _ => throw new ArgumentOutOfRangeException(nameof(op), op, "Unknown operator."),
        };
    }

    [Theory]
    [InlineData("+", 7, 3, 10)]
    [InlineData("checked +", 7, 3, 10)]
    [InlineData("-", 7, 3, 4)]
    [InlineData("checked -", 3, 7, -4)]
    [InlineData("*", -7, 3, -21)]
    [InlineData("checked *", -7, -3, 21)]
    [InlineData("/", 7, 3, 2)]
    [InlineData("/", -7, 2, -3)]
    [InlineData("checked /", 7, 3, 2)]
    [InlineData("%", 7, 3, 1)]
    [InlineData("%", -7, 3, -1)]
    [InlineData("&", 6, 3, 2)]
    [InlineData("|", 6, 3, 7)]
    [InlineData("^", 6, 3, 5)]
    [InlineData("MaxMagnitude", 3, -7, -7)]
    [InlineData("MinMagnitude", 3, -7, 3)]
    public void BinaryOperator_WithValues_ReturnsUnderlyingResult(string op, int left, int right, int expected)
    {
        var result = Apply(op, left, right);

        Assert.False(result.IsNa);
        Assert.Equal(expected, (int)result);
    }

    [Theory]
    [InlineData("+")]
    [InlineData("checked +")]
    [InlineData("-")]
    [InlineData("checked -")]
    [InlineData("*")]
    [InlineData("checked *")]
    [InlineData("/")]
    [InlineData("checked /")]
    [InlineData("%")]
    [InlineData("&")]
    [InlineData("|")]
    [InlineData("^")]
    [InlineData("MaxMagnitude")]
    [InlineData("MinMagnitude")]
    public void BinaryOperator_WithNaOnEitherSide_ReturnsNa(string op)
    {
        var na = NaInt<int>.Na;

        Assert.True(Apply(op, na, 6).IsNa);
        Assert.True(Apply(op, 6, na).IsNa);
        Assert.True(Apply(op, na, na).IsNa);
    }

    [Theory]
    [InlineData("+", 7, 3, 10)]
    [InlineData("checked +", 7, 3, 10)]
    [InlineData("-", 7, 3, 4)]
    [InlineData("checked -", 3, 7, -4)]
    [InlineData("*", 7, 3, 21)]
    [InlineData("checked *", 7, -3, -21)]
    [InlineData("/", 7, 3, 2)]
    [InlineData("checked /", -7, 2, -3)]
    public void BinaryOperator_WithUnderlyingRightOperand_ReturnsUnderlyingResult(
        string op,
        int left,
        int right,
        int expected)
    {
        var result = ApplyRaw(op, left, right);

        Assert.False(result.IsNa);
        Assert.Equal(expected, (int)result);
    }

    [Theory]
    [InlineData("+")]
    [InlineData("checked +")]
    [InlineData("-")]
    [InlineData("checked -")]
    [InlineData("*")]
    [InlineData("checked *")]
    [InlineData("/")]
    [InlineData("checked /")]
    public void BinaryOperator_WithNaAndUnderlyingRightOperand_ReturnsNa(string op)
    {
        Assert.True(ApplyRaw(op, NaInt<int>.Na, 3).IsNa);
    }

    [Fact]
    public void Arithmetic_WithRawMaxValue_TreatsItAsANumberAndChecksTheResult()
    {
        NaInt<int> minusOne = -1;
        Assert.Equal(NaInt<int>.MaxValue, checked(minusOne + int.MaxValue));
        Assert.Equal(NaInt<int>.MinValue, checked(minusOne - int.MaxValue));
        Assert.Equal(new NaInt<int>(-int.MaxValue), checked(minusOne * int.MaxValue));
        _ = Assert.Throws<OverflowException>(() => NaInt<int>.Zero + int.MaxValue);
        _ = Assert.Throws<OverflowException>(() => checked(NaInt<int>.One * int.MaxValue));
    }

    [Theory]
    [InlineData("/")]
    [InlineData("checked /")]
    [InlineData("%")]
    public void DivisionOrModulo_ByZero_ReturnsNa(string op)
    {
        Assert.True(Apply(op, 7, 0).IsNa);
        Assert.True(Apply(op, 0, 0).IsNa);
        Assert.True(Apply(op, NaInt<int>.Na, 0).IsNa);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("checked /")]
    public void Division_ByUnderlyingZero_ReturnsNa(string op)
    {
        Assert.True(ApplyRaw(op, 7, 0).IsNa);
        Assert.True(ApplyRaw(op, NaInt<int>.Na, 0).IsNa);
    }

    [Fact]
    public void Arithmetic_PastTheUnderlyingRange_WrapsUncheckedAndThrowsChecked()
    {
        NaInt<byte> x = (byte)250;
        NaInt<byte> y = (byte)10;
        NaInt<byte> small = (byte)5;
        NaInt<byte> twenty = (byte)20;

        Assert.Equal((byte)4, (byte)(x + y));
        Assert.Equal((byte)4, (byte)(x + (byte)10));
        Assert.Equal((byte)251, (byte)(small - y));
        Assert.Equal((byte)251, (byte)(small - (byte)10));
        Assert.Equal((byte)144, (byte)(twenty * twenty));
        Assert.Equal((byte)144, (byte)(twenty * (byte)20));

        _ = Assert.Throws<OverflowException>(() => checked(x + y));
        _ = Assert.Throws<OverflowException>(() => checked(x + (byte)10));
        _ = Assert.Throws<OverflowException>(() => checked(small - y));
        _ = Assert.Throws<OverflowException>(() => checked(small - (byte)10));
        _ = Assert.Throws<OverflowException>(() => checked(twenty * twenty));
        _ = Assert.Throws<OverflowException>(() => checked(twenty * (byte)20));
    }

    [Fact]
    public void CheckedDivision_OfTheSmallestValueByMinusOne_Throws()
    {
        AssertThrows<sbyte>();
        AssertThrows<short>();
        AssertThrows<long>();

        static void AssertThrows<T>()
            where T : struct, IBinaryInteger<T>, IMinMaxValue<T>
        {
            NaInt<T> smallest = T.MinValue;
            NaInt<T> seven = T.CreateChecked(7);
            var minusOne = -T.One;

            _ = Assert.Throws<OverflowException>(() => checked(smallest / minusOne));
            _ = Assert.Throws<OverflowException>(() => checked(smallest / new NaInt<T>(minusOne)));
            Assert.Equal(-seven, checked(seven / minusOne));
            Assert.Equal(new NaInt<T>(T.CreateChecked(-3)), checked(seven / new NaInt<T>(T.CreateChecked(-2))));
            Assert.True(checked(smallest / T.Zero).IsNa);
            Assert.True(checked(NaInt<T>.Na / minusOne).IsNa);
            Assert.True(checked(smallest / NaInt<T>.Na).IsNa);
        }
    }

    [Fact]
    public void Arithmetic_LandingOnTheSentinel_ThrowsOverflowExceptionRatherThanReturningNa()
    {
        var byteMax = NaInt<byte>.MaxValue;
        NaInt<byte> fiftyOne = (byte)51;
        NaInt<sbyte> sbyteMin = sbyte.MinValue;
        NaInt<int> negativeMax = -int.MaxValue;
        NaInt<int> highBits = 0x7FFFFFF0;
        NaInt<uint> zero = 0u;

        _ = Assert.Throws<OverflowException>(() => byteMax + (byte)1);
        _ = Assert.Throws<OverflowException>(() => checked(byteMax + (byte)1));
        _ = Assert.Throws<OverflowException>(() => sbyteMin - (sbyte)1);
        _ = Assert.Throws<OverflowException>(() => fiftyOne * (byte)5);
        _ = Assert.Throws<OverflowException>(() => checked(fiftyOne * (byte)5));
        _ = Assert.Throws<OverflowException>(() => negativeMax / new NaInt<int>(-1));
        _ = Assert.Throws<OverflowException>(() => checked(negativeMax / new NaInt<int>(-1)));
        _ = Assert.Throws<OverflowException>(() => negativeMax / -1);
        _ = Assert.Throws<OverflowException>(() => checked(negativeMax / -1));
        _ = Assert.Throws<OverflowException>(() => highBits | new NaInt<int>(0xF));
        _ = Assert.Throws<OverflowException>(() => highBits ^ new NaInt<int>(0xF));
        _ = Assert.Throws<OverflowException>(() => ~new NaInt<int>(int.MinValue));
        _ = Assert.Throws<OverflowException>(() => new NaInt<int>(-1) >>> 1);
        _ = Assert.Throws<OverflowException>(() => zero - 1u);
    }

    [Theory]
    [InlineData(1, 2, true, true, false, false)]
    [InlineData(2, 2, false, true, false, true)]
    [InlineData(3, 2, false, false, true, true)]
    [InlineData(-5, 5, true, true, false, false)]
    [InlineData(null, 2, false, false, false, false)]
    [InlineData(2, null, false, false, false, false)]
    [InlineData(null, null, false, false, false, false)]
    public void ComparisonOperators_OrderValuesAndAreFalseForNa(
        int? left,
        int? right,
        bool lessThan,
        bool lessThanOrEqual,
        bool greaterThan,
        bool greaterThanOrEqual)
    {
        NaInt<int> x = left;
        NaInt<int> y = right;

        Assert.Equal(lessThan, x < y);
        Assert.Equal(lessThanOrEqual, x <= y);
        Assert.Equal(greaterThan, x > y);
        Assert.Equal(greaterThanOrEqual, x >= y);
    }

    [Theory]
    [InlineData(5, -5, -6)]
    [InlineData(0, 0, -1)]
    [InlineData(-7, 7, 6)]
    public void UnaryOperators_WithValue_ReturnUnderlyingResult(int value, int negated, int complement)
    {
        NaInt<int> x = value;

        Assert.Equal(negated, (int)-x);
        Assert.Equal(negated, (int)checked(-x));
        Assert.Equal(value, (int)+x);
        Assert.Equal(complement, (int)~x);
    }

    [Fact]
    public void UnaryOperators_WithNa_ReturnNa()
    {
        var na = NaInt<int>.Na;

        Assert.True((-na).IsNa);
        Assert.True(checked(-na).IsNa);
        Assert.True((+na).IsNa);
        Assert.True((~na).IsNa);
    }

    [Fact]
    public void Negation_OfMinValueOrUnsigned_WrapsUncheckedAndThrowsChecked()
    {
        var min = NaInt<int>.MinValue;
        NaInt<uint> two = 2u;

        Assert.Equal(int.MinValue, (int)-min);
        Assert.Equal(uint.MaxValue - 1, (uint)-two);
        _ = Assert.Throws<OverflowException>(() => checked(-min));
        _ = Assert.Throws<OverflowException>(() => checked(-two));
    }

    [Fact]
    public void IncrementAndDecrement_WithValue_StepByOne()
    {
        NaInt<int> value = 5;

        value++;
        Assert.Equal(6, (int)value);

        checked
        {
            value++;
        }

        Assert.Equal(7, (int)value);

        value--;
        Assert.Equal(6, (int)value);

        checked
        {
            value--;
        }

        Assert.Equal(5, (int)value);
    }

    [Fact]
    public void IncrementAndDecrement_WithNa_StayNa()
    {
        var value = NaInt<int>.Na;

        value++;
        Assert.True(value.IsNa);

        value--;
        Assert.True(value.IsNa);

        checked
        {
            value++;
        }

        Assert.True(value.IsNa);

        checked
        {
            value--;
        }

        Assert.True(value.IsNa);
    }

    [Fact]
    public void Decrement_OfSignedMinValue_ThrowsOverflowExceptionBecauseItWrapsToTheSentinel()
    {
        _ = Assert.Throws<OverflowException>(() =>
        {
            var value = NaInt<sbyte>.MinValue;
            value--;
        });
        _ = Assert.Throws<OverflowException>(() =>
        {
            var value = NaInt<sbyte>.MinValue;

            checked
            {
                value--;
            }
        });
    }

    [Theory]
    [InlineData(1, 4, 16, 0, 0)]
    [InlineData(40, 3, 320, 5, 5)]
    [InlineData(-16, 2, -64, -4, 1073741820)]
    public void ShiftOperators_WithValue_ReturnUnderlyingResult(
        int value,
        int shiftAmount,
        int shiftedLeft,
        int shiftedRight,
        int shiftedRightUnsigned)
    {
        NaInt<int> x = value;

        Assert.Equal(shiftedLeft, (int)(x << shiftAmount));
        Assert.Equal(shiftedRight, (int)(x >> shiftAmount));
        Assert.Equal(shiftedRightUnsigned, (int)(x >>> shiftAmount));
    }

    [Fact]
    public void ShiftOperators_WithNa_ReturnNa()
    {
        var na = NaInt<int>.Na;

        Assert.True((na << 2).IsNa);
        Assert.True((na >> 2).IsNa);
        Assert.True((na >>> 2).IsNa);
    }

    [Theory]
    [InlineData((byte)6, (byte)3)]
    [InlineData((sbyte)6, (sbyte)3)]
    [InlineData((short)6, (short)3)]
    [InlineData((ushort)6, (ushort)3)]
    [InlineData(6, 3)]
    [InlineData(6u, 3u)]
    [InlineData(6L, 3L)]
    [InlineData(6UL, 3UL)]
    public void Operators_ForEveryUnderlyingType_MatchTheUnderlyingTypeAndPropagateNa<T>(T left, T right)
        where T : struct, IBinaryInteger<T>, IMinMaxValue<T>
    {
        NaInt<T> x = left;
        NaInt<T> y = right;
        var na = NaInt<T>.Na;
        var otherNa = NaInt<T>.Na;

        Assert.Equal(left + right, (T)(x + y));
        Assert.Equal(left - right, (T)(x - y));
        Assert.Equal(left * right, (T)(x * y));
        Assert.Equal(left / right, (T)(x / y));
        Assert.Equal(left % right, (T)(x % y));
        Assert.Equal(left & right, (T)(x & y));
        Assert.Equal(left | right, (T)(x | y));
        Assert.Equal(left ^ right, (T)(x ^ y));
        Assert.Equal(left << 2, (T)(x << 2));
        Assert.Equal(left >> 1, (T)(x >> 1));
        Assert.Equal(left >>> 1, (T)(x >>> 1));
        Assert.True(x > y);
        Assert.True(y < x);
        Assert.True(x >= y);
        Assert.True(y <= x);

        Assert.True((na + y).IsNa);
        Assert.True((x - na).IsNa);
        Assert.True((na * y).IsNa);
        Assert.True((x / na).IsNa);
        Assert.True((x / T.Zero).IsNa);
        Assert.True((x % na).IsNa);
        Assert.False(na < x);
        Assert.False(na > x);
        Assert.False(na <= otherNa);
        Assert.False(na >= otherNa);
    }

    [Theory]
    [InlineData((byte)0)]
    [InlineData((sbyte)0)]
    [InlineData((short)0)]
    [InlineData((ushort)0)]
    [InlineData(0)]
    [InlineData(0u)]
    [InlineData(0L)]
    [InlineData(0UL)]
    public void Sentinel_ForEveryUnderlyingType_IsTheUnderlyingMaxValueAndIsNotRepresentable<T>(T zero)
        where T : struct, IBinaryInteger<T>, IMinMaxValue<T>
    {
        Assert.Equal(T.Zero, zero);
        Assert.Equal(T.MaxValue, NaInt<T>.Sentinel);
        Assert.Equal(T.MaxValue - T.One, (T)NaInt<T>.MaxValue);
        Assert.Equal(T.MinValue, (T)NaInt<T>.MinValue);
        Assert.True(NaInt<T>.Na.IsNa);
        Assert.False(NaInt<T>.MaxValue.IsNa);

        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new NaInt<T>(T.MaxValue));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => NaInt<T>.FromValue(T.MaxValue));
        _ = Assert.Throws<OverflowException>(() => NaInt<T>.MaxValue + T.One);
        _ = Assert.Throws<OverflowException>(() => checked(NaInt<T>.MaxValue + T.One));
        _ = Assert.Throws<NaValueException>(() => (T)NaInt<T>.Na);
    }
}
