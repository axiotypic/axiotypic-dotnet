// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

/// <summary>
/// NA and NaN behavior through the series layer: arithmetic propagates a missing value, and a
/// comparison with a missing value or NaN is false.
/// </summary>
public sealed class SeriesNaCoverageTests
{
    private static void AssertNaInt(Series<NaInt<int>> actual, params int?[] expected)
    {
        Assert.Equal(expected.Length, actual.Length);

        for (var i = 0; i < expected.Length; i++)
        {
            if (expected[i] is { } value)
            {
                Assert.False(actual[i].IsNa, $"Element {i} is NA.");
                Assert.Equal(value, (int)actual[i]);
            }
            else
            {
                Assert.True(actual[i].IsNa, $"Element {i} is {actual[i]}, not NA.");
            }
        }
    }

    private static void AssertNaFloat(Series<NaFloat<double>> actual, params double?[] expected)
    {
        Assert.Equal(expected.Length, actual.Length);

        for (var i = 0; i < expected.Length; i++)
        {
            if (expected[i] is { } value)
            {
                Assert.False(actual[i].IsNa, $"Element {i} is NA.");
                Assert.Equal(value, (double)actual[i]);
            }
            else
            {
                Assert.True(actual[i].IsNa, $"Element {i} is {actual[i]}, not NA.");
            }
        }
    }

    [Fact]
    public void Arithmetic_NaInt_SeriesSeries_PropagatesNaFromEitherOperand()
    {
        var x = Series.Create<NaInt<int>>([6, null, 8, null, 10], "x");
        var y = Series.Create<NaInt<int>>([2, 3, null, null, 5], "y");

        AssertNaInt(x.Add(y), 8, null, null, null, 15);
        AssertNaInt(x.Subtract(y), 4, null, null, null, 5);
        AssertNaInt(x.Multiply(y), 12, null, null, null, 50);
        Assert.Equal("x", x.Add(y).Name);
        Assert.True(x.Add(y).IsNullable);
    }

    [Fact]
    public void Arithmetic_NaInt_SeriesScalar_PropagatesNaFromTheSeries()
    {
        var x = Series.Create<NaInt<int>>([6, null, 8]);
        NaInt<int> two = 2;

        AssertNaInt(x.Add(two), 8, null, 10);
        AssertNaInt(x.Subtract(two), 4, null, 6);
        AssertNaInt(x.Multiply(two), 12, null, 16);
    }

    [Fact]
    public void Arithmetic_NaInt_NaScalar_MakesEveryElementNa()
    {
        var x = Series.Create<NaInt<int>>([6, null, 8]);
        var na = NaInt<int>.Na;

        AssertNaInt(x.Add(na), null, null, null);
        AssertNaInt(x.Subtract(na), null, null, null);
        AssertNaInt(x.Multiply(na), null, null, null);
    }

    [Fact]
    public void Arithmetic_NaInt_DoesNotChangeTheOperands()
    {
        var x = Series.Create<NaInt<int>>([6, null, 8]);
        var y = Series.Create<NaInt<int>>([1, 2, null]);

        _ = x.Add(y);
        _ = x.Multiply(y);

        AssertNaInt(x, 6, null, 8);
        AssertNaInt(y, 1, 2, null);
    }

    [Fact]
    public void Arithmetic_NaFloat_SeriesSeries_PropagatesNaFromEitherOperand()
    {
        var x = Series.Create<NaFloat<double>>([6.5, null, 8.0, null, 10.0], "x");
        var y = Series.Create<NaFloat<double>>([2.0, 3.0, null, null, 0.5], "y");

        AssertNaFloat(x.Add(y), 8.5, null, null, null, 10.5);
        AssertNaFloat(x.Subtract(y), 4.5, null, null, null, 9.5);
        AssertNaFloat(x.Multiply(y), 13.0, null, null, null, 5.0);
        Assert.Equal("x", x.Multiply(y).Name);
    }

    [Fact]
    public void Arithmetic_NaFloat_SeriesScalar_PropagatesNa()
    {
        var x = Series.Create<NaFloat<double>>([6.5, null, 8.0]);
        NaFloat<double> scalar = 1.5;
        NaFloat<double> two = 2.0;

        AssertNaFloat(x.Add(scalar), 8.0, null, 9.5);
        AssertNaFloat(x.Subtract(scalar), 5.0, null, 6.5);
        AssertNaFloat(x.Multiply(two), 13.0, null, 16.0);
        AssertNaFloat(x.Add(NaFloat<double>.Na), null, null, null);
    }

    [Fact]
    public void Sum_NaInt_IsNaWhenAnyElementIsNa()
    {
        Assert.Equal(15, (int)Series.Create<NaInt<int>>([4, 5, 6]).Sum());
        Assert.True(Series.Create<NaInt<int>>([4, null, 6]).Sum().IsNa);
        Assert.True(Series.Create<NaFloat<double>>([4.0, null, 6.0]).Sum().IsNa);
    }

    [Fact]
    public void Comparisons_NaInt_AreFalseWhereEitherOperandIsNa()
    {
        var x = Series.Create<NaInt<int>>([1, null, 3, null]);
        var y = Series.Create<NaInt<int>>([0, 2, null, null]);

        Assert.Equal([true, false, false, false], x.GreaterThan(y).ToArray());
        Assert.Equal([true, false, false, false], x.GreaterThanOrEqual(y).ToArray());
        Assert.Equal([false, false, false, false], x.LessThan(y).ToArray());
        Assert.Equal([false, false, false, false], x.LessThanOrEqual(y).ToArray());
        Assert.Equal([false, false, false, false], SeriesPrimitives.Equals(x, y).ToArray());

        NaInt<int> one = 1;
        Assert.Equal([false, false, true, false], x.GreaterThan(one).ToArray());
        Assert.Equal([true, false, true, false], x.GreaterThanOrEqual(one).ToArray());
        Assert.Equal([false, false, false, false], one.GreaterThan(x).ToArray());
        Assert.Equal([true, false, false, false], SeriesPrimitives.Equals(x, one).ToArray());
        Assert.Equal([false, false, false, false], SeriesPrimitives.Equals(x, NaInt<int>.Na).ToArray());
    }

    [Fact]
    public void EqualsAllAndAny_NaInt_NaIsNotEqualToItself()
    {
        var x = Series.Create<NaInt<int>>([null, null]);

        // The operator, not IEquatable<T>.Equals, decides: NA == NA is false.
        Assert.True(x[0].Equals(x[1]));
        Assert.False(x.EqualsAll(x));
        Assert.False(x.EqualsAny(x));
        Assert.False(x.EqualsAny(NaInt<int>.Na));
    }

    [Fact]
    public void Comparisons_Double_AreFalseWhereEitherOperandIsNaN()
    {
        var x = Series.Create([1.0, double.NaN, 3.0, double.NaN, 5.0]);
        var y = Series.Create([double.NaN, double.NaN, 3.0, 2.0, 4.0]);

        Assert.Equal([false, false, false, false, true], x.GreaterThan(y).ToArray());
        Assert.Equal([false, false, true, false, true], x.GreaterThanOrEqual(y).ToArray());
        Assert.Equal([false, false, false, false, false], x.LessThan(y).ToArray());
        Assert.Equal([false, false, true, false, false], x.LessThanOrEqual(y).ToArray());
        Assert.Equal([false, false, true, false, false], SeriesPrimitives.Equals(x, y).ToArray());
    }

    [Fact]
    public void Comparisons_Double_WithNaNScalar_AreAllFalse()
    {
        var x = Series.Create([1.0, double.NaN, 3.0]);
        bool[] allFalse = [false, false, false];

        Assert.Equal(allFalse, x.GreaterThan(double.NaN).ToArray());
        Assert.Equal(allFalse, x.GreaterThanOrEqual(double.NaN).ToArray());
        Assert.Equal(allFalse, x.LessThan(double.NaN).ToArray());
        Assert.Equal(allFalse, x.LessThanOrEqual(double.NaN).ToArray());
        Assert.Equal(allFalse, SeriesPrimitives.Equals(x, double.NaN).ToArray());

        Assert.Equal(allFalse, double.NaN.GreaterThan(x).ToArray());
        Assert.Equal(allFalse, double.NaN.GreaterThanOrEqual(x).ToArray());
        Assert.Equal(allFalse, double.NaN.LessThan(x).ToArray());
        Assert.Equal(allFalse, double.NaN.LessThanOrEqual(x).ToArray());
    }

    [Fact]
    public void Comparisons_Double_NaNElement_IsFalseAgainstAnOrdinaryScalar()
    {
        var x = Series.Create([1.0, double.NaN, 3.0]);

        Assert.Equal([false, false, true], x.GreaterThan(2.0).ToArray());
        Assert.Equal([true, false, false], x.LessThan(2.0).ToArray());
        Assert.Equal([true, false, false], 2.0.GreaterThan(x).ToArray());
        Assert.Equal([false, false, true], 2.0.LessThanOrEqual(x).ToArray());
    }

    [Fact]
    public void Arithmetic_Double_PropagatesNaN()
    {
        var x = Series.Create([1.0, double.NaN, 3.0]);
        var y = Series.Create([double.NaN, 2.0, 4.0]);

        Assert.Equal([double.NaN, double.NaN, 7.0], x.Add(y).ToArray());
        Assert.Equal([double.NaN, double.NaN, 12.0], x.Multiply(y).ToArray());
        Assert.Equal([double.NaN, double.NaN, double.NaN], x.Subtract(double.NaN).ToArray());
        Assert.Equal([1.0, double.NaN, 3.0], x.Abs().ToArray());
    }
}
