// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Optimization;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.Functions;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Runs the C# code in bayesian/Custom-models.md, under "Find the best-fit estimates".</summary>
public sealed class BestFitTests
{
    private static LbfgsResult BestFit(CompiledModel model, double[] from, double tolerance = 1e-6) =>
        Lbfgs.Minimize((point, gradient) =>
        {
            var logLikelihood = model.Evaluate(point, gradient);
            TensorPrimitives.Negate(gradient, gradient);
            return -logLikelihood;
        }, from, new LbfgsOptions { GradientTolerance = tolerance });

    [Fact]
    public void EveryStartAndToleranceGivesTheReference()
    {
        double[] days = [0, 1, 3, 7, 14];
        int[] recalled = [51, 44, 35, 22, 12]; // Out of 60 people on each day.

        var model = new Model();
        var u = model.FreeParameter("u", new Dimension("coordinate", 2));
        var start = Logistic(u[0]); // Between 0 and 1.
        var rate = Exp(u[1]);       // Greater than 0.
        model.Observe("recalled", new Binomial(start * Exp(-rate * days)), Response.Binomial(recalled, 60));
        var compiled = model.Compile();

        var reference = ReferenceFile.Load("best_fit.json").GetProperty("recall");
        var estimates = ReferenceFile.Doubles(reference.GetProperty("estimates"));
        double[][] starts = [[0, -2], [-2, 1], [2, -4]];
        foreach (var from in starts)
        {
            foreach (var tolerance in new[] { 1e-6, 1e-9 })
            {
                var fit = BestFit(compiled, from, tolerance);
                var best = fit.Point.Span;
                Assert.True(fit.Converged);
                Assert.Equal(estimates[0], 1 / (1 + Math.Exp(-best[0])), 1e-6);
                Assert.Equal(estimates[1], Math.Exp(best[1]), 1e-6);
                Assert.Equal(reference.GetProperty("logLikelihood").GetDouble(), -fit.Value, 1e-9);
            }
        }
    }

    [Fact]
    public void ASmallerToleranceMovesAnEstimateWithoutALimit()
    {
        var certain = new Model();
        var logOdds = certain.FreeParameter("logOdds");
        certain.Observe("hits", new Binomial(Logistic(logOdds)), Response.Binomial([20], 20));
        var compiled = certain.Compile();

        foreach (var tolerance in new[] { 1e-6, 1e-9 })
        {
            // The slope is 20 (1 − p), or about 20 exp(−u). It reaches the tolerance at u = log(20 / tolerance).
            var fit = BestFit(compiled, [0], tolerance);
            Assert.True(fit.Converged);
            Assert.InRange(fit.Point.Span[0], Math.Log(20 / tolerance), Math.Log(20 / tolerance) + 1);
        }
    }

    [Fact]
    public void StartsCanAgreeOnTheFitButNotOnTheEstimates()
    {
        int[] hits = [12, 17, 6]; // Out of 20 tries in each group.
        var groups = new Model();
        var v = groups.FreeParameter("v", new Dimension("coordinate", 5));
        var effects = Exp(v[1]) * v[[2, 3, 4]]; // The spread times one number for each group.
        groups.Observe("hits", new Binomial(Logistic(v[0] + effects)), Response.Binomial(hits, 20));
        var compiled = groups.Compile();

        // Three log odds can match the three shares of hits exactly.
        var highest = hits.Sum(count => new BinomialDistribution(20, count / 20.0).LogProbability(count));
        double[][] starts = [[0, -2, 0, 0, 0], [0, 0, 0, 0, 0], [0, 2, 0, 0, 0]];
        double[] spreads = [0.19, 1.16, 7.03];
        for (var i = 0; i < starts.Length; i++)
        {
            foreach (var tolerance in new[] { 1e-6, 1e-9 })
            {
                var fit = BestFit(compiled, starts[i], tolerance);
                Assert.True(fit.Converged);
                Assert.Equal(highest, -fit.Value, 1e-9);
                Assert.Equal(spreads[i], Math.Exp(fit.Point.Span[1]), 0.05 * spreads[i]);
            }
        }
    }

    [Fact]
    public void LargeUnitsCanStopASearchTooSoon()
    {
        double[] y = [2.1e6, 3.9e6, 6.2e6, 7.8e6, 10.1e6, 12.2e6, 13.7e6, 16.3e6];
        var model = new Model();
        var u = model.FreeParameter("u", new Dimension("coordinate", 2));
        model.Observe("y", new Normal(u[0], Exp(u[1])), y);
        var compiled = model.Compile();

        // The slope in the mean is n (average − mean) / variance, so it falls below 1e-6 as the standard deviation grows.
        var early = BestFit(compiled, [0, 0]);
        Assert.True(early.Converged);
        Assert.Equal(0, early.Point.Span[0], 1);
        Assert.Equal(y.Average(), BestFit(compiled, [0, 0], 1e-9).Point.Span[0], 1);

        // In millions, the usual tolerance is enough.
        var millions = new Model();
        var v = millions.FreeParameter("v", new Dimension("coordinate", 2));
        millions.Observe("y", new Normal(v[0], Exp(v[1])), Array.ConvertAll(y, value => value / 1e6));
        Assert.Equal(y.Average() / 1e6, BestFit(millions.Compile(), [0, 0]).Point.Span[0], 1e-5);
    }
}
