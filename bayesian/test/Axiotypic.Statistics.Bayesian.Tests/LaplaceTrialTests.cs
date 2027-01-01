// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.Optimization;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Reference;
using LaplaceTrial;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The trial in docs/bayesian-laplace against exact answers. No test here samples with NUTS.</summary>
public sealed class LaplaceTrialTests
{
    private static readonly double[] s_predictor = [-2, -1.5, -1, -0.5, 0, 0.5, 1, 1.5, 2, 2.5];
    private static readonly double[] s_hits = [0, 0, 1, 0, 0, 1, 0, 1, 1, 1];

    [Fact]
    public void AGaussianPosteriorIsExact()
    {
        var model = Gaussian();
        var fit = LaplaceFit.TryFit(model, new LaplaceOptions { Search = new LbfgsOptions { GradientTolerance = 1e-9 } })
            .RequireFit();
        for (var i = 0; i < 2; i++)
        {
            Assert.Equal(GaussianExample.PosteriorMean[i], fit.Mode[i], 1e-8);
        }

        // The covariance is diag(1/4, 1/3).
        Assert.Equal(0.5, fit.Project([1, 0]).StandardDeviation, 1e-8);
        Assert.Equal(Math.Sqrt(1.0 / 3), fit.Project([0, 1]).StandardDeviation, 1e-8);
        var (mean, sd) = fit.Project(GaussianExample.Prediction);
        Assert.Equal(GaussianExample.MeanAtTwo, mean, 1e-8);
        Assert.Equal(GaussianExample.MeanVarianceAtTwo, sd * sd, 1e-8);
        Assert.Equal(GaussianExample.ObservationVarianceAtTwo, (sd * sd) + 1, 1e-8);

        // Every check stays quiet, and its value is zero apart from rounding.
        var rows = new LogisticPredictions([1, 2], model.Parameters[0]);
        var skew = fit.CheckSkew(rows.Evaluate, rows.Count);
        var tails = fit.CheckTails(rows.Direction(0, 2));
        Assert.False(skew.Warns);
        Assert.InRange(skew.Value, 0, 1e-9);
        Assert.All(tails, check => Assert.False(check.Warns));
        Assert.InRange(tails[0].Value, 0, 1e-9);
        // The outward slope of a standard normal falls from −3 to −8.
        Assert.Equal(-5, tails[1].Value, 1e-6);

        // Four standard errors of a mean and of a variance over independent normal draws.
        const int Count = 40_000;
        var draws = fit.Draw(Count, 591);
        var intercept = draws.Values("beta", 0);
        var slope = draws.Values("beta", 1);
        var predictions = intercept.Zip(slope, (a, b) => a + (2 * b)).ToArray();
        Assert.Equal(GaussianExample.MeanAtTwo, Stats.Mean<double>(predictions),
            4 * Math.Sqrt(GaussianExample.MeanVarianceAtTwo / Count));
        Assert.Equal(GaussianExample.MeanVarianceAtTwo, Stats.Variance<double>(predictions),
            4 * GaussianExample.MeanVarianceAtTwo * Math.Sqrt(2.0 / Count));
    }

    // With uniform mass on p, k hits in n tosses give Beta(a, b). In log odds the Jacobian turns the exponents a − 1 and
    // b − 1 into a and b, so the peak is log(a/b) and the variance is 1/a + 1/b. Without the Jacobian, or with two, both
    // differ.
    [Theory]
    [InlineData(6, 9)]
    [InlineData(0, 9)]
    [InlineData(60, 90)]
    public void TheJacobianOfAProbabilityCountsOnce(int hits, int tosses)
    {
        var fit = LaplaceFit.TryFit(Globe(hits, tosses)).RequireFit();
        double a = hits + 1;
        double b = tosses - hits + 1;
        Assert.Equal(Math.Log(a / b), fit.Mode[0], 1e-6);
        Assert.Equal((1 / a) + (1 / b), Math.Pow(fit.Project([1]).StandardDeviation, 2), 1e-6);

        // The third derivative of a log p + b log(1 − p) gives this shift by hand. It is the leading term of the true error,
        // and the finite differences add a term of order 0.01 relative to it.
        var expected = Math.Abs(a - b) / (2 * (a + b) * (a + b));
        var skew = fit.CheckSkew(LogOdds, 1);
        Assert.Equal(expected, skew.Value, 0.02 * expected);
        Assert.Equal(expected >= LaplaceFit.SkewThreshold, skew.Warns);
    }

    [Fact]
    public void DrawsReturnToTheDeclaredScaleOfEveryTransform()
    {
        var model = new Model();
        model.Parameter("identity", new Normal(3, 2));
        model.Parameter("log", new LogNormal(0.5, 0.25));
        model.Parameter("logit", new Beta(8, 4));
        model.Parameter("scaled", new Uniform(2, 5));
        var compiled = model.Compile();
        var fit = LaplaceFit.TryFit(compiled).RequireFit();

        // The first two are exactly normal in their coordinates. The others follow from Beta(8, 4) and Beta(1, 1).
        double[] modes = [3, 0.5, Math.Log(2), 0];
        double[] variances = [4, 0.0625, 0.375, 2];
        var draws = fit.Draw(500, 7);
        for (var j = 0; j < 4; j++)
        {
            var weights = new double[4];
            weights[j] = 1;
            var (center, sd) = fit.Project(weights);
            Assert.Equal(modes[j], center, 1e-6);
            Assert.Equal(variances[j], sd * sd, 1e-5);

            // The library maps the coordinates of NUTS draws with this function.
            var block = compiled.Parameters[j];
            var values = draws.Values(block.Name);
            for (var i = 0; i < draws.Count; i++)
            {
                var expected = VariableDraws.FromCoordinate(draws.Position(i)[block.Offset], block.Transform, block.Bounds);
                Assert.Equal(expected, values[i], 1e-13 * Math.Abs(expected));
            }
        }

        Assert.All(draws.Values("scaled"), value => Assert.InRange(value, 2, 5));
        Assert.All(draws.Summary(), line => Assert.Contains(LaplaceFit.Label, line, StringComparison.Ordinal));
    }

    [Fact]
    public void AWidthThatOverflowsStillGivesFiniteDraws()
    {
        var model = new Model();
        model.Parameter("wide", new Uniform(-1e308, 1e308));
        var compiled = model.Compile();
        var draws = LaplaceFit.TryFit(compiled).RequireFit().Draw(500, 7);
        var block = compiled.Parameters[0];
        var values = draws.Values("wide");
        for (var i = 0; i < draws.Count; i++)
        {
            var expected = VariableDraws.FromCoordinate(draws.Position(i)[0], block.Transform, block.Bounds);
            Assert.Equal(expected, values[i], 1e-13 * Math.Abs(expected));
        }
    }

    [Fact]
    public void APositiveDrawThatRoundsToZeroIsRejected()
    {
        // The smallest positive double is about exp(−744.4), so some draws are positive and others round to zero.
        var model = new Model();
        model.Parameter("tiny", new LogNormal(-744, 1));
        var draws = LaplaceFit.TryFit(model.Compile()).RequireFit().Draw(100, 7);
        Assert.Contains("tiny", Assert.Throws<ArithmeticException>(() => draws.Values("tiny")).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ALogisticRegressionMatchesItsSecondDerivativesAndDirectIntegration()
    {
        var (compiled, design) = Regression();
        var fit = LaplaceFit.TryFit(compiled).RequireFit();

        // The precision is Xᵀ diag(p(1 − p)) X + I/4 for priors with standard deviation 2.
        double q00 = 0.25, q01 = 0, q11 = 0.25;
        for (var i = 0; i < design.Length; i += 2)
        {
            var p = LogisticPredictions.Sigmoid((design[i] * fit.Mode[0]) + (design[i + 1] * fit.Mode[1]));
            q00 += p * (1 - p);
            q01 += p * (1 - p) * design[i + 1];
            q11 += p * (1 - p) * design[i + 1] * design[i + 1];
        }

        var determinant = (q00 * q11) - (q01 * q01);
        Assert.Equal(Math.Sqrt(q11 / determinant), fit.Project([1, 0]).StandardDeviation, 1e-7);
        Assert.Equal(Math.Sqrt(q00 / determinant), fit.Project([0, 1]).StandardDeviation, 1e-7);

        // Integrate the same Gaussian by brute force over a fine grid for a wide and a narrow projection.
        double[] rows = [1, 0.5, 1, 12];
        var predictions = new LogisticPredictions(rows, compiled.Parameters[0]);
        var integrated = predictions.Integrate(fit);
        for (var row = 0; row < 2; row++)
        {
            var (center, sd) = fit.Project(rows.AsSpan(2 * row, 2));
            var sum = 0.0;
            for (var i = -100_000; i <= 100_000; i++)
            {
                var z = i * 1e-4;
                sum += 1e-4 * NormalDistribution.Standard.Density(z) * LogisticPredictions.Sigmoid(center + (sd * z));
            }

            Assert.Equal(sum, integrated.Means[row], 1e-10);
            Assert.Equal(LogisticPredictions.Sigmoid(center - (1.6448536269514722 * sd)), integrated.Lower[row], 1e-12);
        }

        Assert.Contains(LaplaceFit.Label, integrated.Method, StringComparison.Ordinal);
    }

    [Fact]
    public void AnUnfinishedSearchGivesNoFit()
    {
        var options = new LaplaceOptions { Search = new LbfgsOptions { MaxIterations = 1 } };
        var attempt = LaplaceFit.TryFit(Gaussian(), options);
        Check(attempt, LaplaceFailure.Optimization, nameof(SolverStatus.IterationLimit));
        Assert.Equal(1, attempt.Searches[0].Iterations);
        // The first step is one unit along the gradient (9, 3) divided by its largest entry, which leaves (5, 2).
        Assert.Equal(5, attempt.Searches[0].GradientNorm, 1e-10);
    }

    [Fact]
    public void ASearchThatStartsOutsideTheDomainGivesNoFit()
    {
        // The square of exp(1000) overflows, so the compiled target rejects the second start.
        var model = new Model();
        model.Parameter("spread", new HalfNormal(1));
        var attempt = LaplaceFit.TryFit(model.Compile(), new LaplaceOptions { Starts = [[0], [1000]] });
        Check(attempt, LaplaceFailure.Optimization, "Search 2 of 2");
    }

    [Fact]
    public void ALowPointBetweenPeaksGivesNoFit()
    {
        // At zero the gradient of these two unit normals at ±4 is zero and the precision is 1 − 16.
        var attempt = LaplaceFit.TryFit(Mixture(1, (0.5, -4, 1), (0.5, 4, 1)));
        Check(attempt, LaplaceFailure.Curvature, "-15");
    }

    [Fact]
    public void AnUnusedFlatCoordinateGivesNoFit()
    {
        var model = new Model();
        var free = model.FreeParameter("free", new Dimension("group", 2));
        model.Observe("y", new Normal(Functions.Gather(free, [0, 0]), 1), [1.0, 2.0]);
        Check(LaplaceFit.TryFit(model.Compile()), LaplaceFailure.Curvature, "coordinate 1");
    }

    [Fact]
    public void AKinkGivesNoFit()
    {
        // At the peak of a Laplace density the second difference is 1/step, so it depends on the step.
        var model = new Model();
        var x = model.FreeParameter("x");
        model.AddLogDensity(-1 * Functions.Max(x, -1 * x));
        Assert.NotNull(LaplaceFit.TryFit(model.Compile()).Failure);
    }

    // The prior scales with the predictor, so every case is the same posterior in other units.
    [Theory]
    [InlineData(1, null)]
    [InlineData(1e4, "A predictor in large units")]
    [InlineData(1e-6, "Predictors in very different units")]
    public void UnitsAloneCanPreventAFit(double scale, string? reason)
    {
        var model = new Model();
        var intercept = model.Parameter("intercept", new Normal(0, 2));
        var slope = model.Parameter("slope", new Normal(0, 2 / scale));
        var eta = intercept + (Expr.Constant(Array.ConvertAll(s_predictor, x => scale * x)) * slope);
        var hits = Expr.Constant(s_hits);
        model.AddLogDensity(Functions.Sum((hits * Functions.LogLogistic(eta)) + ((1 - hits) * Functions.Log1mLogistic(eta))));
        var attempt = LaplaceFit.TryFit(model.Compile());
        if (reason is null)
        {
            Assert.True(attempt.Succeeded);
        }
        else
        {
            Check(attempt, LaplaceFailure.Curvature, reason);
        }
    }

    [Fact]
    public void SearchesThatDisagreeGiveNoFit()
    {
        var model = Mixture(1, (0.5, -4, 1), (0.5, 4, 1));
        // Each start alone looks fine.
        Assert.True(LaplaceFit.TryFit(model, new LaplaceOptions { Starts = [[3]] }).Succeeded);
        var attempt = LaplaceFit.TryFit(model, new LaplaceOptions { Starts = [[-3], [3]] });
        Check(attempt, LaplaceFailure.ConflictingModes, "standard deviations");
        Assert.Equal(2, attempt.Searches.Count);
        // Repeated searches that reach the same peak are not a conflict.
        Assert.True(LaplaceFit.TryFit(model, new LaplaceOptions { Starts = [[3], [5]] }).Succeeded);
    }

    [Fact]
    public void SeparatedClassesWithoutAPriorFailOrWarn()
    {
        // The likelihood rises forever, so there is no peak. A search can still meet its tolerance far out.
        var model = new Model();
        var beta = model.FreeParameter("beta");
        model.AddLogDensity(Functions.Sum(Functions.LogLogistic(Expr.Constant([1.0, 2, 3]) * beta)));
        var attempt = LaplaceFit.TryFit(model.Compile());
        Assert.True(!attempt.Succeeded || Array.Exists(attempt.Fit.CheckTails(), check => check.Warns));
    }

    // A uniform prior and equal counts of hits and misses, so p is Beta(a, a).
    [Theory]
    [InlineData(1, true)]
    [InlineData(200, false)]
    public void ASymmetricProbabilityHasNoSkewAndTheTailsShowItsWidth(double a, bool warns)
    {
        var model = new Model();
        model.Parameter("p", new Beta(a, a));
        var fit = LaplaceFit.TryFit(model.Compile()).RequireFit();
        var skew = fit.CheckSkew(LogOdds, 1);
        Assert.InRange(skew.Value, 0, 1e-9);
        Assert.False(skew.Warns);

        var width = fit.CheckTails()[0];
        // By hand, r(±3) = 2a log sech(z/2) + 9/2 at z = 3 √(2/a), in the coordinate log(p/(1 − p)).
        var z = 3 * Math.Sqrt(2 / a);
        Assert.Equal(Math.Abs(4.5 - (2 * a * Math.Log(Math.Cosh(z / 2)))), width.Value, 1e-5);
        Assert.Equal(warns, width.Warns);

        // The exact 5% point confirms that the warning is right. The uniform one is 0.05 and the Gaussian one 0.089.
        var gap = LogisticPredictions.Sigmoid(fit.Project([1]).StandardDeviation * -1.6448536269514722)
            - new BetaDistribution(a, a).Quantile(0.05);
        Assert.Equal(warns, Math.Abs(gap) >= 0.01);
    }

    [Fact]
    public void ADiagonalMixtureNeedsTheRequestedDirection()
    {
        // Two components with 5% of the mass each lie eight units away along the diagonal of six dimensions.
        var fit = LaplaceFit.TryFit(Mixture(6, (0.9, 0, 1), (0.05, -8, 1), (0.05, 8, 1))).RequireFit();
        var diagonal = new LinearDirection("sum", [1, 1, 1, 1, 1, 1]);
        Assert.False(fit.CheckSkew(Diagonal, 1).Warns);
        Assert.All(fit.CheckTails(), check => Assert.False(check.Warns));
        var warning = Assert.Single(fit.CheckTails(diagonal), check => check.Warns);
        Assert.Contains("requested direction 'sum'", warning.Where, StringComparison.Ordinal);
    }

    [Fact]
    public void ANarrowPeakEscapesBothWarningsAndSomeSearches()
    {
        // This records a known gap in the checks. The peaks at ±5 fall between the probes at 3 and 8.
        var model = Mixture(1, (0.9, 0, 1), (0.05, -5, 0.1), (0.05, 5, 0.1));
        var fit = LaplaceFit.TryFit(model).RequireFit();
        Assert.False(fit.CheckSkew(LogOdds, 1).Warns);
        Assert.All(fit.CheckTails(new LinearDirection("x", [1])), check => Assert.False(check.Warns));

        // The Gaussian leaves 1% above its upper 1% point. The mixture has 0.9% there and 5% in the narrow peak.
        var above = (0.9 * 0.01) + 0.05;
        Assert.True(above > 5 * 0.01);

        // A start at 4.9 finds the narrow peak. One at 5.05 is as close, but its first step jumps over to the main peak.
        Check(LaplaceFit.TryFit(model, new LaplaceOptions { Starts = [[0], [4.9]] }), LaplaceFailure.ConflictingModes,
            "log density");
        Assert.True(LaplaceFit.TryFit(model, new LaplaceOptions { Starts = [[0], [5.05]] }).Succeeded);
    }

    [Fact]
    public void AProbeOutsideTheDomainWarns()
    {
        // The logarithm of 6 − x limits x. The compiled target rejects the probe at eight standard deviations.
        var model = new Model();
        var x = model.FreeParameter("x");
        model.AddLogDensity((-0.5 * x * x) + Functions.Log(6 - x));
        var fit = LaplaceFit.TryFit(model.Compile()).RequireFit();
        var checks = fit.CheckTails();
        Assert.Contains(checks, check => check.Warns && !double.IsFinite(check.Value));

        // Either answer sends the reader to NUTS. Only the quiet one says what the checks cannot see.
        Assert.StartsWith("A check warns", LaplaceFit.Advice(checks), StringComparison.Ordinal);
        Assert.Contains("none can rule out", LaplaceFit.Advice(), StringComparison.Ordinal);
    }

    [Fact]
    public void DrawsFromAGaussianPosteriorKeepEqualWeights()
    {
        var fit = LaplaceFit.TryFit(Gaussian()).RequireFit();
        var weights = fit.Weigh(fit.Draw(2000, 7), workers: 3);
        Assert.All(weights.Values.ToArray(), weight => Assert.Equal(1 / 2000.0, weight, 1e-9));
        Assert.Equal(2000, weights.EffectiveDraws, 1e-3);
        Assert.False(weights.Check.Warns);
    }

    // The library fits the same tail for its own weights. That code shares nothing with the trial.
    [Theory]
    [InlineData(2000, 0.3)]
    [InlineData(2000, 1.5)]
    [InlineData(40, 1)]
    public void TheWeightsMatchThoseOfTheLibrary(int count, double spread)
    {
        var ratios = new double[count];
        NormalDistribution.Standard.Sample(ratios, new Philox(11));
        TensorPrimitives.Multiply(ratios, spread, ratios);
        ratios[3] = double.NegativeInfinity;
        var values = new double[count];
        NormalDistribution.Standard.Sample(values, new Philox(12));

        var weights = LaplaceWeights.Create(ratios);
        var expected = new ImportanceWeights([.. ratios], 1, count, independent: true, smooth: true);
        Assert.Equal(expected.Check.ParetoK, weights.Check.Value, 1e-10);
        Assert.Equal(expected.Check.Threshold, weights.Check.Threshold, 1e-15);
        Assert.Equal(expected.Check.EffectiveSampleSize, weights.EffectiveDraws, 1e-9 * count);
        for (var i = 0; i < count; i++)
        {
            Assert.Equal(expected.Normalized[i], weights.Values[i], 1e-13);
        }

        var (mean, _) = ImportanceWeights.Moments(values, expected.Normalized);
        Assert.Equal(mean, weights.Mean(values), 1e-12);
        var (lower, upper) = ImportanceWeights.Quantiles([.. values], [.. expected.Normalized], 0.05, 0.95);
        var quantile = weights.Quantiles(values);
        Assert.Equal(lower, quantile(0.05));
        Assert.Equal(upper, quantile(0.95));
    }

    // The cumulative weight is flat across draws without weight, so a search must not stop on one of them.
    [Fact]
    public void AQuantileIsNeverADrawWithoutWeight()
    {
        var ratios = new double[25];
        ratios.AsSpan(1, 5).Fill(double.NegativeInfinity);
        var quantile = LaplaceWeights.Create(ratios).Quantiles([.. Enumerable.Range(0, 25).Select(i => (double)i)]);
        Assert.Equal(0, quantile(0.05));
        Assert.Equal(6, quantile(0.051));
        Assert.Equal(24, quantile(1));
    }

    [Theory]
    [InlineData(2000)]
    [InlineData(64_000)]
    public void EqualWeightsGiveTheOrdinaryQuantiles(int count)
    {
        var quantile = LaplaceWeights.Create(new double[count]).Quantiles([.. Enumerable.Range(1, count).Select(i => (double)i)]);
        foreach (var percent in new[] { 1, 5, 95, 99 })
        {
            Assert.Equal(count / 100 * percent, quantile(percent / 100.0));
        }
    }

    // A tail with one repeated value has no shape to fit, so the check must warn.
    [Fact]
    public void ATailOfEqualRatiosWarns()
    {
        var ratios = new double[25];
        ratios.AsSpan(0, 5).Fill(1);
        var weights = LaplaceWeights.Create(ratios);
        Assert.True(weights.Check.Warns);
        Assert.Single(weights.Values[..5].ToArray().Distinct());
        Assert.Equal(Math.E, weights.Values[0] / weights.Values[5], 1e-12);
    }

    // Rounded ratios repeat inside the tail and at its cutoff. The order of the sort must not decide which draw counts for more.
    [Theory]
    [InlineData(2000, 0.5)]
    [InlineData(2000, 0.05)]
    [InlineData(40, 0.5)]
    public void DrawsWithEqualRatiosHaveEqualWeights(int count, double step)
    {
        var ratios = new double[count];
        NormalDistribution.Standard.Sample(ratios, new Philox(11));
        ratios = Array.ConvertAll(ratios, x => step * Math.Round(x / step));
        var weights = LaplaceWeights.Create(ratios);
        var expected = new ImportanceWeights([.. ratios], 1, count, independent: true, smooth: true);
        Assert.Equal(expected.Check.ParetoK, weights.Check.Value, 1e-10);
        for (var i = 0; i < count; i++)
        {
            Assert.Equal(expected.Normalized[i], weights.Values[i], 1e-13);
        }

        Assert.All(ratios.Zip(weights.Values.ToArray()).GroupBy(pair => pair.First),
            draws => Assert.Single(draws.Select(pair => pair.Second).Distinct()));
    }

    [Fact]
    public void WeightsCorrectTheProbabilityAfterNoHits()
    {
        // With no hits in nine tosses, p is Beta(1, 10). The exact mean is 1/11, and 1 − 0.99¹⁰ = 9.56% lies below 0.01.
        // The Gaussian puts 1.44% there, and its mean is 0.126.
        const int Count = 100_000;
        var fit = LaplaceFit.TryFit(Globe(0, 9)).RequireFit();
        var draws = fit.Draw(Count, 7);
        var weights = fit.Weigh(draws);
        var p = draws.Values("p");
        double[] low = [.. p.Select(value => value < 0.01 ? 1.0 : 0)];
        Assert.InRange(low.Average(), 0.013, 0.016);
        Assert.Equal(1 - Math.Pow(0.99, 10), weights.Mean(low), 0.01);
        Assert.Equal(1 / 11.0, weights.Mean(p), 0.002);
        Assert.True(p.Average() - (1 / 11.0) > 0.03);
        Assert.Equal(new BetaDistribution(1, 10).Quantile(0.95), weights.Quantiles(p)(0.95), 0.01);
    }

    // The main peak has 90% of the mass and the draws never reach the rest. The weights differ only by rounding errors.
    [Theory]
    [InlineData(12)]
    [InlineData(20)]
    public void WeightsCannotFindAPeakThatNoDrawReached(double distance)
    {
        var fit = LaplaceFit.TryFit(Mixture(1, (0.9, 0, 1), (0.1, distance, 1))).RequireFit();
        var draws = fit.Draw(2000, 7);
        var weights = fit.Weigh(draws);
        Assert.False(weights.Check.Warns);
        Assert.Equal(double.NegativeInfinity, weights.Check.Value);
        // Rounding depends on the processor, so it must not decide which draw is a quantile.
        Assert.Single(weights.Values.ToArray().Distinct());
        // The exact mean is a tenth of the distance.
        Assert.Equal(0, weights.Mean(draws.Positions), 0.1);
    }

    [Fact]
    public void ADrawOutsideTheDomainHasNoWeight()
    {
        // The logarithm of 2 − x rejects every draw above two, which is well inside the Gaussian.
        var model = new Model();
        var x = model.FreeParameter("x");
        model.AddLogDensity((-0.5 * x * x) + Functions.Log(2 - x));
        var fit = LaplaceFit.TryFit(model.Compile()).RequireFit();
        var draws = fit.Draw(5000, 7);
        var weights = fit.Weigh(draws);
        Assert.Contains(draws.Positions.ToArray(), value => value > 2);
        for (var i = 0; i < draws.Count; i++)
        {
            Assert.Equal(draws.Position(i)[0] < 2, weights.Values[i] > 0);
        }

        Assert.True(weights.Quantiles(draws.Positions)(1) < 2);
        Assert.Throws<InvalidOperationException>(() => LaplaceWeights.Create(Enumerable.Repeat(double.NegativeInfinity, 50).ToArray()));
    }

    private static void Check(LaplaceAttempt attempt, LaplaceFailure failure, string reason)
    {
        Assert.False(attempt.Succeeded);
        Assert.Null(attempt.Fit);
        Assert.Equal(failure, attempt.Failure);
        Assert.Contains(reason, attempt.Reason, StringComparison.Ordinal);
        Assert.Contains(reason, Assert.Throws<InvalidOperationException>(attempt.RequireFit).Message, StringComparison.Ordinal);
    }

    private static void LogOdds(ReadOnlySpan<double> point, Span<double> result) =>
        result[0] = LogisticPredictions.Sigmoid(point[0]);

    private static void Diagonal(ReadOnlySpan<double> point, Span<double> result) =>
        result[0] = LogisticPredictions.Sigmoid(TensorPrimitives.Sum(point) / Math.Sqrt(point.Length));

    private static CompiledModel Gaussian()
    {
        var model = new Model();
        var beta = model.Parameter("beta", new Normal(0, 1), new Dimension("coefficient", 2));
        model.Observe("y", new Normal(Functions.Dot(new ReadOnlyTensorSpan<double>(GaussianExample.Design.ToArray(), [3, 2]),
            beta), 1), GaussianExample.Y.ToArray());
        return model.Compile();
    }

    private static CompiledModel Globe(int hits, int tosses)
    {
        var model = new Model();
        var p = model.Parameter("p", new Beta(1, 1));
        model.Observe("water", new Binomial(p), Response.Binomial([hits], tosses));
        return model.Compile();
    }

    private static (CompiledModel Model, double[] Design) Regression()
    {
        var design = s_predictor.SelectMany(value => new[] { 1, value }).ToArray();
        var model = new Model();
        var beta = model.Parameter("beta", new Normal(0, 2), new Dimension("coefficient", 2));
        var eta = Functions.Dot(new ReadOnlyTensorSpan<double>(design, [s_predictor.Length, 2]), beta);
        var hits = Expr.Constant(s_hits);
        model.AddLogDensity(Functions.Sum((hits * Functions.LogLogistic(eta)) + ((1 - hits) * Functions.Log1mLogistic(eta))));
        return (model.Compile(), design);
    }

    // Normal components along the diagonal, with independent standard normals in the other directions.
    private static CompiledModel Mixture(int dimensions, params (double Weight, double Mean, double Sd)[] parts) =>
        AnalyticCases.Mixture(dimensions, parts);
}
