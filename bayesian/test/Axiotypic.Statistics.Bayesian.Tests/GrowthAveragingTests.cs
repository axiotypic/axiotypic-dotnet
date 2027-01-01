// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Bayesian.Samples;

namespace Axiotypic.Statistics.Bayesian;

public sealed class GrowthAveragingTests
{
    [Theory]
    [InlineData(1, 2.5, 0.5)]
    [InlineData(1, 3.5, 0.5)]
    [InlineData(2, 2.5, 0.7281273)]
    [InlineData(2, 3.5, 0.5579436)]
    public void ProbabilitiesAndForecastsMatchIndependentIntegration(int batches, double lowerCap, double reference)
    {
        var (probability, mean) = Integrate(batches, lowerCap);
        Assert.Equal(reference, probability, 0.000002);
        var result = ModelAverage.Predict([Growth.Linear(batches), Growth.Capped(batches, lowerCap)], 65536, 82303,
            cancellationToken: TestContext.Current.CancellationToken);
        var capped = result.Evidence["capped"];
        Assert.Equal(batches, capped.Batches.Count);
        var estimate = result.Probabilities!["capped"];
        Assert.Equal(probability, estimate, 0.01);
        Assert.Equal(capped.ProbabilityAgainst(result.Evidence["linear"], 0.5)!.Value, estimate, 1e-12);

        var paths = result.Predictions!;
        Assert.Equal(estimate, (double)paths.Models.Count(id => id == "capped") / paths.Draws, 1.0 / paths.Draws);
        var week5 = paths["height"].Draws(0);
        var week6 = paths["height"].Draws(1);
        Assert.Equal(mean, week6.Average(), 0.04);
        var potential = paths["potential"].Draws(0);
        var later = paths["potential"].Draws(1);
        for (var i = 0; i < paths.Draws; i++)
        {
            Assert.Equal(6 * potential[i], 5 * later[i], 1e-12);
            if (paths.Models[i] == "linear")
            {
                Assert.Equal(potential[i], week5[i]);
                Assert.Equal(later[i], week6[i]);
            }
            else
            {
                Assert.InRange(week6[i], lowerCap, lowerCap + 2);
                Assert.Equal(Math.Min(potential[i], week6[i]), week5[i]);
            }
        }
    }

    // Midpoints in the two independent uniform priors have equal mass. The normal constants
    // cancel across models. Accumulate the predictive moment before normalizing the mixture.
    private static (double Probability, double Mean) Integrate(int batches, double lowerCap)
    {
        const int n = 512;
        var linear = 0.0;
        var capped = 0.0;
        var moment = 0.0;
        for (var i = 0; i < n; i++)
        {
            var rate = 0.75 + 0.5 * (i + 0.5) / n;
            var weight = Likelihood(rate, double.PositiveInfinity);
            linear += weight;
            moment += weight * 6 * rate;
            for (var j = 0; j < n; j++)
            {
                var cap = lowerCap + 2 * (j + 0.5) / n;
                weight = Likelihood(rate, cap) / n;
                capped += weight;
                moment += weight * Math.Min(6 * rate, cap);
            }
        }

        return (capped / (linear + capped), moment / (linear + capped));

        double Likelihood(double rate, double cap)
        {
            ReadOnlySpan<double> observed = [1, 2, 3, 3.2];
            var sum = 0.0;
            for (var t = 1; t <= 2 * batches; t++)
            {
                var residual = (observed[t - 1] - Math.Min(t * rate, cap)) / 0.35;
                sum += residual * residual;
            }

            return Math.Exp(-0.5 * sum);
        }
    }
}
