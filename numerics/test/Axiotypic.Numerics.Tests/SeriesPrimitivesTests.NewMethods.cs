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

    [Fact]
    public void Sinh_Tanh_KeepTheirPrecisionNearZero_AtEveryLength()
    {
        AssertPrecise<double>(1e-15);
        AssertPrecise<float>(1e-6);

        static void AssertPrecise<T>(double tolerance)
            where T : struct, IBinaryFloatingPointIeee754<T>
        {
            double[] points = [0, -0.0, 1e-20, -1e-20, 1e-3, -0.5, 2];
            for (var length = 1; length <= 37; length++)
            {
                Series<T> x = [.. Enumerable.Range(0, length).Select(i => T.CreateChecked(points[i % points.Length]))];
                var sinh = x.Sinh();
                var tanh = x.Tanh();
                for (var i = 0; i < length; i++)
                {
                    AssertClose(Math.Sinh(double.CreateChecked(x[i])), double.CreateChecked(sinh[i]));
                    AssertClose(Math.Tanh(double.CreateChecked(x[i])), double.CreateChecked(tanh[i]));
                }
            }

            void AssertClose(double expected, double actual)
            {
                Assert.Equal(double.IsNegative(expected), double.IsNegative(actual));
                Assert.InRange(Math.Abs(actual - expected), 0, tolerance * Math.Abs(expected));
            }
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(8)]
    [InlineData(16)]
    public void CopySign_OfTheSmallestInteger_ThrowsAtEveryLength(int length)
    {
        AssertThrows<sbyte>();
        AssertThrows<short>();
        AssertThrows<int>();
        AssertThrows<long>();

        void AssertThrows<T>()
            where T : struct, IBinaryInteger<T>, IMinMaxValue<T>
        {
            Series<T> smallest = [.. Enumerable.Repeat(T.MinValue, length)];
            var negative = -T.One;
            Series<T> signs = [.. Enumerable.Range(0, length).Select(i => i == length - 1 ? T.One : negative)];

            _ = Assert.Throws<OverflowException>(() => smallest.CopySign(T.One));
            _ = Assert.Throws<OverflowException>(() => smallest.CopySign(signs));
            Assert.Equal(smallest, smallest.CopySign(negative));
            Assert.Equal(smallest, smallest.CopySign(smallest));
        }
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

    [Theory]
    [InlineData(new[] { 1000.0, 0 }, new[] { 1.0, 0 })]
    [InlineData(new[] { 709.0, 709, 709, 709 }, new[] { 0.25, 0.25, 0.25, 0.25 })]
    [InlineData(new[] { -1000.0, -1000 }, new[] { 0.5, 0.5 })]
    [InlineData(new[] { -1e308, 1e308 }, new[] { 0.0, 1 })]
    [InlineData(new[] { double.NegativeInfinity, 0 }, new[] { 0.0, 1 })]
    [InlineData(new[] { double.NaN, 0 }, new[] { double.NaN, double.NaN })]
    public void SoftMax_OfLargeValues_IsFinite(double[] values, double[] expected)
    {
        Assert.Equal(expected, Series.Create(values).SoftMax());
        if (values.All(v => Math.Abs(v) < 1e30))
        {
            Assert.Equal(expected.Select(v => (float)v), Series.Create(values.Select(v => (float)v).ToArray()).SoftMax());
            Assert.Equal(expected.Select(v => (Half)v), Series.Create(values.Select(v => (Half)v).ToArray()).SoftMax());
        }
    }

    [Theory]
    [InlineData(3_000)]
    [InlineData(100_000)]
    public void SoftMax_OfManyNarrowValues_AddsUpToOne(int length)
    {
        // The largest whole number that a Half can count to one at a time is 2,048.
        AssertShares((Half)1, (Half)(1.0 / length));
        AssertShares(1f, (float)(1.0 / length));

        void AssertShares<T>(T value, T expected)
            where T : struct, IFloatingPointIeee754<T>
        {
            Assert.All(Series.Create(Enumerable.Repeat(value, length).ToArray()).SoftMax(), x => Assert.Equal(expected, x));
        }
    }

    [Fact]
    public void SoftMax_OfALongFloatSeries_IsAccurate()
    {
        float[] values = [.. Enumerable.Range(0, 200_000).Select(i => i % 7 * 0.5f)];
        var total = values.Sum(value => Math.Exp(value));

        var result = Series.Create(values).SoftMax();

        for (var i = 0; i < 7; i++)
        {
            Assert.Equal(1, result[i] / (Math.Exp(values[i]) / total), 1e-6);
        }
    }

    [Fact]
    public void HyperbolicFunctions_AreThoseOfTheType_AtEveryLength()
    {
        double[] values = [1e-20, 1e-5, 0.5, 20.0, 700.1, 709.9, -1e-9, -699.7, -2.0];
        foreach (var length in new[] { 1, values.Length })
        {
            var part = values[..length];
            Assert.Equal(part.Select(Math.Sinh), Series.Create(part).Sinh());
            Assert.Equal(part.Select(Math.Cosh), Series.Create(part).Cosh());
            Assert.Equal(part.Select(Math.Tanh), Series.Create(part).Tanh());
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(16)]
    public void Sigmoid_OfANegativeHalf_IsNotZero_AtEveryLength(int length)
    {
        Series<Half> x = [.. Enumerable.Repeat((Half)(-12), length)];
        Assert.All(x.Sigmoid(), value => Assert.Equal((Half)(1 / (1 + Math.Exp(12))), value));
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
