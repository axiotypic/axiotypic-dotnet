// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

// The counts of each category give the estimates, errors and deviance of these models without a fit.
public sealed class ManyCoefficientFitTests
{
    private const double Tolerance = 1e-11;

    [Fact]
    public void LogisticFitOfManyCategoriesMatchesTheirRates()
    {
        const int categories = 60;
        var category = new List<int>();
        var outcomes = new List<int>();
        var events = new int[categories];
        var trials = new int[categories];
        for (var k = 0; k < categories; k++)
        {
            trials[k] = 20 + 7 * k % 41;
            events[k] = 1 + 11 * k % (trials[k] - 1);
            category.AddRange(Enumerable.Repeat(k, trials[k]));
            outcomes.AddRange(Enumerable.Range(0, trials[k]).Select(i => i < events[k] ? 1 : 0));
        }

        var design = new DesignMatrixBuilder().Intercept()
            .Categorical("category", category.ToArray(), Enumerable.Range(0, categories).ToArray()).Build();
        var fit = GeneralizedLinearModel.FitBinomial(
            new RegressionSpec(design, Response.Bernoulli(outcomes.ToArray()), Link.Logit)).GetFitOrThrow();
        Assert.Equal(categories, fit.Rank);
        var deviance = 0.0;
        for (var k = 0; k < categories; k++)
        {
            var (yes, no) = ((double)events[k], (double)(trials[k] - events[k]));
            deviance -= 2 * (yes * Math.Log(yes / trials[k]) + no * Math.Log(no / trials[k]));
            var variance = 1 / yes + 1 / no;
            var expected = Math.Log(yes / no);
            if (k > 0)
            {
                variance += 1.0 / events[0] + 1.0 / (trials[0] - events[0]);
                expected -= Math.Log((double)events[0] / (trials[0] - events[0]));
            }

            Assert.Equal(expected, fit.Coefficients[k], Tolerance);
            Assert.Equal(1, fit.GetCoefficientTest(k).StandardError / Math.Sqrt(variance), Tolerance);
        }

        Assert.Equal(1, fit.Deviance / deviance, Tolerance);
    }

    [Fact]
    public void PoissonFitOfTwoCrossedPredictorsMatchesTheirTotals()
    {
        const int regions = 40;
        const int years = 12;
        var region = new int[regions * years];
        var year = new int[regions * years];
        var counts = new int[regions * years];
        var regionTotals = new double[regions];
        var yearTotals = new double[years];
        for (var i = 0; i < counts.Length; i++)
        {
            region[i] = i / years;
            year[i] = i % years;
            counts[i] = 37 * i % 23 * (1 + region[i] % 5) + year[i];
            regionTotals[region[i]] += counts[i];
            yearTotals[year[i]] += counts[i];
        }

        var total = regionTotals.Sum();
        var design = new DesignMatrixBuilder().Intercept()
            .Categorical("region", region, Enumerable.Range(0, regions).ToArray())
            .Categorical("year", year, Enumerable.Range(0, years).ToArray()).Build();
        var fit = GeneralizedLinearModel.FitPoisson(
            new RegressionSpec(design, Response.Poisson(counts), Link.Log)).GetFitOrThrow();
        Assert.Equal(regions + years - 1, fit.Rank);
        Check(0, Math.Log(regionTotals[0] * yearTotals[0] / total), 1 / regionTotals[0] + 1 / yearTotals[0] - 1 / total);
        for (var k = 1; k < regions; k++)
        {
            Check(k, Math.Log(regionTotals[k] / regionTotals[0]), 1 / regionTotals[k] + 1 / regionTotals[0]);
        }

        for (var k = 1; k < years; k++)
        {
            Check(regions + k - 1, Math.Log(yearTotals[k] / yearTotals[0]), 1 / yearTotals[k] + 1 / yearTotals[0]);
        }

        for (var i = 0; i < counts.Length; i++)
        {
            Assert.Equal(1, fit.FittedValues[i] / (regionTotals[region[i]] * yearTotals[year[i]] / total), Tolerance);
        }

        void Check(int index, double coefficient, double variance)
        {
            Assert.Equal(coefficient, fit.Coefficients[index], Tolerance);
            Assert.Equal(1, fit.GetCoefficientTest(index).StandardError / Math.Sqrt(variance), Tolerance);
        }
    }
}
