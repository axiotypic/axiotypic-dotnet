// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.GaussianProcesses;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>
/// Runs the C# code in bayesian/Curves.md, under "Fit an approximate curve", and in bayesian/Priors.md, under "Use an
/// inverse gamma prior for a length scale".
/// </summary>
public sealed class CurveGuideTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    [Trait("Tier", "Slow")]
    public void TheRecoveryExampleGivesTheBasisAndTheRangeInTheGuide()
    {
        double[] age = [0, 2, 2, 4, 5, 7, 9, 10];
        var recovered = Response.Binomial([1, 2, 3, 6, 7, 8, 6, 5], 10);

        var model = new Model();
        var level = model.Parameter("level", new Normal(0, 1.5));
        var length = model.Parameter("length", new InverseGamma(shape: 17, scale: 65));
        var sd = model.Parameter("sd", new HalfNormal(1));
        var basis = HilbertSpaceBasis.ForLengthScales(smallestInput: 0, largestInput: 10,
            shortestLengthScale: 2.5, longestLengthScale: 6.5);
        var trend = model.ApproximateGaussianProcess("trend", age, basis, lengthScale: length, variance: sd * sd);
        model.Observe("recovered", new Binomial(Functions.Logistic(level + trend.Values)), recovered);
        model.Deterministic("grid", trend.At([0, 2.5, 5, 7.5, 10]));
        var fit = model.Sample(new NutsOptions(17), cancellationToken: Token);

        Assert.Equal((5, 18, 15), (basis.Center, basis.HalfWidth, basis.Count));
        Assert.InRange(fit["length"].Summary(cancellationToken: TestContext.Current.CancellationToken).RHat, 0.9, 1.01);

        var (shortest, longest) = basis.GetLengthScaleRange(smallestInput: 0, largestInput: 10);
        var outside = fit["length"].Probability(value => value < shortest || value > longest);
        Assert.Equal((2.4, 6.5), (shortest, longest));

        // Eight ages say little about the length scale, so the posterior probability stays near that of the prior.
        var reciprocal = new GammaDistribution(shape: 17, rate: 65);
        var prior = reciprocal.UpperProbability(1 / shortest) + reciprocal.CumulativeProbability(1 / longest);
        Assert.Equal(0.05, prior, 0.01);
        Assert.Equal(prior, outside, 0.04);

        // The rest of the section predicts and updates from the same fit.
        var curve = fit.PredictCurve("trend", [1, 3, 6], TestContext.Current.CancellationToken)["trend"];
        var next = fit.BeginUpdate();
        next.RetainAll();
        var later = next.FittedCurve("trend", [3, 6, 6]);
        var logit = next.Fitted("level") + later.Values;
        next.Observe("later", new Binomial(Functions.Logistic(logit)), Response.Binomial([4, 8, 7], 10));
        var updated = next.Update(cancellationToken: Token);
        var revised = updated.PredictCurve("trend", [1, 3, 6], TestContext.Current.CancellationToken)["trend"];
        Assert.Equal(curve.Draws(1), revised.Draws(1));

        using var stream = new MemoryStream();
        fit.Keep("level", "trend.coefficients").Save(stream);
        stream.Position = 0;
        var reloaded = ParameterDraws.Load<Posterior>(stream).PredictCurve("trend", [1, 3, 6], TestContext.Current.CancellationToken)["trend"];
        Assert.Equal(curve.Draws(1), reloaded.Draws(1));
    }

    [Fact]
    public void ThePriorForALengthScaleHasTheProbabilitiesInTheGuide()
    {
        var curves = new Model();
        curves.Parameter("length", new InverseGamma(shape: 17, scale: 65));

        var reciprocal = new GammaDistribution(shape: 17, rate: 65);
        var below = reciprocal.UpperProbability(1 / 2.5);
        var above = reciprocal.CumulativeProbability(1 / 6.5);
        Assert.Equal(0.025, below, 0.0005);
        Assert.Equal(0.027, above, 0.0005);

        const int Count = 40_000;
        var draws = curves.SamplePrior(Count, 7, Token)["length"];
        Assert.Equal(below, draws.Probability(value => value < 2.5), 5 * Math.Sqrt(below * (1 - below) / Count));
        Assert.Equal(above, draws.Probability(value => value > 6.5), 5 * Math.Sqrt(above * (1 - above) / Count));
    }
}
