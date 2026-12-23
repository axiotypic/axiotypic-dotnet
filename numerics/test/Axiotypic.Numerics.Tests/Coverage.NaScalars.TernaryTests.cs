// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

public class NaScalarsTernaryTests
{
    [Theory]
    [InlineData(1, 1, true)]
    [InlineData(1, 2, false)]
    [InlineData(1, null, null)]
    [InlineData(null, 1, null)]
    [InlineData(null, null, null)]
    public void TernaryEquals_NaWrapperOverload_IsNaWhenEitherSideIsNa(int? left, int? right, bool? expected)
    {
        NaInt<int> x = left;
        NaInt<int> y = right;

        Assert.Equal(expected, Ternary.Equals<NaInt<int>, int>(x, y).ToNullableBoolean());
        Assert.Equal(expected, Ternary.Equals(x, y).ToNullableBoolean());
        Assert.Equal(expected, Ternary.Equals(left, right).ToNullableBoolean());
        Assert.Equal(expected, x.TernaryEquals(y).ToNullableBoolean());
    }

    [Theory]
    [InlineData(1, 1, true, true, true)]
    [InlineData(1, 2, false, false, false)]
    [InlineData(1, null, false, false, true)]
    [InlineData(null, 1, false, false, true)]
    [InlineData(null, null, false, true, true)]
    public void EqualityHelpers_ForNullableAndNaValues_Agree(
        int? left,
        int? right,
        bool equalAndNeitherNa,
        bool equalOrBothNa,
        bool equalOrEitherNa)
    {
        NaInt<int> x = left;
        NaInt<int> y = right;
        NaFloat<double> floatX = (double?)left;
        NaFloat<double> floatY = (double?)right;

        Assert.Equal(equalAndNeitherNa, Ternary.EqualAndNeitherNa(left, right));
        Assert.Equal(equalOrBothNa, Ternary.EqualOrBothNa(left, right));
        Assert.Equal(equalOrEitherNa, Ternary.EqualOrEitherNa(left, right));

        Assert.Equal(equalAndNeitherNa, Ternary.EqualAndNeitherNa(x, y));
        Assert.Equal(equalOrBothNa, Ternary.EqualOrBothNa(x, y));
        Assert.Equal(equalOrEitherNa, Ternary.EqualOrEitherNa(x, y));

        Assert.Equal(equalAndNeitherNa, Ternary.EqualAndNeitherNa(floatX, floatY));
        Assert.Equal(equalOrBothNa, Ternary.EqualOrBothNa(floatX, floatY));
        Assert.Equal(equalOrEitherNa, Ternary.EqualOrEitherNa(floatX, floatY));
    }
}
