// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

namespace Axiotypic.MachineLearning.Bayesian;

public sealed class PosteriorSummaryTests
{
    private static PosteriorShapResult Intercepts(double[] values, double[]? weights = null)
    {
        var spec = Gaussian(Series.Create([1d, 2], name: "y")).On(Intercept);
        ReadOnlyDataFrame rows = [ReadOnlySeries.Create([0d], name: "unused")];
        return PosteriorShap.ExactFromCoefficients(spec, Tensor.Create(values, [1, values.Length, 1]),
            rows, rows, PredictionScale.Mean, weights is null ? null : Tensor.Create(weights, [1, weights.Length]),
            cancellationToken: TestContext.Current.CancellationToken);
    }

    [Fact]
    public void OppositePredictionsRetainTheirSmallMean()
    {
        // Consecutive doubles here differ by two. Dividing by the largest magnitude changes that difference.
        var result = Intercepts([1e16, -9_999_999_999_999_998d]);
        Assert.Equal(1, result.SummarizePrediction(0).Mean);
        Assert.Equal(1, result.SummarizeBaseValue(0).Mean);
        var thirds = Intercepts([1e16, -9_999_999_999_999_998d, 0]);
        Assert.Equal(2.0 / 3, thirds.SummarizePrediction(0).Mean);
    }

    [Fact]
    public void CancelingExtremesLeaveTheSmallDrawInTheMean()
    {
        var result = Intercepts([-double.MaxValue, 3e-18, double.MaxValue]);
        Assert.Equal(1e-18, result.SummarizePrediction(0).Mean, 1e-33);
        var smallest = Intercepts([-double.MaxValue, double.Epsilon, double.MaxValue], [1, 4, 1]);
        Assert.Equal(double.Epsilon, smallest.SummarizePrediction(0).Mean);
    }

    [Fact]
    public void RoundedProductsCancelBeforeTheMeanIsRounded()
    {
        // In fifths, the rounded products for 1 + 2 - 3 leave a residual much larger than the fourth draw.
        var result = Intercepts([1, 2, -3, 5e-40, 0]);
        Assert.Equal(1e-40, result.SummarizePrediction(0).Mean, 1e-55);
    }

    // The large draws cancel in every case, for example 1 + 2 - 3. Two weights of 1 cancel one weight of 2. Those weights
    // sum to eight, so dividing by the sum is exact.
    [Theory]
    [InlineData(new double[] { 1, 2, -3, 5e-40, 0 }, null, 1e-40)]
    [InlineData(new double[] { 1, 2, -3, 5e-40, 7 }, new double[] { 1, 1, 1, 2, 0 }, 2e-40)]
    [InlineData(new double[] { 1e16, 1, -1e16, -1, 5e-40 }, null, 1e-40)]
    [InlineData(new double[] { 2e16, 1, -1e16, -1, 4e-40 }, new double[] { 1, 1, 2, 1, 3 }, 1.5e-40)]
    public void EveryOrderOfTheDrawsKeepsTheSmallMean(double[] values, double[]? weights, double expected)
    {
        ArgumentNullException.ThrowIfNull(values);
        var orders = Orders([.. Enumerable.Range(0, values.Length)]).ToArray();
        Assert.Equal(120, orders.Length);
        var missed = orders.Count(order =>
        {
            var result = Intercepts([.. order.Select(i => values[i])],
                weights is null ? null : [.. order.Select(i => weights[i])]);
            return !(Math.Abs(result.SummarizePrediction(0).Mean - expected) <= 1e-55);
        });
        Assert.Equal(0, missed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MeanAgreesWithIntegerArithmeticAcrossTheRangeOfADouble(bool weighted)
    {
        var random = new Philox(1210);
        for (var trial = 0; trial < 500; trial++)
        {
            // Every value but the last has an opposite with the same weight, so most of the total cancels.
            var pairs = random.NextInt32(1, 20);
            var range = random.NextInt32(1, 1023);
            double Value() => Math.ScaleB(random.NextDouble() - 0.5, random.NextInt32(-range, range + 1));
            var values = new double[2 * pairs + 1];
            var weights = new double[values.Length];
            for (var i = 0; i < pairs; i++)
            {
                values[2 * i] = Value();
                values[2 * i + 1] = -values[2 * i];
                weights[2 * i] = weights[2 * i + 1] = weighted ? Math.ScaleB(1 + random.NextDouble(), random.NextInt32(-40, 1)) : 1;
            }

            values[^1] = Value();
            weights[^1] = 1;
            var order = Enumerable.Range(0, values.Length).ToArray();
            random.Shuffle(order);
            var result = Intercepts([.. order.Select(i => values[i])], [.. order.Select(i => weights[i])]);

            // Every double is an integer times 2^-1074. The error bound is 4 parts in 2^53, or one step near zero.
            var total = BigInteger.Zero;
            var weight = BigInteger.Zero;
            for (var i = 0; i < values.Length; i++)
            {
                weight += Integer(result.Weights[0, i]);
                total += Integer(result.Weights[0, i]) * Integer(result.Predictions[0, i, 0]);
            }

            var error = BigInteger.Abs(Integer(result.SummarizePrediction(0).Mean) * weight - total);
            Assert.True(error <= (BigInteger.Abs(total) >> 51) + weight, $"Trial {trial} differs from the exact mean.");
        }

        static BigInteger Integer(double value)
        {
            var bits = BitConverter.DoubleToInt64Bits(value);
            var exponent = (int)(bits >> 52) & 0x7FF;
            var fraction = bits & ((1L << 52) - 1);
            var magnitude = exponent == 0 ? fraction : (BigInteger)(fraction | (1L << 52)) << (exponent - 1);
            return bits < 0 ? -magnitude : magnitude;
        }
    }

    private static IEnumerable<int[]> Orders(int[] items) => items.Length == 0 ? [[]]
        : items.SelectMany(item => Orders([.. items.Where(other => other != item)]), (item, rest) => (int[])[item, .. rest]);

    [Fact]
    public void MeanStaysWithinTheSupportAtBothEndsOfTheDoubleRange()
    {
        Assert.Equal(double.Epsilon, Intercepts([0, 2 * double.Epsilon]).SummarizePrediction(0).Mean);
        var large = Intercepts([double.MaxValue, Math.BitDecrement(double.MaxValue), double.MaxValue]);
        Assert.InRange(large.SummarizePrediction(0).Mean, Math.BitDecrement(double.MaxValue), double.MaxValue);
    }

    [Fact]
    public void UpperProbabilityRoundedToOneIncludesTheLastPositiveWeight()
    {
        var tail = Math.ScaleB(1, -53);
        var result = Intercepts([2, 1, 0, 3], [tail, 0.5 - tail, 0.5, 0]);
        var summary = result.SummarizePrediction(0, Math.BitDecrement(1));
        Assert.Equal(0, summary.Lower);
        Assert.Equal(2, summary.Upper);
        Assert.Equal(0.5, summary.ProbabilityPositive);
    }

    [Fact]
    public void OnlyAnOriginallyZeroWeightCanExcuseAMissingCoefficient()
    {
        Assert.Throws<ArgumentException>("coefficients",
            () => Intercepts([1, double.NaN], [double.MaxValue, double.Epsilon]));
        var result = Intercepts([1, double.NaN], [double.MaxValue, 0]);
        Assert.True(double.IsNaN(result.Predictions[0, 1, 0]));
        Assert.Equal(1, result.SummarizePrediction(0).Mean);
    }
}
