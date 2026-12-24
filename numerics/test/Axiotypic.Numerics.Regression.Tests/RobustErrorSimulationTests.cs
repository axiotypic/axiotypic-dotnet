// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Regression;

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

        Assert.True(shares[0] < 0.88, $"The usual intervals held {shares[0]:P1}.");
        Assert.InRange(shares[1], 0.92, 0.97);
    }

    [Fact]
    public void SharedErrorsNeedGroupsAndFewGroupsAreNotEnough()
    {
        var many = Groups(40);
        var few = Groups(6);

        // Ten rows with a correlation of 0.5 make the usual variance about 5.5 times too small.
        Assert.True(many[0] < 0.70, $"The usual intervals held {many[0]:P1}.");
        Assert.InRange(many[1], 0.92, 0.96);
        Assert.True(few[1] < many[1], $"Six groups held {few[1]:P1}, and 40 held {many[1]:P1}.");
        Assert.True(few[1] > few[0] + 0.1, $"Six groups held {few[1]:P1}, and the usual intervals {few[0]:P1}.");

        static double[] Groups(int count) => CoverageSimulation.Run(Cases, 2, random =>
        {
            const int Size = 10;
            var keys = new int[count * Size];
            var driver = new double[keys.Length];
            var errors = new double[keys.Length];
            for (var group = 0; group < count; group++)
            {
                var (x, shared) = (CoverageSimulation.Normal(random), CoverageSimulation.Normal(random));
                for (var i = group * Size; i < (group + 1) * Size; i++)
                {
                    (keys[i], driver[i], errors[i]) = (group, x, shared + CoverageSimulation.Normal(random));
                }
            }

            var fit = CoverageSimulation.FitLine(driver, errors);
            return [fit.GetCoefficientTest(1).GetConfidenceInterval(),
                fit.WithErrors(ErrorMethod.Groups(Series.Create(keys))).GetCoefficientTest(1).GetConfidenceInterval()];
        });
    }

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
