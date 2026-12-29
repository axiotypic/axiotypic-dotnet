// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics;

/// <summary>Checks the bounds behind <see cref="PlannedProportionTest.FindSize(double, double, double, int)"/>.</summary>
public class PairedSumTests
{
    [Fact]
    public void Moments_MatchTheFourOutcomes()
    {
        var sum = new PairedSum(0.2, 0.7, 1.1, -0.4);
        (double Probability, double Value)[] outcomes =
            [(0.8 * 0.3, 0.0), (0.8 * 0.7, 0.4), (0.2 * 0.3, 1.1), (0.2 * 0.7, 1.5)];
        var mean = outcomes.Sum(o => o.Probability * o.Value);

        Assert.Equal(outcomes.Sum(o => o.Probability * Math.Pow(o.Value - mean, 2.0)), sum.Variance, 1e-15);
        Assert.Equal(outcomes.Sum(o => o.Probability * Math.Pow(Math.Abs(o.Value - mean), 3.0)), sum.ThirdMoment, 1e-15);
    }

    [Theory]
    [InlineData(0.5, 0.5, 1.0, 1.0)]
    [InlineData(0.02, 0.1, 1.3, 0.8)]
    [InlineData(0.3, 0.95, 0.9, 1.2)]
    [InlineData(0.0, 0.4, 1.0, 1.0)]
    [InlineData(0.001, 0.002, 4.0, -2.0)]
    public void TailBound_IsAboveTheChance_AndFallsWithTheSize(
        double first, double second, double firstWeight, double secondWeight)
    {
        var sum = new PairedSum(first, second, firstWeight, secondWeight);
        var center = (firstWeight * first) - (secondWeight * second);
        foreach (var margin in new[] { 0.01, 0.05, 0.2, 0.5, 5.0 })
        {
            var previous = double.PositiveInfinity;
            foreach (var size in new[] { 1, 2, 5, 20, 60, 150 })
            {
                var (firstCounts, secondCounts) =
                    (new BinomialDistribution(size, first), new BinomialDistribution(size, second));
                var chance = 0.0;
                for (var i = 0; i <= size; i++)
                {
                    for (var j = 0; j <= size; j++)
                    {
                        // Rounding must not leave out a mean that is exactly at the margin.
                        var mean = ((firstWeight * i) - (secondWeight * j)) / size;
                        chance += mean - center >= margin - 1e-12
                            ? firstCounts.Probability(i) * secondCounts.Probability(j)
                            : 0.0;
                    }
                }

                var bound = sum.GetTailBound(size, margin);
                Assert.True(bound >= chance * (1.0 - 1e-9), $"{bound} is below {chance} for {size} and {margin}.");
                Assert.True(bound <= previous * (1.0 + 1e-9), $"{bound} is above {previous} for {size} and {margin}.");
                previous = bound;
            }
        }
    }

    [Theory]
    [InlineData(0.004, 1.03)]
    [InlineData(0.006, 1.04)]
    [InlineData(0.012, 1.08)]
    public void TailBound_IsCloseToTheChance_InALargeStudy(double margin, double ratio)
    {
        // These chances are about 5e-3, 5e-5 and 5e-15. The margins fall between two possible means.
        const int Size = 200_000;
        const double First = 0.4, Second = 0.6;
        var sum = new PairedSum(First, Second, 1.0, 1.0);
        var (firstCounts, secondCounts) = (new BinomialDistribution(Size, First), new BinomialDistribution(Size, Second));
        var needed = (int)Math.Ceiling((First - Second + margin) * Size);
        var chance = 0.0;
        for (var i = 78_000; i <= 84_000; i++)
        {
            chance += firstCounts.Probability(i) * secondCounts.CumulativeProbability(i - needed);
        }

        var bound = sum.GetTailBound(Size, margin);
        Assert.InRange(bound, chance, ratio * chance);
    }
}
