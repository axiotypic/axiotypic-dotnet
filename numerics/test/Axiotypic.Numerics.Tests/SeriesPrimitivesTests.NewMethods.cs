// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public partial class SeriesPrimitivesTests
{
    // -------- Parity: LessThanOrEqual + Equals family --------

    [Fact]
    public void LessThanOrEqual_SeriesSeries_ReturnsMask()
    {
        Series<int> x = [1, 2, 3, 4];
        Series<int> y = [2, 2, 2, 2];
        var mask = x.LessThanOrEqual(y);
        Assert.Equal(new Series<bool>([true, true, false, false]), mask);
    }

    [Fact]
    public void LessThanOrEqual_SeriesScalar_ReturnsMask()
    {
        Series<int> x = [1, 2, 3, 4];
        var mask = x.LessThanOrEqual(2);
        Assert.Equal(new Series<bool>([true, true, false, false]), mask);
    }

    [Fact]
    public void LessThanOrEqual_ScalarSeries_ReturnsMask()
    {
        Series<int> y = [1, 2, 3, 4];
        var mask = 2.LessThanOrEqual(y);
        Assert.Equal(new Series<bool>([false, true, true, true]), mask);
    }

    [Fact]
    public void Equals_SeriesSeries_ReturnsMask()
    {
        Series<int> x = [1, 2, 3];
        Series<int> y = [1, 5, 3];
        var mask = SeriesPrimitives.Equals(x, y);
        Assert.Equal(new Series<bool>([true, false, true]), mask);
    }

    [Fact]
    public void Equals_SeriesScalar_ReturnsMask()
    {
        Series<int> x = [1, 2, 3, 2];
        var mask = SeriesPrimitives.Equals(x, 2);
        Assert.Equal(new Series<bool>([false, true, false, true]), mask);
    }

    [Fact]
    public void EqualsAll_Identical_ReturnsTrue()
    {
        Series<int> x = [1, 2, 3];
        Series<int> y = [1, 2, 3];
        Assert.True(x.EqualsAll(y));
    }

    [Fact]
    public void EqualsAny_OneMatch_ReturnsTrue()
    {
        Series<int> x = [1, 2, 3];
        Series<int> y = [9, 2, 7];
        Assert.True(x.EqualsAny(y));
    }

    // -------- Abs / Negate --------

    [Fact]
    public void Abs_Series_ReturnsAbsoluteValues()
    {
        Series<int> x = [-3, -1, 0, 1, 3];
        var result = x.Abs();
        Assert.Equal(new Series<int>([3, 1, 0, 1, 3]), result);
    }

    [Fact]
    public void Negate_Series_ReturnsNegatedValues()
    {
        Series<int> x = [1, -2, 3];
        var result = x.Negate();
        Assert.Equal(new Series<int>([-1, 2, -3]), result);
    }

    // -------- Reductions --------

    [Fact]
    public void Min_Max_Mean_Series()
    {
        Series<int> x = [5, 3, 8, 1, 4];
        Assert.Equal(1, x.Min());
        Assert.Equal(8, x.Max());
    }

    [Fact]
    public void Mean_Series_Double()
    {
        Series<double> x = [1.0, 2.0, 3.0, 4.0, 5.0];
        Assert.Equal(3.0, x.Mean(), 1e-10);
    }

    // -------- Statistics --------

    [Fact]
    public void Variance_Series_Double()
    {
        Series<double> x = [1.0, 2.0, 3.0, 4.0, 5.0];
        Assert.Equal(2.5, x.Variance());
    }

    [Fact]
    public void PopulationVariance_Series_Double()
    {
        Series<double> x = [1.0, 2.0, 3.0, 4.0, 5.0];
        Assert.Equal(2.0, x.PopulationVariance());
    }

    [Fact]
    public void StandardDeviation_Series_Double()
    {
        Series<double> x = [1.0, 2.0, 3.0, 4.0, 5.0];
        Assert.Equal(Math.Sqrt(2.5), x.StandardDeviation(), 1e-10);
    }

    [Fact]
    public void PopulationStandardDeviation_Series_Double()
    {
        Series<double> x = [1.0, 2.0, 3.0, 4.0, 5.0];
        Assert.Equal(Math.Sqrt(2.0), x.PopulationStandardDeviation(), 1e-10);
    }

    [Fact]
    public void GeometricMean_Series_Double()
    {
        Series<double> x = [1.0, 2.0, 4.0, 8.0];
        Assert.Equal(Math.Pow(64.0, 0.25), x.GeometricMean(), 1e-10);
    }

    [Fact]
    public void HarmonicMean_Series_Double()
    {
        Series<double> x = [1.0, 2.0, 4.0];
        Assert.Equal(12.0 / 7.0, x.HarmonicMean(), 1e-10);
    }

    [Fact]
    public void Median_Series_Odd()
    {
        Series<int> x = [3, 1, 2];
        Assert.Equal(2, x.Median());
    }

    [Fact]
    public void Mode_Series()
    {
        Series<int> x = [1, 2, 2, 3, 3, 3, 4];
        Assert.Equal(3, x.Mode());
    }

    [Fact]
    public void Quantiles_Series_Quartiles()
    {
        Series<double> x = [1.0, 2.0, 3.0, 4.0, 5.0];
        var q = x.Quantiles(4).ToArray();
        Assert.Equal(3, q.Length);
        Assert.Equal(2.0, q[0], 1e-10);
        Assert.Equal(3.0, q[1], 1e-10);
        Assert.Equal(4.0, q[2], 1e-10);
    }

    // -------- Element-wise math --------

    [Fact]
    public void Sqrt_Series_Double()
    {
        Series<double> x = [0, 1, 4, 9, 16];
        var result = x.Sqrt();
        Assert.Equal(new Series<double>([0, 1, 2, 3, 4]), result);
    }

    [Fact]
    public void Log_Then_Exp_RoundTrips()
    {
        Series<double> x = [1.0, 2.0, 4.0, 8.0];
        var back = x.Log().Exp();
        for (var i = 0; i < x.Length; i++)
        {
            Assert.Equal(x[i], back[i], 1e-10);
        }
    }

    [Fact]
    public void Pow_Series_Scalar()
    {
        Series<double> x = [2.0, 3.0, 4.0];
        var result = x.Pow(2.0);
        Assert.Equal(new Series<double>([4.0, 9.0, 16.0]), result);
    }

    // -------- Rounding --------

    [Fact]
    public void Floor_Ceiling_Round_Truncate()
    {
        Series<double> x = [1.4, 1.5, -1.4, -1.5];
        Assert.Equal(new Series<double>([1, 1, -2, -2]), x.Floor());
        Assert.Equal(new Series<double>([2, 2, -1, -1]), x.Ceiling());
        Assert.Equal(new Series<double>([1, 2, -1, -2]), x.Round()); // banker's rounding
        Assert.Equal(new Series<double>([1, 1, -1, -1]), x.Truncate());
    }

    // -------- Clamp / Sign --------

    [Fact]
    public void Clamp_Series_Scalar_Scalar()
    {
        Series<int> x = [-5, 0, 3, 7, 10];
        var result = x.Clamp(0, 6);
        Assert.Equal(new Series<int>([0, 0, 3, 6, 6]), result);
    }

    [Fact]
    public void Clamp_MinAboveMax_GivesMaxForEveryNumberType()
    {
        // TensorPrimitives uses vectors for some of these types and calls the type's own Clamp for the others.
        AssertGivesMax<sbyte>();
        AssertGivesMax<byte>();
        AssertGivesMax<short>();
        AssertGivesMax<ushort>();
        AssertGivesMax<int>();
        AssertGivesMax<uint>();
        AssertGivesMax<long>();
        AssertGivesMax<ulong>();
        AssertGivesMax<Int128>();
        AssertGivesMax<UInt128>();
        AssertGivesMax<decimal>();
        AssertGivesMax<Half>(Half.NaN);
        AssertGivesMax<float>(float.NaN);
        AssertGivesMax<double>(double.NaN);
        AssertGivesMax<NaInt<int>>(NaInt<int>.Na);
        AssertGivesMax<NaInt<long>>(NaInt<long>.Na);
        AssertGivesMax<NaFloat<float>>(NaFloat<float>.Na);
        AssertGivesMax<NaFloat<double>>(NaFloat<double>.Na);

        static void AssertGivesMax<T>(T? missing = null)
            where T : struct, INumber<T>
        {
            // Long enough for vector blocks and a tail.
            var values = Enumerable.Range(0, 37).Select(i => T.CreateChecked(i % 5)).ToArray();
            var expected = Enumerable.Repeat(T.CreateChecked(2), values.Length).ToArray();
            if (missing is { } value)
            {
                values[3] = expected[3] = value;
                values[^1] = expected[^1] = value;
            }

            var actual = Series.Create(values).Clamp(T.CreateChecked(3), T.CreateChecked(2));
            Assert.Equal(expected, actual.ToArray());
            Assert.True(Series.Create<T>(0).Clamp(T.CreateChecked(3), T.CreateChecked(2)).IsEmpty);
        }
    }

    [Fact]
    public void Clamp_MissingBound_GivesOnlyMissingValues()
    {
        AssertGivesMissing(Half.NaN);
        AssertGivesMissing(float.NaN);
        AssertGivesMissing(double.NaN);
        AssertGivesMissing(NaInt<int>.Na);
        AssertGivesMissing(NaFloat<float>.Na);
        AssertGivesMissing(NaFloat<double>.Na);

        static void AssertGivesMissing<T>(T missing)
            where T : struct, INumber<T>
        {
            var x = Series.Create(Enumerable.Range(0, 37).Select(i => T.CreateChecked(i % 5)).ToArray());
            Assert.All(x.Clamp(missing, T.One).ToArray(), value => Assert.True(T.IsNaN(value)));
            Assert.All(x.Clamp(T.One, missing).ToArray(), value => Assert.True(T.IsNaN(value)));
        }
    }

    [Fact]
    public void Sign_Series()
    {
        Series<int> x = [-5, 0, 3];
        var result = x.Sign();
        Assert.Equal(new Series<int>([-1, 0, 1]), result);
    }

    [Fact]
    public void Sign_OfAMissingValue_Throws()
    {
        Series<double> doubles = [1, double.NaN];
        Series<Half> halves = [Half.One, Half.NaN];
        Series<NaInt<int>> integers = [1, NaInt<int>.Na];
        Series<NaFloat<float>> floats = [1f, NaFloat<float>.Na];

        _ = Assert.Throws<ArithmeticException>(() => doubles.Sign());
        _ = Assert.Throws<ArithmeticException>(() => halves.Sign());
        _ = Assert.Throws<ArithmeticException>(() => integers.Sign());
        _ = Assert.Throws<ArithmeticException>(() => floats.Sign());
    }

    // -------- Linear algebra --------

    // -------- Trig / Hyperbolic --------

    [Fact]
    public void Sin_Cos_At_Zero()
    {
        Series<double> x = [0.0];
        Assert.Equal(0.0, x.Sin()[0], 1e-10);
        Assert.Equal(1.0, x.Cos()[0], 1e-10);
    }

    [Fact]
    public void Tanh_AtZero_ReturnsZero()
    {
        Series<double> x = [0.0];
        Assert.Equal(0.0, x.Tanh()[0], 1e-10);
    }

    // -------- Is* predicates --------

    // -------- Activations --------

    [Fact]
    public void Sigmoid_AtZero_ReturnsHalf()
    {
        Series<double> x = [0.0];
        Assert.Equal(0.5, x.Sigmoid()[0], 1e-10);
    }

    [Fact]
    public void SoftMax_SumsToOne()
    {
        Series<double> x = [1.0, 2.0, 3.0];
        var result = x.SoftMax();
        var sum = result[0] + result[1] + result[2];
        Assert.Equal(1.0, sum, 1e-10);
    }

    // -------- Degrees/Radians --------

    [Fact]
    public void DegreesToRadians_180_Equals_Pi()
    {
        Series<double> x = [180.0];
        Assert.Equal(Math.PI, x.DegreesToRadians()[0], 1e-10);
    }

    // -------- Bitwise --------
}
