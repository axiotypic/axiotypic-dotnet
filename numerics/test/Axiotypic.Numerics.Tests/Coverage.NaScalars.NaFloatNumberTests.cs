// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.DataFrames;

namespace Axiotypic.Numerics;

public class NaScalarsNaFloatNumberTests
{
    private static NaFloat<double> Apply(string op, NaFloat<double> x, NaFloat<double> y)
    {
        return op switch
        {
            "+" => x + y,
            "-" => x - y,
            "*" => x * y,
            "/" => x / y,
            "%" => x % y,
            "MaxMagnitude" => NaScalarsMath.MaxMagnitude(x, y),
            "MinMagnitude" => NaScalarsMath.MinMagnitude(x, y),
            "MaxMagnitudeNumber" => NaScalarsMath.MaxMagnitudeNumber(x, y),
            "MinMagnitudeNumber" => NaScalarsMath.MinMagnitudeNumber(x, y),
            _ => throw new ArgumentOutOfRangeException(nameof(op), op, "Unknown operator."),
        };
    }

    [Theory]
    [InlineData("+", 7.5, 2.5, 10.0)]
    [InlineData("-", 7.5, 2.5, 5.0)]
    [InlineData("*", 1.5, -2.0, -3.0)]
    [InlineData("/", 7.5, 2.5, 3.0)]
    [InlineData("/", 1.0, 0.0, double.PositiveInfinity)]
    [InlineData("/", -1.0, 0.0, double.NegativeInfinity)]
    [InlineData("%", 7.5, 2.0, 1.5)]
    [InlineData("%", -7.5, 2.0, -1.5)]
    [InlineData("+", double.MaxValue, double.MaxValue, double.PositiveInfinity)]
    [InlineData("MaxMagnitude", 3.0, -7.0, -7.0)]
    [InlineData("MinMagnitude", 3.0, -7.0, 3.0)]
    [InlineData("MaxMagnitudeNumber", 3.0, -7.0, -7.0)]
    [InlineData("MinMagnitudeNumber", 3.0, -7.0, 3.0)]
    public void BinaryOperator_WithValues_ReturnsIeeeResult(string op, double left, double right, double expected)
    {
        var result = Apply(op, left, right);

        Assert.False(result.IsNa);
        Assert.Equal(expected, (double)result);
    }

    [Theory]
    [InlineData("+")]
    [InlineData("-")]
    [InlineData("*")]
    [InlineData("/")]
    [InlineData("%")]
    [InlineData("MaxMagnitude")]
    [InlineData("MinMagnitude")]
    public void BinaryOperator_WithNaOnEitherSide_ReturnsNa(string op)
    {
        var na = NaFloat<double>.Na;

        Assert.True(Apply(op, na, 6.0).IsNa);
        Assert.True(Apply(op, 6.0, na).IsNa);
        Assert.True(Apply(op, na, na).IsNa);
    }

    [Theory]
    [InlineData("MaxMagnitudeNumber")]
    [InlineData("MinMagnitudeNumber")]
    public void MagnitudeNumber_WithOneNa_ReturnsTheOtherOperand(string op)
    {
        var na = NaFloat<double>.Na;

        Assert.Equal(6.0, (double)Apply(op, na, 6.0));
        Assert.Equal(6.0, (double)Apply(op, 6.0, na));
        Assert.True(Apply(op, na, na).IsNa);
    }

    [Theory]
    [InlineData("/", 0.0, 0.0)]
    [InlineData("-", double.PositiveInfinity, double.PositiveInfinity)]
    [InlineData("+", double.PositiveInfinity, double.NegativeInfinity)]
    [InlineData("*", double.PositiveInfinity, 0.0)]
    [InlineData("/", double.PositiveInfinity, double.NegativeInfinity)]
    [InlineData("%", 5.0, 0.0)]
    [InlineData("%", double.PositiveInfinity, 2.0)]
    public void BinaryOperator_WithAnIndeterminateResult_ReturnsNa(string op, double left, double right)
    {
        Assert.True(Apply(op, left, right).IsNa);
    }

    [Theory]
    [InlineData(1.0, 2.0, true, true, false, false)]
    [InlineData(2.0, 2.0, false, true, false, true)]
    [InlineData(3.0, 2.0, false, false, true, true)]
    [InlineData(-0.0, 0.0, false, true, false, true)]
    [InlineData(double.NegativeInfinity, double.MinValue, true, true, false, false)]
    [InlineData(double.PositiveInfinity, double.MaxValue, false, false, true, true)]
    [InlineData(null, 2.0, false, false, false, false)]
    [InlineData(2.0, null, false, false, false, false)]
    [InlineData(null, null, false, false, false, false)]
    public void ComparisonOperators_OrderValuesAndAreFalseForNa(
        double? left,
        double? right,
        bool lessThan,
        bool lessThanOrEqual,
        bool greaterThan,
        bool greaterThanOrEqual)
    {
        NaFloat<double> x = left;
        NaFloat<double> y = right;

        Assert.Equal(lessThan, x < y);
        Assert.Equal(lessThanOrEqual, x <= y);
        Assert.Equal(greaterThan, x > y);
        Assert.Equal(greaterThanOrEqual, x >= y);
    }

    [Theory]
    [InlineData(1.5, 1.5, true)]
    [InlineData(1.5, 2.5, false)]
    [InlineData(0.0, -0.0, true)]
    [InlineData(double.PositiveInfinity, double.PositiveInfinity, true)]
    [InlineData(double.PositiveInfinity, double.NegativeInfinity, false)]
    [InlineData(null, 1.5, false)]
    [InlineData(1.5, null, false)]
    [InlineData(null, null, false)]
    public void EqualityOperators_FollowIeeeSoNaNeverEqualsAnything(double? left, double? right, bool expectedEqual)
    {
        NaFloat<double> x = left;
        NaFloat<double> y = right;

        Assert.Equal(expectedEqual, x == y);
        Assert.Equal(!expectedEqual, x != y);
        Assert.Equal(expectedEqual, NaScalarsMath.AreEqual(x, y));
        Assert.Equal(!expectedEqual, NaScalarsMath.AreNotEqual(x, y));
        Assert.Equal(expectedEqual, x.EqualAndNotNa(y));
    }

    [Theory]
    [InlineData(1.5, 1.5, true)]
    [InlineData(1.5, 2.5, false)]
    [InlineData(0.0, -0.0, true)]
    [InlineData(double.NegativeInfinity, double.NegativeInfinity, true)]
    [InlineData(null, 1.5, null)]
    [InlineData(1.5, null, null)]
    [InlineData(null, null, null)]
    public void TernaryEquals_IsNaWhenEitherSideIsNa(double? left, double? right, bool? expected)
    {
        NaFloat<double> x = left;
        NaFloat<double> y = right;

        Assert.Equal(expected, x.TernaryEquals(y).ToNullableBoolean());
        Assert.Equal(expected, Ternary.Equals<NaFloat<double>, double>(x, y).ToNullableBoolean());
    }

    [Theory]
    [InlineData(1.5, 1.5, true, true)]
    [InlineData(1.5, 2.5, false, false)]
    [InlineData(0.0, -0.0, true, true)]
    [InlineData(null, 1.5, false, true)]
    [InlineData(1.5, null, false, true)]
    [InlineData(null, null, true, true)]
    public void Equals_TreatsNaAsEqualToNa(double? left, double? right, bool equalOrBothNa, bool equalOrEitherNa)
    {
        NaFloat<double> x = left;
        NaFloat<double> y = right;

        Assert.Equal(equalOrBothNa, x.Equals(y));
        Assert.Equal(equalOrBothNa, x.EqualOrBothNa(y));
        Assert.Equal(equalOrBothNa, x.Equals((object)y));
        Assert.Equal(equalOrEitherNa, x.EqualOrEitherNa(y));

        if (equalOrBothNa)
        {
            Assert.Equal(x.GetHashCode(), y.GetHashCode());
        }
    }

    [Fact]
    public void Equals_ObjectOfAnotherTypeOrNull_IsFalse()
    {
        NaFloat<double> value = 1.5;

        Assert.False(value.Equals((object?)null));
        Assert.False(value.Equals((object)"1.5"));
        Assert.False(value.Equals((object)new NaFloat<float>(1.5f)));
        Assert.False(NaFloat<double>.Na.Equals((object)double.NaN));
    }

    [Fact]
    public void EveryNaNBitPattern_IsNaAndEqualToNa()
    {
        var payloadNaN = new NaFloat<double>(BitConverter.Int64BitsToDouble(0x7FF8_0000_0000_0001));
        var negativeNaN = new NaFloat<double>(-double.NaN);

        Assert.True(payloadNaN.IsNa);
        Assert.True(negativeNaN.IsNa);
        Assert.True(payloadNaN.Equals(NaFloat<double>.Na));
        Assert.True(negativeNaN.Equals(payloadNaN));
        Assert.Equal(0, payloadNaN.GetHashCode());
        Assert.Equal(0, negativeNaN.GetHashCode());
    }

    [Theory]
    [InlineData(1.0, 2.0, -1)]
    [InlineData(2.0, 2.0, 0)]
    [InlineData(3.0, 2.0, 1)]
    [InlineData(null, 2.0, -1)]
    [InlineData(null, double.NegativeInfinity, -1)]
    [InlineData(2.0, null, 1)]
    [InlineData(null, null, 0)]
    public void CompareTo_OrdersValuesWithNaFirst(double? left, double? right, int expectedSign)
    {
        NaFloat<double> x = left;
        NaFloat<double> y = right;

        Assert.Equal(expectedSign, Math.Sign(x.CompareTo(y)));
        Assert.Equal(expectedSign, Math.Sign(((IComparable)x).CompareTo(y)));
    }

    [Fact]
    public void CompareTo_Object_AcceptsTheUnderlyingTypeAndRejectsOthers()
    {
        IComparable value = new NaFloat<double>(1.5);

        Assert.True(value.CompareTo(2.5) < 0);
        Assert.Equal(0, value.CompareTo(1.5));
        Assert.True(value.CompareTo(0.5) > 0);

        var exception = Assert.Throws<ArgumentException>(() => value.CompareTo("1.5"));
        Assert.Equal("obj", exception.ParamName);
        _ = Assert.Throws<ArgumentException>(() => value.CompareTo(1.5f));
    }

    [Fact]
    public void Sort_PutsNaFirst()
    {
        NaFloat<double>[] values = [3.0, NaFloat<double>.Na, double.NegativeInfinity, 1.0];

        Array.Sort(values);

        Assert.True(values[0].IsNa);
        Assert.Equal(double.NegativeInfinity, (double)values[1]);
        Assert.Equal(1.0, (double)values[2]);
        Assert.Equal(3.0, (double)values[3]);
    }

    [Theory]
    [InlineData(1.5, -1.5)]
    [InlineData(-2.0, 2.0)]
    [InlineData(double.PositiveInfinity, double.NegativeInfinity)]
    public void UnaryOperators_WithValue_ReturnIeeeResult(double value, double negated)
    {
        NaFloat<double> x = value;

        Assert.Equal(negated, (double)-x);
        Assert.Equal(value, (double)+x);
        Assert.Equal(Math.Abs(value), (double)NaScalarsMath.Abs(x));
        Assert.Equal(Math.Abs(value), (double)NaScalarsMath.Abs(-x));
    }

    [Fact]
    public void UnaryOperators_WithNa_ReturnNa()
    {
        var na = NaFloat<double>.Na;

        Assert.True((-na).IsNa);
        Assert.True((+na).IsNa);
        Assert.True(NaScalarsMath.Abs(na).IsNa);
    }

    [Fact]
    public void CopySign_TakesTheSignOfTheSecondValueAndPropagatesNa()
    {
        NaFloat<double> five = 5.0;
        NaFloat<double> minusZero = -0.0;
        var na = NaFloat<double>.Na;

        Assert.Equal(-5.0, (double)NaScalarsMath.CopySign(five, minusZero));
        Assert.Equal(5.0, (double)NaScalarsMath.CopySign(-five, NaFloat<double>.Zero));
        Assert.True(double.IsNegative((double)NaScalarsMath.CopySign(NaFloat<double>.Zero, -five)));
        Assert.True(NaScalarsMath.CopySign(five, na).IsNa);
        Assert.True(NaScalarsMath.CopySign(-five, na).IsNa);
        Assert.True(NaScalarsMath.CopySign(na, five).IsNa);
    }

    [Fact]
    public void CopySign_OfASeries_PropagatesNa()
    {
        var na = NaFloat<double>.Na;
        var x = Series.Create<NaFloat<double>>([5.0, -5.0, na, 7.0]);

        Assert.Equal([-5.0, 5.0, na, na], x.CopySign(Series.Create<NaFloat<double>>([-1.0, 0.0, 1.0, na])).AsReadOnlySpan());
        Assert.Equal([na, na, na, na], x.CopySign(na).AsReadOnlySpan());
    }

    [Fact]
    public void IncrementAndDecrement_StepByOneAndKeepNa()
    {
        NaFloat<double> value = 1.5;
        var na = NaFloat<double>.Na;

        value++;
        Assert.Equal(2.5, (double)value);
        value--;
        value--;
        Assert.Equal(0.5, (double)value);

        na++;
        Assert.True(na.IsNa);
        na--;
        Assert.True(na.IsNa);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(1.5)]
    [InlineData(-2.0)]
    [InlineData(3.0)]
    [InlineData(double.Epsilon)]
    [InlineData(double.MaxValue)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(double.NaN)]
    public void Predicates_MatchTheUnderlyingDouble(double value)
    {
        NaFloat<double> x = value;

        Assert.Equal(NaScalarsMath.IsCanonical(value), NaScalarsMath.IsCanonical(x));
        Assert.Equal(NaScalarsMath.IsComplexNumber(value), NaScalarsMath.IsComplexNumber(x));
        Assert.Equal(double.IsEvenInteger(value), NaScalarsMath.IsEvenInteger(x));
        Assert.Equal(double.IsFinite(value), NaScalarsMath.IsFinite(x));
        Assert.Equal(NaScalarsMath.IsImaginaryNumber(value), NaScalarsMath.IsImaginaryNumber(x));
        Assert.Equal(double.IsInfinity(value), NaScalarsMath.IsInfinity(x));
        Assert.Equal(double.IsInteger(value), NaScalarsMath.IsInteger(x));
        Assert.Equal(double.IsNaN(value), NaScalarsMath.IsNaN(x));
        Assert.Equal(double.IsNaN(value), NaFloat<double>.IsNaN(x));
        Assert.Equal(double.IsNegative(value), NaScalarsMath.IsNegative(x));
        Assert.Equal(double.IsNegativeInfinity(value), NaScalarsMath.IsNegativeInfinity(x));
        Assert.Equal(double.IsNormal(value), NaScalarsMath.IsNormal(x));
        Assert.Equal(double.IsOddInteger(value), NaScalarsMath.IsOddInteger(x));
        Assert.Equal(double.IsPositive(value), NaScalarsMath.IsPositive(x));
        Assert.Equal(double.IsPositiveInfinity(value), NaScalarsMath.IsPositiveInfinity(x));
        Assert.Equal(double.IsRealNumber(value), NaScalarsMath.IsRealNumber(x));
        Assert.Equal(double.IsSubnormal(value), NaScalarsMath.IsSubnormal(x));
        Assert.Equal(NaScalarsMath.IsZero(value), NaScalarsMath.IsZero(x));
    }

    [Fact]
    public void Predicates_ClassifyRepresentativeValues()
    {
        var na = NaFloat<double>.Na;

        Assert.True(NaScalarsMath.IsEvenInteger<NaFloat<double>>(2.0));
        Assert.True(NaScalarsMath.IsOddInteger<NaFloat<double>>(3.0));
        Assert.False(NaScalarsMath.IsInteger<NaFloat<double>>(1.5));
        Assert.True(NaScalarsMath.IsNegative<NaFloat<double>>(-0.0));
        Assert.True(NaScalarsMath.IsZero<NaFloat<double>>(-0.0));
        Assert.True(NaScalarsMath.IsSubnormal<NaFloat<double>>(double.Epsilon));
        Assert.False(NaScalarsMath.IsNormal<NaFloat<double>>(double.Epsilon));
        Assert.True(NaScalarsMath.IsPositiveInfinity<NaFloat<double>>(double.PositiveInfinity));
        Assert.True(NaScalarsMath.IsNegativeInfinity<NaFloat<double>>(double.NegativeInfinity));
        Assert.True(NaScalarsMath.IsCanonical<NaFloat<double>>(1.5));
        Assert.False(NaScalarsMath.IsComplexNumber<NaFloat<double>>(1.5));
        Assert.False(NaScalarsMath.IsImaginaryNumber<NaFloat<double>>(1.5));

        Assert.True(NaScalarsMath.IsNaN(na));
        Assert.False(NaScalarsMath.IsFinite(na));
        Assert.False(NaScalarsMath.IsInfinity(na));
        Assert.False(NaScalarsMath.IsInteger(na));
        Assert.False(NaScalarsMath.IsNormal(na));
        Assert.False(NaScalarsMath.IsRealNumber(na));
        Assert.False(NaScalarsMath.IsZero(na));
    }

    [Fact]
    public void NaValueInterface_ExposesHasValueAndBoxedValue()
    {
        INaValue value = new NaFloat<double>(1.5);
        INaValue na = NaFloat<double>.Na;

        Assert.True(value.HasValue);
        Assert.False(value.IsNa);
        Assert.Equal(1.5, Assert.IsType<double>(value.Value));
        Assert.False(na.HasValue);
        Assert.True(na.IsNa);
    }

    [Fact]
    public void ImplicitConversions_WrapAndUnwrapTheUnderlyingValue()
    {
        NaFloat<double> fromNullable = (double?)2.5;
        NaFloat<double> fromNull = (double?)null;
        double unwrapped = new NaFloat<double>(2.5);
        double unwrappedNa = NaFloat<double>.Na;

        Assert.Equal(2.5, (double)fromNullable);
        Assert.True(fromNull.IsNa);
        Assert.Equal(2.5, unwrapped);
        Assert.True(double.IsNaN(unwrappedNa));
    }

    [Theory]
    [InlineData(6.5f, 2f)]
    [InlineData(6.5d, 2d)]
    public void Members_ForSingleAndDouble_MatchTheUnderlyingType<T>(T left, T right)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        AssertMembersMatchTheUnderlyingType(left, right);
    }

    [Fact]
    public void Members_ForHalf_MatchTheUnderlyingType()
    {
        AssertMembersMatchTheUnderlyingType((Half)6.5f, (Half)2f);
    }

    private static void AssertMembersMatchTheUnderlyingType<T>(T left, T right)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        NaFloat<T> x = left;
        NaFloat<T> y = right;
        var na = NaFloat<T>.Na;

        Assert.Equal(left + right, (T)(x + y));
        Assert.Equal(left - right, (T)(x - y));
        Assert.Equal(left * right, (T)(x * y));
        Assert.Equal(left / right, (T)(x / y));
        Assert.Equal(left % right, (T)(x % y));
        Assert.Equal(-left, (T)(-x));
        Assert.True(x > y);
        Assert.True(y < x);
        Assert.True(x >= y);
        Assert.True(y <= x);
        Assert.True(x.CompareTo(y) > 0);

        Assert.True((x + na).IsNa);
        Assert.True((na - y).IsNa);
        Assert.True((x * na).IsNa);
        Assert.True((na / y).IsNa);
        Assert.True((x % na).IsNa);
        Assert.False(na < x);
        Assert.False(na > x);

        Assert.True(T.IsNaN(NaFloat<T>.Sentinel));
        Assert.True(na.IsNa);
        Assert.True(NaFloat<T>.FromValue(T.NaN).IsNa);
        Assert.True(NaScalarsMath.Na<NaFloat<T>, T>().IsNa);
        Assert.Equal(T.MaxValue, (T)NaFloat<T>.MaxValue);
        Assert.Equal(T.MinValue, (T)NaFloat<T>.MinValue);
        Assert.Equal(T.MaxValue, (T)NaScalarsMath.MaxValue<NaFloat<T>>());
        Assert.Equal(T.MinValue, (T)NaScalarsMath.MinValue<NaFloat<T>>());
        Assert.Equal(T.One, (T)NaFloat<T>.One);
        Assert.Equal(T.Zero, (T)NaFloat<T>.Zero);
        Assert.Equal(T.Zero, (T)NaScalarsMath.AdditiveIdentity<NaFloat<T>>());
        Assert.Equal(T.One, (T)NaScalarsMath.MultiplicativeIdentity<NaFloat<T>>());
        Assert.Equal(2, NaScalarsMath.Radix<NaFloat<T>>());
        Assert.Equal(left, (T)NaFloat<T>.FromValue(left));
        Assert.Equal(left, (T)NaScalarsConvert.FromValue<NaFloat<T>, T>(left));
        Assert.Equal(left, NaScalarsMath.ValueOf<NaFloat<T>, T>(x));
    }
}
