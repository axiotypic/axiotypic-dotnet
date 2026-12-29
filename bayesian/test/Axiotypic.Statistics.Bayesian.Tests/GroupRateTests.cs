// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.Integration;
using Axiotypic.Statistics.Bayesian.Samples;

namespace Axiotypic.Statistics.Bayesian;

public sealed class GroupRateTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void OnlyTheNewGroupIntervalIncludesBetweenGroupVariation(double spread)
    {
        var model = new Model();
        model.Deterministic("average", 1);
        model.Deterministic("spread", spread);
        var deviation = model.Parameter("deviation", new Normal(0, 1));
        model.Deterministic("rate", Functions.Logistic(1 + (spread * deviation)));
        var draws = model.SamplePrior(4096, 173, TestContext.Current.CancellationToken);
        var prediction = GroupPrediction.Predict(draws);
        var zero = prediction["zeroRate"].Summary(0, 0.9, TestContext.Current.CancellationToken);
        var fresh = prediction["newRate"].Summary(0, 0.9, TestContext.Current.CancellationToken);
        var population = prediction["populationRate"].Summary(0, 0.9, TestContext.Current.CancellationToken);

        // Use adaptive quadrature on the whole real line, independent of the sample's finite normal grid.
        var mean = IntegrateOverGroups(p => p);
        var extreme = IntegrateOverGroups(p => Math.Pow(p, 10) + Math.Pow(1 - p, 10));
        Assert.Equal(Logistic(1), zero.Mean, 12);
        Assert.Equal(mean, population.Mean, 11);
        Assert.Equal(extreme, prediction["allOrNone"].Summary(0, 0.9, TestContext.Current.CancellationToken).Mean, 11);
        Assert.Equal(population.Lower, population.Upper);
        if (spread == 0)
        {
            Assert.Equal(zero.Mean, population.Mean, 12);
            Assert.Equal(zero.Mean, fresh.Mean, 12);
            Assert.Equal(fresh.Lower, fresh.Upper);
            Assert.Equal(draws["rate"].Draws(), prediction["newRate"].Draws());
        }
        else
        {
            Assert.True(population.Mean < zero.Mean);
            // The central 90% interval transforms the standard normal quantiles at ±1.645.
            Assert.Equal(mean, fresh.Mean, 0.02);
            Assert.Equal(Logistic(1 - 1.645), fresh.Lower, 0.04);
            Assert.Equal(Logistic(1 + 1.645), fresh.Upper, 0.04);
        }

        double IntegrateOverGroups(Func<double, double> quantity)
        {
            var result = Integrate.GaussKronrod(z => quantity(Logistic(1 + (spread * z))) * Math.Exp(-0.5 * z * z)
                / Math.Sqrt(2 * Math.PI), double.NegativeInfinity, double.PositiveInfinity);
            Assert.True(result.Converged);
            return result.Value;
        }
    }

    private static double Logistic(double x) => 1 / (1 + Math.Exp(-x));
}
