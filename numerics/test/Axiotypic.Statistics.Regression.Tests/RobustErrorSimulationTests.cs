// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Regression;

/// <summary>Counts how often 95% intervals hold the true slope. The bounds were set before the first run.</summary>
[Trait("Tier", "Slow")]
public sealed class RobustErrorSimulationTests
{
    // Four standard errors of a share near 95% are 0.9 points with this many cases.
    private const int Cases = 10_000;

    [Fact]
    public void UnequalVarianceShortensTheUsualIntervalsMoreThanThoseOfHC3()
    {
        // The standard deviation of the errors grows with the square of the driver.
        var shares = CoverageSimulation.Run(Cases, 2, random =>
        {
            var driver = Draw(random, 50);
            var errors = Array.ConvertAll(driver, x => x * x * CoverageSimulation.Normal(random));
            var fit = CoverageSimulation.FitLine(driver, errors);
            return [fit.GetCoefficientTest(1).GetConfidenceInterval(),
                fit.WithErrors(ErrorMethod.UnequalVariance()).GetCoefficientTest(1).GetConfidenceInterval()];
        });

        // Four standard errors of a difference between shares near 90% are 1.7 points.
        Assert.True(shares[1] > shares[0] + 0.017, $"HC3 held {shares[1]:P1}, and the usual intervals {shares[0]:P1}.");
        Assert.InRange(shares[1], 0.92, 0.97);
    }

    [Fact]
    public void SharedErrorsNeedGroupsAndFewGroupsAreNotEnough()
    {
        var many = Groups([.. Enumerable.Repeat(10, 40)]);
        var few = Groups([.. Enumerable.Repeat(10, 6)]);

        // Ten rows with a correlation of 0.5 make the usual variance about 5.5 times too small.
        Assert.True(many[0] < 0.70, $"The usual intervals held {many[0]:P1}.");
        Assert.InRange(many[1], 0.92, 0.96);
        Assert.True(few[1] < many[1], $"Six groups held {few[1]:P1}, and 40 held {many[1]:P1}.");
        Assert.True(few[1] > few[0] + 0.1, $"Six groups held {few[1]:P1}, and the usual intervals {few[0]:P1}.");
    }

    [Fact]
    public void GroupsOfVeryUnequalSizesHoldTheSlopeLessOftenThanEqualOnes()
    {
        // Both have ten groups and 100 rows. In the second, one group has 55 of them.
        var equal = Groups([.. Enumerable.Repeat(10, 10)]);
        var unequal = Groups([55, .. Enumerable.Repeat(5, 9)]);

        // Four standard errors of a difference between shares near 80% are 2.3 points.
        Assert.True(unequal[1] < equal[1] - 0.023, $"Unequal groups held {unequal[1]:P1}, and equal ones {equal[1]:P1}.");
        Assert.True(unequal[1] > unequal[0], $"Groups held {unequal[1]:P1}, and the usual intervals {unequal[0]:P1}.");
    }

    [Fact]
    public void OneGroupWithMostRowsHidesHowFewGroupsSettleTheSlope()
    {
        // There are 40 groups, so tests use 39 degrees of freedom. One group has 400 rows and the others one each.
        var shares = Groups([400, .. Enumerable.Repeat(1, 39)]);

        // Equal groups held 93%. Four standard errors of a difference near 85% are 2 points.
        Assert.True(shares[1] < 0.93 - 0.02, $"Groups held {shares[1]:P1}.");
    }

    // The driver varies only between groups. Two rows of a group have errors with a correlation of 0.5.
    private static double[] Groups(int[] sizes) => CoverageSimulation.Run(Cases, 2, random =>
    {
        var keys = new List<int>();
        var driver = new List<double>();
        var errors = new List<double>();
        for (var group = 0; group < sizes.Length; group++)
        {
            var (x, shared) = (CoverageSimulation.Normal(random), CoverageSimulation.Normal(random));
            for (var i = 0; i < sizes[group]; i++)
            {
                keys.Add(group);
                driver.Add(x);
                errors.Add(shared + CoverageSimulation.Normal(random));
            }
        }

        var fit = CoverageSimulation.FitLine([.. driver], [.. errors]);
        return [fit.GetCoefficientTest(1).GetConfidenceInterval(),
            fit.WithErrors(ErrorMethod.Groups(Series.Create(keys.ToArray()))).GetCoefficientTest(1).GetConfidenceInterval()];
    });

    private static double[] Draw(IRandomSource random, int count)
    {
        var values = new double[count];
        for (var i = 0; i < count; i++)
        {
            values[i] = random.NextDouble();
        }

        return values;
    }
}
