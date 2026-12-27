// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Engineering.Tests;

public class GaussianExamplesTests
{
    [Fact]
    public void ObservingTheFirstCoordinateUpdatesBothCoordinates()
    {
        // A gain of [4/5, 1/5] multiplies a residual of 5.
        var pair = GaussianExamples.TwoCoordinates();
        Assert.Equal(4, pair.Mean[0], 1e-12);
        Assert.Equal(1, pair.Mean[1], 1e-12);
        Assert.Equal(0.8, pair.Covariance[0], 1e-12);
        Assert.Equal(0.2, pair.Covariance[1], 1e-12);
        Assert.Equal(0.2, pair.Covariance[2], 1e-12);
        Assert.Equal(1.8, pair.Covariance[3], 1e-12);
        Assert.Equal(-4.223657489421723, pair.LogDensity, 1e-12);
    }

    [Fact]
    public void TheThreeMonthTotalIncludesTheSharedForecastErrors()
    {
        // The hand calculation in docs/forecasting-plan.md uses units of one-step variance.
        var result = GaussianExamples.ChangingLevel();
        Assert.Equal(new double[] { 10, 11, 11, 12 }, result.Levels);
        Assert.Equal(8, result.SquaredError);
        Assert.Equal(new double[] { 1, 1.25, 1.5 }, result.Variances);
        Assert.Equal(3.75, result.Variances.Sum());
        Assert.Equal(7.25, result.TotalVariance);
    }

    [Fact]
    public void EqualModelPriorsGiveTheRatioOfTheTwoPredictiveDensities()
    {
        Assert.Equal(0.5641803271417954, GaussianExamples.FirstModelProbability(), 1e-12);
    }

    [Fact]
    public void BatchConditioningAgreesWithSequentialSensorPlacementIncludingTies()
    {
        // Sequential rank-one trace reductions, rounded to five decimal places. See the plan for the recurrence.
        int[][] cells = [[25], [9, 13, 37, 41], [34, 40], [37], [12], [32], [16], [27]];
        double[] means = [65.22311, 63.64602, 60.87079, 59.60091, 58.05884, 58.71804, 59.60309, 59.76689];
        var choices = GaussianExamples.SensorChoices().ToArray();
        Assert.Equal(cells.Length, choices.Length);
        for (var i = 0; i < choices.Length; i++)
        {
            Assert.Equal(cells[i], choices[i].Cells);
            Assert.Equal(means[i], choices[i].MeanVariance, 5e-6);
        }
    }
}
