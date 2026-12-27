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
    public void SeparateMeasurementNoiseSurvivesCancellation()
    {
        var result = GaussianExamples.LargePrior();
        Assert.Equal(0, result.Subtraction);
        Assert.Equal(1, result.Precision, 1e-12);
        Assert.Equal(result.Precision, result.Joseph, 1e-12);
    }

    [Fact]
    public void WhitenedObservationsNeedTheDensityInTheOriginalUnits()
    {
        var pair = GaussianExamples.CorrelatedPair(3, -1);
        var white = GaussianExamples.WhitenedPair();
        Assert.Equal(15.0 / 16, pair.Mean, 1e-12);
        Assert.Equal(11.0 / 16, pair.Variance, 1e-12);
        Assert.Equal(-3.630421427529236, pair.LogDensity, 1e-12);
        Assert.Equal(pair.Mean, white.Mean, 1e-12);
        Assert.Equal(pair.Variance, white.Variance, 1e-12);
        Assert.Equal(0.5 * Math.Log(11), white.LogDensity - pair.LogDensity, 1e-12);
        Assert.Equal(pair.LogDensity, white.LogDensity + white.LogJacobian, 1e-12);

        var centered = GaussianExamples.CorrelatedPair(2, 0);
        Assert.Equal(1, centered.Mean, 1e-12);
        Assert.Equal(pair.Variance, centered.Variance);
        // Dropping the off-diagonal would give independent precisions 1/4 and 1/3.
        var independentVariance = 1 / (1 + 1.0 / 4 + 1.0 / 3);
        Assert.True(Math.Abs(pair.Variance - independentVariance) > 0.05);
    }

    [Fact]
    public void AnExactReadingOfIdenticalCoordinatesLeavesNoSecondInnovation()
    {
        // Both coordinates equal a single N(0, 1) variable. Conditioning on its value removes the common factor.
        double[] prior = [1, 1, 1, 1];
        double[] cross = [prior[0], prior[2]];
        var gain = cross.Select(value => value / prior[0]).ToArray();
        var mean = gain.Select(value => 3 * value).ToArray();
        var covariance = prior.Select((value, i) => value - gain[i / 2] * cross[i % 2]).ToArray();
        Assert.Equal(new double[] { 3, 3 }, mean);
        Assert.Equal(new double[] { 0, 0, 0, 0 }, covariance);
        Assert.False(covariance[0] > 0);
    }

    [Fact]
    public void PositiveMarginalVariancesCanHideAnInvalidJointCovariance()
    {
        // P = I, C = [0.8, 0.8]ᵀ and S = 1. Contrast the diagonal with the variance of the sum.
        double[] cross = [0.8, 0.8];
        var diagonal = cross.Select(value => 1 - value * value).ToArray();
        Assert.All(diagonal, value => Assert.Equal(0.36, value, 1e-12));
        Assert.Equal(-0.56, diagonal.Sum() - 2 * cross[0] * cross[1], 1e-12);
    }

    [Theory]
    [InlineData(10.1, 6.117023, 0.05926102)]
    [InlineData(15, 7.437081, 1.410466)]
    public void PredictionsIncludeTheUncertainTrend(double query, double mean, double variance)
    {
        var prediction = GaussianExamples.UncertainTrend(query);
        Assert.Equal(mean, prediction.Mean, 1e-5);
        Assert.Equal(variance, prediction.Variance, 1e-5);
    }

    [Fact]
    public void FourthSiteUsesEuclideanDistancesAndTheKnownMean()
    {
        var prediction = GaussianExamples.FourthSite();
        Assert.Equal(1.862632, prediction.Mean, 1e-6);
        Assert.Equal(1.387985, prediction.Variance, 1e-6);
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

    [Fact]
    public void EveryBatchScoreMatchesAnIndependentSequentialTraceReduction()
    {
        const int Size = 49;
        static double[][] Matrix() => Enumerable.Range(0, Size).Select(_ => new double[Size]).ToArray();

        var spatial = Matrix();
        var posterior = Matrix();
        var prediction = Matrix();
        for (var i = 0; i < Size; i++)
        {
            for (var j = 0; j < Size; j++)
            {
                var row = i / 7 - j / 7;
                var column = i % 7 - j % 7;
                spatial[i][j] = Math.Pow(0.75, Math.Sqrt(row * row + column * column));
                posterior[i][j] = 80 * spatial[i][j];
            }
        }

        var count = 0;
        foreach (var choice in GaussianExamples.SensorChoices())
        {
            Assert.Equal(Size, choice.Scores.Length);
            var trace = 0.0;
            for (var i = 0; i < Size; i++)
            {
                for (var j = 0; j < Size; j++)
                {
                    prediction[i][j] = 0.9 * posterior[i][j] * 0.9 + 20 * spatial[i][j];
                }

                trace += prediction[i][i];
            }

            var scores = new double[Size];
            for (var r = 0; r < Size; r++)
            {
                var squaredNorm = 0.0;
                for (var i = 0; i < Size; i++)
                {
                    squaredNorm += prediction[i][r] * prediction[i][r];
                }

                scores[r] = (trace - squaredNorm / (prediction[r][r] + 10)) / Size;
                Assert.Equal(scores[r], choice.Scores[r], 1e-10);
                count++;
            }

            var best = scores.Min();
            var selected = Array.FindIndex(scores, score => score - best <= 1e-10);
            Assert.Equal(selected + 1, choice.Cells[0]);
            for (var i = 0; i < Size; i++)
            {
                for (var j = 0; j < Size; j++)
                {
                    posterior[i][j] = prediction[i][j]
                        - prediction[i][selected] * prediction[selected][j] / (prediction[selected][selected] + 10);
                }
            }
        }

        Assert.Equal(392, count);
    }
}
