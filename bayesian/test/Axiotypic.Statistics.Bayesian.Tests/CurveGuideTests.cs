// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.GaussianProcesses;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>
/// Runs the C# code in bayesian/Curves.md, under "Fit an approximate curve" and "Choose the level and slope that the
/// sampler moves", and in bayesian/Priors.md, under "Use an inverse gamma prior for a length scale".
/// </summary>
public sealed class CurveGuideTests
{
    private static readonly double[] s_month = [.. Enumerable.Range(0, 25).Select(i => i / 2.0)];

    private static readonly double[] s_weight = [3.4, 4.1, 4.7, 5.3, 5.9, 6.3, 6.8, 6.9, 7.4, 7.6, 7.9, 8.2, 8.4, 8.7,
        8.8, 9.2, 9.2, 9.1, 9.4, 9.4, 9.6, 9.8, 9.8, 9.7, 10];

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
        Assert.InRange(fit["length"].Summary(0, 0.9, Token).RHat, 0.9, 1.01);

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

    // The model in the guide. The guide gives the first form in full, and says what to change for the second.
    private static Model DeclareGrowth(bool samplesWholeCurve)
    {
        var growth = new Model();
        var length = growth.Parameter("length", new InverseGamma(shape: 17, scale: 78));
        var sd = growth.Parameter("sd", new HalfNormal(1));
        var noise = growth.Parameter("noise", new HalfNormal(0.2));
        var basis = HilbertSpaceBasis.ForLengthScales(smallestInput: 0, largestInput: 12,
            shortestLengthScale: 3, longestLengthScale: 7.8);
        var trend = growth.ApproximateGaussianProcess("trend", s_month, basis, lengthScale: length, variance: sd * sd);
        var line = LineThrough(s_month, trend.Values);
        Expr level;
        Expr slope;
        if (samplesWholeCurve)
        {
            var wholeLevel = growth.Parameter("whole level", new Normal(3.5 + line.Level, 1));
            var wholeSlope = growth.Parameter("whole slope", new Normal(0.5 + line.Slope, 0.3));
            level = growth.Deterministic("level", wholeLevel - line.Level);
            slope = growth.Deterministic("slope", wholeSlope - line.Slope);
        }
        else
        {
            level = growth.Parameter("level", new Normal(3.5, 1));
            slope = growth.Parameter("slope", new Normal(0.5, 0.3));
            growth.Deterministic("whole level", level + line.Level);
            growth.Deterministic("whole slope", slope + line.Slope);
        }

        growth.Observe("weight", new Normal(level + (slope * s_month) + trend.Values, noise), s_weight);
        double[] later = [3.25, 6.25, 12];
        growth.Deterministic("expected", level + (slope * later) + trend.At(later));
        return growth;
    }

    // The straight line that fits the curve best at the rows: its value at zero and its slope.
    private static (Expr Level, Expr Slope) LineThrough(double[] x, Expr curve)
    {
        var center = x.Average();
        var spread = x.Sum(value => (value - center) * (value - center));
        double[] weights = [.. x.Select(value => (value - center) / spread)];
        var slope = Functions.Sum(curve * weights);
        return ((Functions.Sum(curve) / x.Length) - (center * slope), slope);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void BothFormsOfAModelWithALevelAndASlopeGiveTheSameAnswers()
    {
        var whole = DeclareGrowth(samplesWholeCurve: true).Sample(new NutsOptions(7), cancellationToken: Token);
        var present = DeclareGrowth(samplesWholeCurve: false).Sample(new NutsOptions(8), cancellationToken: Token);
        foreach (var name in new[] { "level", "slope", "whole level", "whole slope", "length", "sd", "noise" })
        {
            AssertSameMean(present[name].Summary(0, 0.9, Token), whole[name].Summary(0, 0.9, Token));
        }

        for (var i = 0; i < 3; i++)
        {
            AssertSameMean(present["expected"].Summary(i, 0.9, Token), whole["expected"].Summary(i, 0.9, Token));
        }

        // The guide reads this ratio to choose the form. Either fit gives it.
        foreach (var fit in new[] { whole, present })
        {
            var ratio = fit["whole level"].Summary(0, 0.9, Token).StandardDeviation
                / fit["level"].Summary(0, 0.9, Token).StandardDeviation;
            Assert.InRange(ratio, 0, 0.5);
        }

        // Predictions after the fit use the original level and slope with the curve alone.
        // They need only three saved variables, and not the model.
        using var stream = new MemoryStream();
        whole.Keep("level", "slope", "trend.coefficients").Save(stream);
        stream.Position = 0;
        double[] later = [3.25, 6.25, 12];
        foreach (var fit in new[] { whole, ParameterDraws.Load<Posterior>(stream) })
        {
            var curve = fit.PredictCurve("trend", later, TestContext.Current.CancellationToken)["trend"];
            for (var i = 0; i < later.Length; i++)
            {
                var (level, slope, rest) = (fit["level"].Draws(), fit["slope"].Draws(), curve.Draws(i));
                var expected = whole["expected"].Draws(i);
                Assert.All(Enumerable.Range(0, expected.Length),
                    draw => Assert.Equal(expected[draw], level[draw] + (slope[draw] * later[i]) + rest[draw], 1e-10));
            }
        }

        static void AssertSameMean(ElementSummary first, ElementSummary second) => Assert.Equal(first.Mean, second.Mean,
            5 * Math.Sqrt(Math.Pow(first.MonteCarloStandardError, 2) + Math.Pow(second.MonteCarloStandardError, 2)));
    }

    [Fact]
    public void BothFormsOfAModelWithALevelAndASlopeHaveTheSameDensity()
    {
        var present = DeclareGrowth(samplesWholeCurve: false).Compile();
        var whole = DeclareGrowth(samplesWholeCurve: true).Compile();
        var basis = HilbertSpaceBasis.ForLengthScales(0, 12, 3, 7.8);
        var random = new Philox(1820);
        for (var trial = 0; trial < 20; trial++)
        {
            var values = present.Parameters.ToDictionary(parameter => parameter.Name, parameter =>
                Enumerable.Range(0, parameter.Length).Select(_ => NormalDistribution.Standard.Sample(random)).ToArray());

            // The curve from the formulas of the basis, and the line through it from the two normal equations.
            var (length, sd) = (Math.Exp(values["length"][0]), Math.Exp(values["sd"][0]));
            double[] curve = [.. s_month.Select(x => Enumerable.Range(1, basis.Count).Sum(j =>
            {
                var frequency = Math.PI * j / (2 * basis.HalfWidth);
                var weight = sd * Math.Sqrt(Math.Sqrt(2 * Math.PI) * length) * Math.Exp(-Math.Pow(length * frequency, 2) / 4);
                return values["trend.z"][j - 1] * weight
                    * Math.Sin(frequency * (x - basis.Center + basis.HalfWidth)) / Math.Sqrt(basis.HalfWidth);
            }))];
            var (n, x1, x2) = (curve.Length, s_month.Sum(), s_month.Sum(x => x * x));
            var (y1, xy) = (curve.Sum(), curve.Zip(s_month, (y, x) => y * x).Sum());
            var determinant = (n * x2) - (x1 * x1);
            values["whole level"] = [values["level"][0] + (((x2 * y1) - (x1 * xy)) / determinant)];
            values["whole slope"] = [values["slope"][0] + (((n * xy) - (x1 * y1)) / determinant)];

            var expected = Evaluate(present);
            Assert.Equal(expected, Evaluate(whole), 1e-10 * Math.Abs(expected));

            double Evaluate(CompiledModel model)
            {
                var position = new double[model.CoordinateCount];
                foreach (var parameter in model.Parameters)
                {
                    values[parameter.Name].CopyTo(position, parameter.Offset);
                }

                return model.Evaluate(position, new double[position.Length]);
            }
        }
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
