// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics;

public sealed class EmpiricalDistributionTests
{
    [Fact]
    public void Ties_MakeOneLargerStep()
    {
        int[] sample = [3, 1, 2, 3, 3];
        var distribution = EmpiricalDistribution.Create(sample);
        Assert.Equal([1.0, 2.0, 3.0], distribution.Points);
        Assert.Equal([0.2, 0.4, 1.0], distribution.Probabilities);
        Assert.Equal([3, 1, 2, 3, 3], sample);
    }

    [Theory]
    [InlineData(double.NegativeInfinity, 0.0)]
    [InlineData(0.999, 0.0)]
    [InlineData(1.0, 0.2)]
    [InlineData(1.999, 0.2)]
    [InlineData(2.0, 0.4)]
    [InlineData(2.5, 0.4)]
    [InlineData(3.0, 1.0)]
    [InlineData(double.PositiveInfinity, 1.0)]
    [InlineData(double.NaN, double.NaN)]
    public void CumulativeProbability_IsAStepFunctionThatIncludesEachPoint(double x, double expected)
    {
        var distribution = EmpiricalDistribution.Create([3.0, 1.0, 2.0, 3.0, 3.0]);
        Assert.Equal(expected, distribution.CumulativeProbability(x));
    }

    [Fact]
    public void Weights_AddUpOverTies()
    {
        // The weights add up to 8. The one at 1 is 1, and those at 2 are 1 + 3. Without weights the shares would differ.
        var distribution = EmpiricalDistribution.Create([2.0, 1.0, 2.0, 5.0], [1.0, 1.0, 3.0, 3.0]);
        Assert.Equal([1.0, 2.0, 5.0], distribution.Points);
        Assert.Equal([0.125, 0.625, 1.0], distribution.Probabilities);
    }

    [Fact]
    public void AWholeNumberWeight_CountsAValueThatManyTimes()
    {
        var weighted = EmpiricalDistribution.Create([4, 7, 9], [2.0, 1.0, 4.0]);
        var repeated = EmpiricalDistribution.Create([9, 4, 9, 7, 9, 4, 9]);
        Assert.Equal(repeated.Points, weighted.Points);
        Assert.Equal(repeated.Probabilities, weighted.Probabilities);
    }

    [Fact]
    public void AWeightOfZero_MakesNoPoint()
    {
        var distribution = EmpiricalDistribution.Create([1.0, 2.0, 3.0], [1.0, 3.0, 0.0]);
        Assert.Equal([1.0, 2.0], distribution.Points);
        Assert.Equal([0.25, 1.0], distribution.Probabilities);
    }

    [Fact]
    public void OneValue_HasTheWholeShare()
    {
        foreach (var distribution in new[]
        {
            EmpiricalDistribution.Create([7]),
            EmpiricalDistribution.Create([7], [0.3]),
        })
        {
            Assert.Equal([7.0], distribution.Points);
            Assert.Equal([1.0], distribution.Probabilities);
        }
    }

    [Theory]
    [InlineData(double.MaxValue)]
    [InlineData(double.Epsilon)]
    public void WeightsOfAnySize_GiveTheSameShares(double weight)
    {
        // The sum of the largest weights is too large for a double.
        var distribution = EmpiricalDistribution.Create([1.0, 2.0, 3.0, 4.0], [weight, weight, weight, weight]);
        Assert.Equal([0.25, 0.5, 0.75, 1.0], distribution.Probabilities);
    }

    [Fact]
    public void TinyWeights_CanAddUpToARepresentableShare()
    {
        // Each small weight accounts for less than half a step at zero. Together they account for about 3/4 of a step.
        var distribution = EmpiricalDistribution.Create([1, 1, 1, 2], [double.Epsilon, double.Epsilon, double.Epsilon, 4]);
        Assert.Equal(double.Epsilon, distribution.CumulativeProbability(1));
    }

    [Fact]
    public void UnevenWeights_NeverLowerTheShare()
    {
        var random = new Philox(688);
        var sample = Enumerable.Range(0, 2_000).Select(i => (double)i).ToArray();
        var weights = sample.Select(_ => Math.Pow(10.0, (40.0 * random.NextDouble()) - 20.0)).ToArray();
        var shares = EmpiricalDistribution.Create(sample, weights).Probabilities.ToArray();
        Assert.Equal(sample.Length, shares.Length);
        Assert.Equal(shares.Order(), shares);
        Assert.InRange(shares[0], 0.0, 1.0);
        Assert.Equal(1.0, shares[^1]);
    }

    [Fact]
    public void Infinities_ArePoints()
    {
        var distribution = EmpiricalDistribution.Create(
            [double.PositiveInfinity, 0.0, double.NegativeInfinity, double.PositiveInfinity]);
        Assert.Equal([double.NegativeInfinity, 0.0, double.PositiveInfinity], distribution.Points);
        Assert.Equal([0.25, 0.5, 1.0], distribution.Probabilities);
        Assert.Equal(0.5, distribution.CumulativeProbability(double.MaxValue));
    }

    [Fact]
    public void BothZeros_AreOnePositivePoint()
    {
        double[][] samples = [[-0.0, 0.0], [0.0, -0.0]];
        foreach (var sample in samples)
        {
            var point = Assert.Single(EmpiricalDistribution.Create(sample).Points.ToArray());
            Assert.False(double.IsNegative(point));
        }
    }

    [Fact]
    public void SeriesAndTensors_GiveTheSameResult()
    {
        double[] weights = [1, 2, 3];
        var series = EmpiricalDistribution.Create(Series.Create<NaInt<int>>([5, 1, 5]), Series.Create(weights));
        Assert.Equal([1.0, 5.0], series.Points);
        Assert.Equal([2.0 / 6.0, 1.0], series.Probabilities);
        Assert.Equal([1.0 / 3.0, 1.0], EmpiricalDistribution.Create(Series.Create([5, 1, 5])).Probabilities);

        // Every second value: 5, 1, 5 with weights 1, 2, 3.
        var values = new ReadOnlyTensorSpan<int>([5, 0, 1, 0, 5], [3], [2]);
        var steps = new ReadOnlyTensorSpan<double>([1, 9, 2, 9, 3], [3], [2]);
        Assert.Equal(series.Points, EmpiricalDistribution.Create(values).Points);
        Assert.Equal(series.Probabilities, EmpiricalDistribution.Create(values, steps).Probabilities);
    }

    [Fact]
    public void InvalidInput_IsRejected()
    {
        double[] sample = [1, 2];
        Assert.Throws<EmptySequenceException>(() => EmpiricalDistribution.Create(Array.Empty<double>()));
        Assert.Throws<EmptySequenceException>(() => EmpiricalDistribution.Create(Array.Empty<double>(), []));
        Assert.Throws<ArgumentNullException>(() => EmpiricalDistribution.Create((IReadOnlySeries<double>)null!));
        Assert.Throws<ArgumentNullException>(() => EmpiricalDistribution.Create(Series.Create(sample), null!));
        Assert.Throws<NumericsArgumentException>(() => EmpiricalDistribution.Create([1.0, double.NaN]));
        Assert.Throws<NumericsArgumentException>(() => EmpiricalDistribution.Create([1.0, double.NaN], [1.0, 0.0]));
        Assert.Throws<NumericsArgumentException>(
            () => EmpiricalDistribution.Create(Series.Create<NaInt<int>>([1, NaInt<int>.Na])));

        double[][] invalid = [[1], [1, 2, 3], [0, 0], [1, -1], [1, double.NaN], [1, double.PositiveInfinity]];
        foreach (var weights in invalid)
        {
            var exception = Assert.Throws<NumericsArgumentException>(() => EmpiricalDistribution.Create(sample, weights));
            Assert.Equal("weights", exception.ParamName);
        }
    }
}
