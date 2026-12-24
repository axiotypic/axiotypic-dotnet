// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

public sealed class SummaryMeanTests
{
    private const int Draws = 20_000;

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
        var mean = Variable(values, weights).Summary().Mean;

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
            Assert.Equal(value, Variable(Enumerable.Repeat(value, 7).ToArray(), weights).Summary().Mean);
        }
    }

    // The deviations from the mean are too large for a double here, although the mean is not.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AMeanWhoseDeviationsOverflowIsStillFinite(bool weighted)
    {
        double[] values = [double.MaxValue, double.MaxValue, double.MaxValue, -double.MaxValue];
        var mean = Variable(values, weighted ? [0.25, 0.25, 0.25, 0.25] : null).Summary().Mean;
        Assert.Equal(0.5, mean / double.MaxValue, 12);
    }

    // The deviations of these draws round, but their sum does not. A correction would only add error. The squares of the
    // largest and smallest draws do not fit in a double.
    [Theory]
    [InlineData(0, false)]
    [InlineData(0, true)]
    [InlineData(700, false)]
    [InlineData(700, true)]
    [InlineData(-700, false)]
    [InlineData(-700, true)]
    public void AMeanSmallerThanTheSpreadIsNotCorrected(int exponent, bool weighted)
    {
        var large = Math.ScaleB(1, exponent);
        var small = Math.ScaleB(1, exponent - 60);
        double[] values = [large, -large, small, 0];
        var mean = Variable(values, weighted ? [0.25, 0.25, 0.25, 0.25] : null).Summary().Mean;
        Assert.Equal(0.25, mean / small, 12);
    }

    [Fact]
    public void ADrawWithNoWeightDoesNotAffectTheMean()
    {
        // An excluded draw has no value, and its weight is zero.
        Assert.Equal(2, Variable([1, double.NaN, 3], [0.5, 0, 0.5]).Summary().Mean);
        Assert.Equal(double.NaN, Variable([1, double.NaN, 3], null).Summary().Mean);
    }

    private static PosteriorVariable Variable(double[] values, double[]? weights)
    {
        var variable = new PosteriorVariable(1, values.Length, "x", 1, null, null, derived: false);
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

        return variable.WithEstimation(weights, particleRows: false);
    }
}
