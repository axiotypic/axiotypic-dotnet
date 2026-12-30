// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.Functions;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Runs the C# code in bayesian/Custom-models.md, under "Find the best-fit estimates".</summary>
public sealed class BestFitTests
{
    [Fact]
    public void TheRecallExamplePrintsTheEstimatesInTheGuide()
    {
        double[] days = [0, 1, 3, 7, 14];
        int[] recalled = [51, 44, 35, 22, 12]; // Out of 60 people on each day.

        var model = new Model();
        var start = model.Parameter("start", new Uniform(0, 1));
        var rate = model.Parameter("rate", new Exponential(1));
        model.Observe("recalled", new Binomial(start * Exp(-rate * days)), Response.Binomial(recalled, 60));

        var fit = model.FindBestFit(new BestFitOptions(Seed: 1), null, TestContext.Current.CancellationToken).GetFitOrThrow();
        Assert.Equal(["start: 0.834 ± 0.039", "rate: 0.110 ± 0.016"], fit.Estimates.Select(estimate =>
            string.Create(CultureInfo.InvariantCulture, $"{estimate.Name}: {estimate.Value:F3} ± {estimate.StandardError:F3}")));
        Assert.Equal(-10.9194, fit.LogLikelihood, 0.00005);
        Assert.Equal((32, 32), (fit.SearchesThatAgree, fit.Searches));

        // The value of AIC in the guide.
        Assert.Equal(25.84, (2 * fit.ParameterCount) - (2 * fit.LogLikelihood), 0.005);
    }

    [Fact]
    public void TheTwoModelsWithoutAnOrdinaryFitGiveTheReasonsInTheGuide()
    {
        var certain = new Model();
        var p = certain.Parameter("p", new Uniform(0, 1));
        certain.Observe("hits", new Binomial(p), Response.Binomial([20], 20));

        int[] hits = [12, 17, 6]; // Out of 20 tries in each group.
        var groups = new Model();
        var mean = groups.Parameter("mean", new Normal(0, 1.5));
        var spread = groups.Parameter("spread", new HalfNormal(1));
        var z = groups.Parameter("z", new Normal(0, 1), new Dimension("group", 3));
        groups.Observe("hits", new Binomial(Logistic(mean + (spread * z))), Response.Binomial(hits, 20));

        static string Describe(Model model) =>
            model.FindBestFit(new BestFitOptions(Seed: 1), null, TestContext.Current.CancellationToken) switch
            {
                BestFit fit => string.Join(", ", fit.Estimates.Select(e => $"{e.Name} = {e.Value} ({e.Position})")),
                FlatLikelihood => "The data do not settle every parameter.",
                SeveralBestFits several => $"{several.Fits.Count} different fits are equally good.",
                SearchStopped => "No search ended at a clear best fit.",
            };

        Assert.Equal("p = 1 (AtEdge)", Describe(certain));
        Assert.Equal("The data do not settle every parameter.", Describe(groups));
    }
}
