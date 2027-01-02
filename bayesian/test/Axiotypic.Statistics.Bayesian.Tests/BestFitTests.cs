// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.Numerics.Optimization;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.Functions;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>
/// Runs the C# code in bayesian/Custom-models.md, under "Find the best-fit estimates" and "Find the peak of the posterior".
/// </summary>
public sealed class BestFitTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void ThePriorDensityDoesNotMoveTheMaximumLikelihoodEstimate(double shape)
    {
        var model = new Model();
        var p = model.Parameter("p", new Beta(shape, shape));
        model.Observe("water", new Binomial(p), Response.Binomial([6], 9));
        var options = new BestFitOptions(Seed: 42) { Searches = 1 };
        var token = TestContext.Current.CancellationToken;
        var fit = model.FitMaximumLikelihood(options: options, initialPositions: [[0.0]], cancellationToken: token);
        var compiled = model.Compile();
        var start = new Dictionary<string, double[]> { ["p"] = [0.5] };
        var other = compiled.FitMaximumLikelihood(options: options, startingValues: [start], cancellationToken: token);

        // The likelihood is proportional to p^6 (1-p)^3. A Beta(2, 2) prior would move the posterior mode to 7/11.
        Assert.Equal(6.0 / 9, fit.GetFitOrThrow()["p"].Value, 1e-7);
        Assert.Equal(6.0 / 9, other.GetFitOrThrow()["p"].Value, 1e-7);
    }

    [Fact]
    public void TheRecallExamplePrintsTheEstimatesInTheGuide()
    {
        double[] days = [0, 1, 3, 7, 14];
        int[] recalled = [51, 44, 35, 22, 12]; // Out of 60 people on each day.

        var model = new Model();
        var start = model.Parameter("start", new Uniform(0, 1));
        var rate = model.Parameter("rate", new Exponential(1));
        model.Observe("recalled", new Binomial(start * Exp(-rate * days)), Response.Binomial(recalled, 60));

        var fit = model.FitMaximumLikelihood(new BestFitOptions(Seed: 1), null, TestContext.Current.CancellationToken).GetFitOrThrow();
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
            model.FitMaximumLikelihood(new BestFitOptions(Seed: 1), null, TestContext.Current.CancellationToken) switch
            {
                BestFit fit => string.Join(", ", fit.Estimates.Select(e => $"{e.Name} = {e.Value} ({e.Position})")),
                FlatLikelihood => "The data do not settle every parameter.",
                SeveralBestFits several => $"{several.Fits.Count} different fits are equally good.",
                SearchStopped => "No search ended at a clear best fit.",
            };

        Assert.Equal("p = 1 (AtEdge)", Describe(certain));
        Assert.Equal("The data do not settle every parameter.", Describe(groups));
    }

    [Fact]
    public void TheBestFitAndThePeaksOnTwoScalesAreTheFractionsInTheGuide()
    {
        var model = new Model();
        var chance = model.Parameter("chance", new Beta(2, 2));
        model.Observe("successes", new Binomial(chance), Response.Binomial([6], 9));

        var byHand = new Model();
        var share = Logistic(byHand.FreeParameter("logOdds"));
        byHand.AddLogDensity(Log(share) + Log(1 - share)); // Beta(2, 2), without its constant.
        byHand.Observe("successes", new Binomial(share), Response.Binomial([6], 9));

        // A density proportional to p^a (1 - p)^b is highest at a / (a + b). The data give the powers 6 and 3. The prior adds 1
        // to each, and so does the change from a chance to its log odds.
        const double Tolerance = 1e-5;
        var fit = model.FitMaximumLikelihood(new BestFitOptions(Seed: 1), null, TestContext.Current.CancellationToken).GetFitOrThrow();
        Assert.Equal(6.0 / 9, fit["chance"].Value, Tolerance);
        Assert.Equal(7.0 / 11, Peak(byHand), Tolerance);
        Assert.Equal(8.0 / 13, Peak(model), Tolerance);

        // Climbs from log odds of zero, and converts the peak to a chance.
        static double Peak(Model model)
        {
            var target = model.Compile();
            var search = Lbfgs.Minimize((point, gradient) =>
            {
                // Lbfgs looks for the lowest point, so turn the density upside down.
                var value = target.Evaluate(point, gradient);
                TensorPrimitives.Negate(gradient, gradient);
                return -value;
            }, [0]);
            return search.Converged ? 1 / (1 + Math.Exp(-search.Point.Span[0]))
                : throw new InvalidOperationException($"The search stopped with {search.Status}.");
        }
    }
}
