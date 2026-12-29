// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Bayesian;

public sealed class SummaryMeanTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private const int Draws = 20_000;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ADrawWithTinyMassStillContributesToTheSpread(bool first)
    {
        // For a zero and a one the variance is p(1 - p). Here 1 - p rounds to one.
        var p = Math.ScaleB(1, -80);
        var summary = first ? Variable([1, 0], [p, 1]).Summary(0, 0.9, Token) : Variable([0, 1], [1, p]).Summary(0, 0.9, Token);
        Assert.Equal(p, summary.Mean);
        Assert.Equal(Math.ScaleB(1, -40), summary.StandardDeviation);
    }

    [Theory]
    [InlineData(-900)]
    [InlineData(0)]
    [InlineData(1000)]
    public void ARemoteDrawWithTinyMassCannotDistortTheSpread(int exponent)
    {
        // The remote draw contributes less than 2^-90 of the variance of the adjacent pair.
        var a = Math.ScaleB(1, exponent);
        var b = Math.BitIncrement(a);
        var summary = Variable([a, b, 3 * a], [0.5, 0.5, Math.ScaleB(1, -200)]).Summary(0, 0.9, Token);
        Assert.Equal((b - a) / 2, summary.StandardDeviation);
    }

    [Theory]
    [InlineData(-900)]
    [InlineData(0)]
    [InlineData(1000)]
    public void AdjacentDrawsHaveHalfAStepOfWeightedSpread(int exponent)
    {
        var a = Math.ScaleB(1, exponent);
        var b = Math.BitIncrement(a);
        Assert.Equal((b - a) / 2, Variable([a, b], [0.5, 0.5]).Summary(0, 0.9, Token).StandardDeviation);
    }

    // The draws are whole multiples of the spacing between doubles at the offset, and the weights are whole numbers over
    // their sum. The exact mean therefore comes from integers. The nearest double is within half a step of it. The other
    // half allows for the rounding of the correction.
    [Theory]
    [InlineData(1e8, false)]
    [InlineData(1e8, true)]
    [InlineData(1e12, false)]
    [InlineData(1e12, true)]
    [InlineData(1e13, false)]
    [InlineData(1e13, true)]
    public void TheMeanOfDrawsFarFromZeroKeepsItsDigits(double offset, bool weighted)
    {
        var random = new Philox(53);
        var step = Math.BitIncrement(offset) - offset;
        var values = new double[Draws];
        var counts = new long[Draws];
        long total = 0;
        long sum = 0;
        for (var i = 0; i < Draws; i++)
        {
            // The draws drift upward, so a running average must keep moving. Its steps soon round to zero.
            var steps = (i / 200) + random.NextInt64(100);
            values[i] = offset + (steps * step);
            counts[i] = weighted ? random.NextInt64(10) : 1;
            total += counts[i];
            sum += counts[i] * steps;
        }

        var weights = weighted ? Array.ConvertAll(counts, c => (double)c / total) : null;
        var mean = Variable(values, weights).Summary(0, 0.9, Token).Mean;

        // Subtracting the offset is exact.
        var error = mean - offset - ((double)sum / total * step);
        Assert.True(Math.Abs(error) <= step, $"The mean is wrong by {error / step:F2} steps of {step}.");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheMeanOfEqualDrawsIsTheirValue(bool weighted)
    {
        foreach (var value in new[] { 0.1, -1e13 / 3, 1e-310, double.MaxValue })
        {
            var weights = weighted ? Enumerable.Repeat(1.0 / 7, 7).ToArray() : null;
            Assert.Equal(value, Variable(Enumerable.Repeat(value, 7).ToArray(), weights).Summary(0, 0.9, Token).Mean);
        }
    }

    // The deviations from the mean are too large for a double here, although the mean is not.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AMeanWhoseDeviationsOverflowIsStillFinite(bool weighted)
    {
        double[] values = [double.MaxValue, double.MaxValue, double.MaxValue, -double.MaxValue];
        var mean = Variable(values, weighted ? [0.25, 0.25, 0.25, 0.25] : null).Summary(0, 0.9, Token).Mean;
        Assert.Equal(0.5, mean / double.MaxValue, 12);
    }

    // The deviations of these draws round, but their sum does not. A correction would only add error. The squares of the
    // largest and smallest draws do not fit in a double.
    [Theory]
    [InlineData(0, false)]
    [InlineData(0, true)]
    [InlineData(600, false)]
    [InlineData(600, true)]
    [InlineData(-600, false)]
    [InlineData(-600, true)]
    [InlineData(700, false)]
    [InlineData(700, true)]
    [InlineData(-700, false)]
    [InlineData(-700, true)]
    public void AMeanSmallerThanTheSpreadIsNotCorrected(int exponent, bool weighted)
    {
        var large = Math.ScaleB(1, exponent);
        var small = Math.ScaleB(1, exponent - 60);
        double[] values = [large, -large, small, 0];
        var mean = Variable(values, weighted ? [0.25, 0.25, 0.25, 0.25] : null).Summary(0, 0.9, Token).Mean;
        Assert.Equal(0.25, mean / small, 12);
    }

    // Each deviation times its weight is less than the smallest double.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheCorrectionOfTinyDrawsKeepsItsDigits(bool weighted)
    {
        var values = new double[1024];
        values.AsSpan(256).Fill(1024 * double.Epsilon);
        var weights = weighted ? Enumerable.Repeat(1.0 / 1024, 1024).ToArray() : null;
        Assert.Equal(768 * double.Epsilon, Variable(values, weights).Summary(0, 0.9, Token).Mean);
    }

    // The large draws cancel exactly. Their deviations do not, because subtracting the mean from them changes nothing.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LargeDrawsThatCancelLeaveTheMeanExact(bool weighted)
    {
        var mean = Variable([1e16, -1e16, 1, 1], weighted ? [0.25, 0.25, 0.25, 0.25] : null).Summary(0, 0.9, Token).Mean;
        Assert.Equal(0.5, mean);
    }

    // The draws in the second case are normal, but a deviation times its weight is still less than the smallest double.
    [Theory]
    [InlineData(0, false)]
    [InlineData(0, true)]
    [InlineData(1, false)]
    [InlineData(1, true)]
    public void TinyDeviationsDoNotMoveAnExactMean(int smallestNormals, bool weighted)
    {
        var origin = smallestNormals * Math.ScaleB(1, -1022);
        var values = new double[1024];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = origin + (i % 4 == 3 ? 1024 * double.Epsilon : 0);
        }

        var weights = weighted ? Enumerable.Repeat(1.0 / 1024, 1024).ToArray() : null;
        Assert.Equal(origin + (256 * double.Epsilon), Variable(values, weights).Summary(0, 0.9, Token).Mean);
    }

    // The draws are whole numbers times a power of two, and the weights are whole numbers over a power of two. The exact
    // mean is therefore a fraction of whole numbers. The scales reach from the smallest double to the largest.
    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void TheMeanMatchesExactFractionsAtEveryScale(bool weighted, bool centeredOnZero)
    {
        const int smallest = -1074;
        const int count = 1024;
        const int total = 8 * count;
        var random = new Philox(54);
        foreach (var bits in new[] { 4, 10, 53 })
        {
            // Without the center on zero, the whole numbers lie in the upper half of their range.
            var half = 1L << (bits - 1);
            var wholes = new long[count];
            var counts = new long[count];
            for (var i = 0; i < count; i++)
            {
                wholes[i] = half + random.NextInt64(half);
                wholes[i] = centeredOnZero && random.NextInt64(2) == 0 ? -wholes[i] : wholes[i];
                counts[i] = !weighted ? 8 : i < count - 1 ? random.NextInt64(16) : total - counts.Sum();
            }

            Assert.True(counts[^1] > 0);
            var weights = weighted ? Array.ConvertAll(counts, c => (double)c / total) : null;
            var sum = wholes.Zip(counts, (w, c) => (BigInteger)w * c).Aggregate(BigInteger.Add);
            var unscaled = MeanAt(0);
            for (var exponent = smallest; exponent <= 1024 - bits; exponent += exponent == 1024 - bits ? 1
                : Math.Min(13, 1024 - bits - exponent))
            {
                var mean = MeanAt(exponent);

                // Scaling by a power of two must not change a digit, unless the plain sum overflows or the correction
                // comes close to the smallest double.
                if (exponent > -900 && (weighted || bits + exponent + 10 < 1024))
                {
                    Assert.Equal(Math.ScaleB(unscaled, exponent), mean);
                }

                // Compare in units of the smallest double, times the total. The corrected mean of draws with equal
                // weights is within a step between doubles. For the others, each of the additions can round in the same
                // direction, by half a unit in the last place of a sum no larger than the largest draw.
                var error = BigInteger.Abs((Units(mean) * total) - (sum << (exponent - smallest)));
                var allowed = Units(Math.BitIncrement(Math.Abs(mean))) - Units(Math.Abs(mean));
                if (weighted || centeredOnZero)
                {
                    allowed += (BigInteger.One << (bits + exponent - smallest)) * count >> 53;
                }

                Assert.True(error <= allowed * total, $"{bits} bits, exponent {exponent}: got {mean:R}.");
            }

            double MeanAt(int exponent)
            {
                return Variable(Array.ConvertAll(wholes, w => Math.ScaleB(w, exponent)), weights).Summary().Mean;
            }
        }
    }

    // Every finite double is a whole number of the smallest one.
    private static BigInteger Units(double value)
    {
        var exponent = Math.Max(Math.ILogB(value), -1022) - 52;
        return value == 0 ? 0 : (BigInteger)Math.ScaleB(value, -exponent) << (exponent + 1074);
    }

    [Fact]
    public void ADrawWithNoWeightDoesNotAffectTheMean()
    {
        // An excluded draw has no value, and its weight is zero.
        Assert.Equal(2, Variable([1, double.NaN, 3], [0.5, 0, 0.5]).Summary(0, 0.9, Token).Mean);
        Assert.Equal(double.NaN, Variable([1, double.NaN, 3], null).Summary(0, 0.9, Token).Mean);
    }

    private static VariableDraws Variable(double[] values, double[]? weights)
    {
        var variable = new VariableDraws(1, values.Length, "x", 1, null, null, derived: false);
        for (var i = 0; i < values.Length; i++)
        {
            if (double.IsNaN(values[i]))
            {
                variable.MarkExcluded(0, i);
            }
            else
            {
                variable.Store(0, i, values.AsSpan(i, 1), ParameterTransform.Identity);
            }
        }

        return variable.WithEstimation(weights, RowOrder.Steps);
    }
}
