// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics.Serialization;
using Axiotypic.Statistics.GaussianProcesses;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

public sealed class ApproximateGaussianProcessTests
{
    private const double Center = 0.5;
    private const double HalfWidth = 4;
    private const int Count = 7;
    private const double Concentration = 6;
    private const double Noise = 0.6;

    // The inputs come out of order and repeat.
    private static readonly double[] s_inputs = [2, 0, 2, 0.5, -1.5, 4.5, 0];

    private static readonly double[] s_grid = [0, 1, 2.75, 1];

    // Log length scale, log standard deviation and z.
    private static readonly double[] s_point = [0.2, -0.3, 0.7, -1.1, 0.4, 0.9, -0.2, 1.3, -0.8];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // Every sum below has terms of size 10 or less, and each term takes tens of roundings of 1.1e-16.
    // So 1e-12 for each row is far above rounding. A lost row, a swapped coefficient or a wrong factor changes a
    // result by far more.
    private const double TolerancePerRow = 1e-12;

    [Theory]
    [InlineData("normal", 7)]
    [InlineData("binomial", 7)]
    [InlineData("beta-binomial", 7)]
    [InlineData("normal", 5000)]
    [InlineData("binomial", 5000)]
    [InlineData("beta-binomial", 5000)]
    public void DensityAndGradientMatchAScalarCalculation(string likelihood, int rows) =>
        CheckScalar(likelihood, [.. Enumerable.Range(0, rows).Select(i => s_inputs[i % s_inputs.Length])]);

    // Without repeats a long likelihood evaluates the curve itself in blocks.
    [Theory]
    [InlineData("normal")]
    [InlineData("binomial")]
    [InlineData("beta-binomial")]
    public void ALongCurveWithoutRepeatsMatchesAScalarCalculation(string likelihood) =>
        CheckScalar(likelihood, [.. Enumerable.Range(0, 9000).Select(i => Center + HalfWidth * (((i * 7) % 9000 / 4500.0) - 1))]);

    [Fact]
    public void PriorDrawsOfTheCurveMatchAScalarCalculation()
    {
        var (model, curve) = Declare("normal", s_inputs);
        double[] other = [-3.5, 1, 1, 4.25];
        model.Deterministic("fitted", curve.Values);
        model.Deterministic("other", curve.At(other));
        var draws = model.SamplePrior(20, 5, Token);
        for (var draw = 0; draw < draws.Draws; draw++)
        {
            var values = draws.GetDraw(0, draw);
            var z = Enumerable.Range(0, Count).Select(j => values["trend.z", j]).ToArray();
            for (var j = 0; j < Count; j++)
            {
                AssertClose(Weight(j, values["length"], values["sd"]) * z[j], values["trend.coefficients", j], 1e-12);
            }

            for (var i = 0; i < s_inputs.Length; i++)
            {
                AssertClose(Curve(s_inputs[i], values["length"], values["sd"], z), values["fitted", i], 1e-12);
            }

            for (var i = 0; i < other.Length; i++)
            {
                AssertClose(Curve(other[i], values["length"], values["sd"], z), values["other", i], 1e-12);
            }
        }
    }

    /*
     * Bounds for the comparisons with the exact process. They were set before either comparison ran.
     *
     * Approximation. The half-width is at least r + 3 length scales and the count at least 4 half-widths per length scale,
     * so each covariance differs from the exact one by at most e = 1e-7 of the variance (see HilbertSpaceBasis). Here
     * n = 12, the variance is 1.5 and the noise variance is s = 0.16. Let A be the covariance of the observations and k the
     * covariance of a query with them. The norm of inverse(A) is at most 1/s = 6.25, the norm of inverse(A) k at most
     * sqrt(1.5 / s) = 3.1 and the norm of inverse(A) y at most 4 / s = 25, because the norm of y is below 4. To first order
     * the mean then moves by at most (sqrt(n) + 3.1 n) (1.5 e) 25 = 1.5e-4, and the variance by at most
     * (1 + 2 sqrt(n) 3.1 + 9.4 n) (1.5 e) = 2.1e-5. With a standard deviation of 0.1 or more, that moves the standard
     * deviation by at most 1.1e-4.
     *
     * Sampling. With N effective draws the standard error of a mean is sd / sqrt(N), and that of a standard deviation is
     * sd sqrt((k - 1) / (4 N)) for kurtosis k. The bounds allow 5 standard errors. A normal estimate goes beyond that
     * less than once in a million times. The tests check N and the size of the standard deviation.
     */
    private const double Approximation = 2e-4;
    private const double StandardErrors = 5;

    private static readonly double[] s_x = [-3, -2.6, -2.1, -1.4, -1.4, -0.6, 0, 0.4, 1.1, 1.8, 2.5, 3];
    private static readonly double[] s_y = [0.3, -0.4, -1.2, -1.5, -0.8, -0.2, 0.4, 0.9, 1.6, 1.1, 0.1, -0.7];
    private static readonly double[] s_query = [-3, -2.4, -1.4, -0.9, 0, 0.7, 1.5, 2.2, 3];
    private const double NoiseSd = 0.4;

    // The parameters are fixed, so the exact answer has a formula and the curve is normal, with kurtosis 3.
    [Fact]
    [Trait("Tier", "Slow")]
    public void WithFixedParametersThePosteriorAgreesWithTheExactProcess()
    {
        const int EffectiveDraws = 4000;
        var meanBound = StandardErrors / Math.Sqrt(EffectiveDraws);
        var deviationBound = StandardErrors * Math.Sqrt(2.0 / (4 * EffectiveDraws));

        Assert.True(Math.Sqrt(s_y.Sum(value => value * value)) < 4);
        var exact = GaussianProcess.Condition(s_x, s_y, lengthScale: 1, variance: 1.5, NoiseSd * NoiseSd).PredictLatent(s_query);
        var model = new Model();
        var curve = model.ApproximateGaussianProcess("trend", s_x, new HilbertSpaceBasis(0, 6, 24), 1, 1.5);
        model.Observe("y", new Normal(curve.Values, NoiseSd), s_y);
        model.Deterministic("query", curve.At(s_query));
        var posterior = model.Sample(new NutsOptions(70) { Chains = 4, Warmup = 1000, Draws = 4000 }, cancellationToken: Token);
        Assert.Equal(0, posterior.Divergences);
        for (var i = 0; i < s_query.Length; i++)
        {
            var summary = posterior["query"].Summary(i, 0.9, Token);
            var deviation = Math.Sqrt(exact.Variance[i]);
            Assert.True(deviation >= 0.1);
            Assert.True(summary.EffectiveSampleSize >= EffectiveDraws, $"{i}: {summary.EffectiveSampleSize}");
            AssertClose(exact.Mean[i], summary.Mean, meanBound * deviation + Approximation);
            AssertClose(deviation, summary.StandardDeviation, deviationBound * deviation + Approximation);
        }
    }

    // Both posteriors are samples. A mixture over the parameters has heavier tails than a normal, so allow kurtosis 4. The
    // interval suits length scales within 4 prior standard deviations, exp(-0.6) to exp(0.6). The error in the log
    // likelihood is then at most half of (6.25 n + 25^2 n) times 1e-7 of the variance, or 0.004 at a variance of 10. A
    // change of the density by that part moves a mean by less than 0.01 of a standard deviation.
    [Fact]
    [Trait("Tier", "Slow")]
    public void WithEstimatedParametersThePosteriorAgreesWithTheExactProcess()
    {
        const int EffectiveDraws = 2000;
        const double DensityError = 0.01;
        var meanBound = StandardErrors * Math.Sqrt(2.0 / EffectiveDraws) + DensityError;
        var deviationBound = StandardErrors * Math.Sqrt(2 * 3.0 / (4 * EffectiveDraws)) + DensityError;

        var exact = new Model();
        var (length, variance) = Parameters(exact);
        exact.ObserveGaussianProcess("y", s_x, s_y, length, variance, NoiseSd * NoiseSd);
        var exactDraws = exact.Sample(new NutsOptions(71) { Chains = 4, Warmup = 1000, Draws = 3000, TargetAcceptance = 0.95 }, cancellationToken: Token);
        var conditional = exact.PredictGaussianProcess("y", exactDraws, s_query, cancellationToken: Token);

        var approximate = new Model();
        (length, variance) = Parameters(approximate);
        var halfWidth = 3 + (3 * Math.Exp(0.6));
        var basis = new HilbertSpaceBasis(0, halfWidth, (int)Math.Ceiling(4 * halfWidth / Math.Exp(-0.6)));
        var curve = approximate.ApproximateGaussianProcess("trend", s_x, basis, length, variance);
        approximate.Observe("y", new Normal(curve.Values, NoiseSd), s_y);
        approximate.Deterministic("query", curve.At(s_query));
        var draws = approximate.Sample(new NutsOptions(72) { Chains = 4, Warmup = 1000, Draws = 3000, TargetAcceptance = 0.95 }, cancellationToken: Token);

        Check(exactDraws["length"].Summary(0, 0.9, Token), draws["length"].Summary(0, 0.9, Token),
            exactDraws["length"].Summary(0, 0.9, Token).StandardDeviation);
        Check(exactDraws["sd"].Summary(0, 0.9, Token), draws["sd"].Summary(0, 0.9, Token),
            exactDraws["sd"].Summary(0, 0.9, Token).StandardDeviation);
        for (var i = 0; i < s_query.Length; i++)
        {
            // The variance of the curve is the mean conditional variance plus the variance of the conditional means.
            var means = conditional["mean"].Summary(i, 0.9, Token);
            var deviation = Math.Sqrt(conditional["latentVariance"].Summary(i, 0.9, Token).Mean
                + (means.StandardDeviation * means.StandardDeviation));
            Check(means, draws["query"].Summary(i, 0.9, Token), deviation);
        }

        static (Expr LengthScale, Expr Variance) Parameters(Model model)
        {
            var length = model.Parameter("length", new LogNormal(0, 0.15));
            var sd = model.Parameter("sd", new HalfNormal(1));
            return (length, sd * sd);
        }

        void Check(ElementSummary expected, ElementSummary actual, double deviation)
        {
            Assert.True(expected.EffectiveSampleSize >= EffectiveDraws, $"{expected.Name}: {expected.EffectiveSampleSize}");
            Assert.True(actual.EffectiveSampleSize >= EffectiveDraws, $"{actual.Name}: {actual.EffectiveSampleSize}");
            AssertClose(expected.Mean, actual.Mean, meanBound * deviation);
            AssertClose(deviation, actual.StandardDeviation, deviationBound * deviation);
        }
    }

    [Fact]
    public void EachDistinctInputIsEvaluatedOnce()
    {
        var model = new Model();
        var curve = model.ApproximateGaussianProcess("trend", [2, -0.0, 2, 0, 1], Basis(), 1, 1);
        Assert.Equal(5, curve.Values.Length);
        Assert.Equal(3, curve.Values.Left!.Length);

        // Known points share the values, and new ones are again evaluated once each.
        Assert.Same(curve.Values.Left, curve.At([1, 2, 1]).Left);
        Assert.Equal(2, curve.At([1, 3, 3, 1]).Left!.Length);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(1, 3)]
    [InlineData(2, 1)]
    public void ACurveCanHaveOneInputOrOneFunction(int inputs, int count)
    {
        double[] points = [1.5, -2];
        var model = new Model();
        var curve = model.ApproximateGaussianProcess("trend", points.AsSpan(0, inputs), new HilbertSpaceBasis(Center, HalfWidth, count), 1.2, 0.49);
        model.Deterministic("values", curve.Values);
        var draw = model.SamplePrior(1, 9, Token).GetDraw(0, 0);
        for (var i = 0; i < inputs; i++)
        {
            var expected = Enumerable.Range(0, count).Sum(j => Weight(j, 1.2, 0.7) * draw["trend.z", j] * Wave(j, points[i]));
            AssertClose(expected, draw["values", i], 1e-12);
        }
    }

    [Fact]
    public void AnInputOutsideTheIntervalIsRefused()
    {
        var model = new Model();
        foreach (var input in new[] { -3.6, 4.6, double.NaN, double.PositiveInfinity })
        {
            var error = Assert.Throws<ArgumentOutOfRangeException>("inputs", () =>
                model.ApproximateGaussianProcess("trend", [0, input], Basis(), 1, 1));
            Assert.Equal(input, error.ActualValue);
        }

        // A refused call adds nothing, so the name is still free.
        var curve = model.ApproximateGaussianProcess("trend", [-3.5, 4.5], Basis(), 1, 1);
        Assert.Throws<ArgumentOutOfRangeException>("inputs", () => curve.At([4.6]));
        Assert.Throws<ArgumentException>("inputs", () => curve.At(ReadOnlySpan<double>.Empty));
        Assert.Equal(Count, Finish(model, curve).CoordinateCount);
    }

    // The default hash code of a double is one half of its bits combined with the other by exclusive or.
    [Fact]
    public void InputsThatShareADefaultHashCodeGetDifferentOnes()
    {
        var inputs = Enumerable.Range(1, 1000).Select(i =>
        {
            var high = 0x3FF00000u + (uint)i;
            return BitConverter.UInt64BitsToDouble(((ulong)high << 32) | (high ^ 0x12345678u));
        }).ToArray();
        Assert.Single(inputs.Select(input => input.GetHashCode()).Distinct());
        var index = new CurvePoints(Basis(), inputs).Index;
        Assert.Equal(inputs.Length, index.Count);
        Assert.InRange(inputs.Select(index.Comparer.GetHashCode).Distinct().Count(), 990, 1000);
    }

    [Fact]
    public void TooManyFunctionsForOneArrayAreRefused()
    {
        var inputs = Enumerable.Range(0, 3000).Select(i => i / 3000.0).ToArray();
        var error = Assert.Throws<ArgumentOutOfRangeException>("inputs", () =>
            new Model().ApproximateGaussianProcess("trend", inputs, new HilbertSpaceBasis(0, 2, 1_000_000), 1, 1));
        Assert.Contains("distinct inputs", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnInvalidDeclarationLeavesTheModelUnchanged()
    {
        var model = new Model();
        var other = new Model().FreeParameter("other");
        Assert.Throws<ArgumentException>("inputs", () => model.ApproximateGaussianProcess("trend", ReadOnlySpan<double>.Empty, Basis(), 1, 1));
        Assert.Throws<ArgumentNullException>("basis", () => model.ApproximateGaussianProcess("trend", [0.0], null!, 1, 1));
        Assert.Throws<ArgumentException>("lengthScale", () => model.ApproximateGaussianProcess("trend", [0.0], Basis(), other, 1));
        Assert.Throws<ArgumentOutOfRangeException>("lengthScale", () => model.ApproximateGaussianProcess("trend", [0.0], Basis(), 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>("variance", () => model.ApproximateGaussianProcess("trend", [0.0], Basis(), 1, -1));
        Assert.Throws<ArgumentException>("variance", () =>
            model.ApproximateGaussianProcess("trend", [0.0], Basis(), 1, Expr.Constant([1, 2])));
        var curve = model.ApproximateGaussianProcess("trend", [0.0], Basis(), 1, 1);
        Assert.Throws<ArgumentException>(() => model.ApproximateGaussianProcess("trend", [0.0], Basis(), 1, 1));

        // The second of the two names is taken, and the first stays free.
        model.Deterministic("next.coefficients", curve.Values);
        Assert.Throws<ArgumentException>(() => model.ApproximateGaussianProcess("next", [0.0], Basis(), 1, 1));
        model.Deterministic("next.z", curve.Values);
        Assert.Equal(Count, Finish(model, curve).CoordinateCount);
    }

    [Theory]
    [InlineData(-800, 0)]
    [InlineData(800, 0)]
    [InlineData(0, -800)]
    [InlineData(0, 800)]
    public void AParameterOutOfRangeRejectsThePosition(double logLengthScale, double logVariance)
    {
        var model = new Model();
        var length = Functions.Exp(model.FreeParameter("length"));
        var variance = Functions.Exp(model.FreeParameter("variance"));
        var curve = model.ApproximateGaussianProcess("trend", [0.0], Basis(), length, variance);
        var graph = Finish(model, curve);
        var gradient = new double[graph.CoordinateCount];
        double[] position = [logLengthScale, logVariance, 1, 1, 1, 1, 1, 1, 1];
        Assert.Equal(double.NegativeInfinity, graph.Evaluate(position, gradient));
        Assert.All(gradient, value => Assert.True(double.IsNaN(value)));
        position[0] = position[1] = 0;
        Assert.True(double.IsFinite(graph.Evaluate(position, gradient)));
    }

    // Only the derivative for the length scale leaves the double range, and the length scale is fixed. The curve at zero is
    // w z, where w is the weight (2π)^¼ √(variance) √(length scale). The length scale is subnormal, so exp(-730) keeps only about six
    // digits, and the expected value must start from the rounded one. The gradient for the log variance is half of that times the
    // residual, because the prior has its mode there.
    [Fact]
    public void AnOverflowForAFixedLengthScaleDoesNotRejectThePosition()
    {
        var model = new Model();
        var variance = model.Parameter("variance", new LogNormal(709, 1));
        var curve = model.ApproximateGaussianProcess("trend", [0.0], new HilbertSpaceBasis(0, 1, 1), Math.Exp(-730), variance);
        model.Observe("y", new Normal(curve.Values, 1), [1.0]);
        var gradient = new double[2];
        var density = model.Compile().Evaluate([709, 1], gradient);
        var weight = Math.Pow(2 * Math.PI, 0.25) * Math.Exp(709 / 2.0) * Math.Sqrt(Math.Exp(-730));
        var residual = 1 - weight;
        AssertClose((-1.5 * Math.Log(2 * Math.PI)) - 0.5 - (0.5 * residual * residual), density, 1e-12);
        AssertClose(0.5 * weight * residual, gradient[0], 1e-15);
        AssertClose((weight * residual) - 1, gradient[1], 1e-12);
    }

    // The derivative of the weight for the length scale is about exp(719). With a residual near exp(-10) the gradient still
    // fits, and with one near 1 it does not. Both log parameters have the same gradient, because w is a product of roots.
    [Fact]
    public void AnOverflowRejectsThePositionOnlyIfItReachesTheGradient()
    {
        var weight = Math.Pow(2 * Math.PI, 0.25) * Math.Exp(709 / 2.0) * Math.Sqrt(Math.Exp(-730));
        var gradient = new double[3];
        var density = Declare(0).Evaluate([-730, 709, 1], gradient);
        AssertClose(-Math.Log(2 * Math.PI) - 0.5 - (0.5 * weight * weight), density, 1e-12);
        AssertClose(-0.5 * weight * weight, gradient[0], 1e-15);
        AssertClose(-0.5 * weight * weight, gradient[1], 1e-15);
        Assert.Equal(double.NegativeInfinity, Declare(1).Evaluate([-730, 709, 1], gradient));
        Assert.All(gradient, value => Assert.True(double.IsNaN(value)));

        static CompiledModel Declare(double observed)
        {
            var model = new Model();
            var length = Functions.Exp(model.FreeParameter("length"));
            var variance = Functions.Exp(model.FreeParameter("variance"));
            var curve = model.ApproximateGaussianProcess("trend", [0.0], new HilbertSpaceBasis(0, 1, 1), length, variance);
            model.Observe("y", new Normal(curve.Values, 1), [observed]);
            return model.Compile();
        }
    }

    // Here only the derivative for the fixed variance leaves the range. The curve itself is far below rounding.
    [Fact]
    public void AnOverflowForAFixedVarianceDoesNotRejectThePosition()
    {
        var model = new Model();
        var length = model.Parameter("length", new LogNormal(686, 1));
        var curve = model.ApproximateGaussianProcess("trend", [0.0], new HilbertSpaceBasis(0, 1e300, 1), length, 1e-320);
        model.Observe("y", new Normal(curve.Values, 1), [1.0]);
        var gradient = new double[2];
        var density = model.Compile().Evaluate([686, 1], gradient);
        AssertClose((-1.5 * Math.Log(2 * Math.PI)) - 1, density, 1e-12);
        AssertClose(0, gradient[0], 1e-15);
        AssertClose(-1, gradient[1], 1e-12);
    }

    [Fact]
    public void AnEvaluationAllocatesNothing()
    {
        var (model, _) = Declare("normal", s_inputs);
        var graph = model.Compile();
        var gradient = new double[graph.CoordinateCount];
        var workspace = new double[graph.WorkspaceLength];
        graph.Evaluate(s_point, gradient, workspace);
        var before = AllocationCounter.Start();
        graph.Evaluate(s_point, gradient, workspace);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void AScopeAndOtherNumberTypesDeclareTheSameCurve()
    {
        int[] days = [2, 0, 2, 1];
        var scoped = new Model();
        var curve = scoped.Scope("group").ApproximateGaussianProcess("trend", days, Basis(), 1, 2);
        scoped.Deterministic("values", curve.Values);
        scoped.Deterministic("at", curve.At(days));
        var plain = new Model();
        plain.Deterministic("values", plain.ApproximateGaussianProcess("trend", days, Basis(), 1, 2).Values);
        var expected = new Model();
        expected.Deterministic("values",
            expected.Scope("group").ApproximateGaussianProcess("trend", [2.0, 0, 2, 1], Basis(), 1, 2).Values);
        var draws = scoped.SamplePrior(5, 3, Token);
        foreach (var name in new[] { "group.trend.z", "group.trend.coefficients" })
        {
            var dimension = draws[name].Dimension!;
            Assert.Same(curve.Basis, dimension.Basis);
            Assert.Equal((Count, GaussianProcessKernel.SquaredExponential), (dimension.Length, dimension.Kernel));
        }

        for (var i = 0; i < days.Length; i++)
        {
            Assert.Equal(expected.SamplePrior(5, 3, Token)["values"].Draws(i), draws["values"].Draws(i));
            Assert.Equal(plain.SamplePrior(5, 3, Token)["values"].Draws(i), draws["values"].Draws(i));
            Assert.Equal(draws["values"].Draws(i), draws["at"].Draws(i));
        }
    }

    [Fact]
    public void AFileKeepsTheCurveOfEveryKindOfDraws()
    {
        var model = Declare("normal", s_inputs).Model;
        var posterior = model.Sample(new NutsOptions(3) { Chains = 2, Warmup = 100, Draws = 20 }, cancellationToken: Token);
        var update = posterior.Reweight(draw => draw.Draw == 3 ? double.NegativeInfinity : draw["length"], cancellationToken: Token)
            .BeginUpdate();
        update.RetainAll();
        var shift = update.Parameter("shift", new Normal(0, 0.5));
        update.Observe("next", new Normal(shift + update.FittedCurve("trend", [1.0]).Values, 1), [0.4]);
        var updated = update.Update(drawsEach: 2, cancellationToken: Token);
        ParameterDraws[] all = [posterior, posterior.Keep("trend.coefficients"), updated,
            updated.Resample(cancellationToken: Token), update.ResampleAndMove(updated, moves: 2, stepSize: 0.3, cancellationToken: Token),
            model.SamplePrior(5, 1, Token)];
        foreach (var draws in all)
        {
            var loaded = SavedPosteriorFiles.Reload(draws);
            var dimension = loaded["trend.coefficients"].Dimension!;
            Assert.Equal(("frequency", Center, HalfWidth, Count),
                (dimension.Name, dimension.Basis!.Center, dimension.Basis.HalfWidth, dimension.Basis.Count));
            Assert.Equal(GaussianProcessKernel.SquaredExponential, dimension.Kernel);

            // An excluded draw has no curve, before the save or after it.
            var expected = Bits(draws.PredictCurve("trend", s_grid, Token)["trend"]);
            Assert.Equal(expected, Bits(loaded.PredictCurve("trend", s_grid, Token)["trend"]));
            var next = loaded.BeginUpdate();
            next.Deterministic("rebuilt", next.FittedCurve("trend", s_grid).Values);
            Assert.Equal(expected, Bits(next.PredictExpectedResponse(loaded, Token)["rebuilt"]));
        }
    }

    // The coefficients of the two curves are the same, so only the intervals can tell the curves apart.
    [Fact]
    public void CurvesOnDifferentIntervalsStayApartInAFile()
    {
        var model = new Model();
        var first = model.ApproximateGaussianProcess("first", [0.0], Basis(), 1, 1);
        var second = model.ApproximateGaussianProcess("second", [0.0], new HilbertSpaceBasis(Center + 1, HalfWidth, Count), 1, 1);
        model.Deterministic("firstValues", first.At(s_grid));
        model.Deterministic("secondValues", second.At(s_grid));
        var loaded = SavedPosteriorFiles.Reload(model.SamplePrior(5, 1, Token));
        foreach (var name in new[] { "first", "second" })
        {
            Assert.Equal(Bits(loaded[name + "Values"]), Bits(loaded.PredictCurve(name, s_grid, Token)[name]));
        }
    }

    [Fact]
    public void AModelThatIsDeclaredAgainMustHaveTheSavedCurve()
    {
        var draws = Again().Model.Sample(new NutsOptions(3) { Chains = 2, Warmup = 100, Draws = 20 }, cancellationToken: Token);
        var loaded = SavedPosteriorFiles.Reload(draws);

        // Other inputs do not change the curve.
        var (again, curve) = Again(inputs: [1]);
        again.Deterministic("grid", curve.At(s_grid));
        Assert.Equal(Bits(draws.PredictCurve("trend", s_grid, Token)["trend"]), Bits(again.PredictExpectedResponse(loaded, Token)["grid"]));

        // The first two have the same weights, so nothing else in the draws shows the difference.
        AssertMismatch("The interval of 'trend.z' has the center 1.5 and the half-width 4 in the model, and 0.5 and 4 in the file.",
            Again(new(Center + 1, HalfWidth, Count)).Model, loaded);
        AssertMismatch("center 0.5000000000000001 ", Again(new(Math.BitIncrement(Center), HalfWidth, Count)).Model, loaded);
        AssertMismatch("half-width 5 in the model, and 0.5 and 4 in the file", Again(new(Center, 5, Count)).Model, loaded);
        AssertMismatch("'trend.z' has length 8 in the model and 7 in the file", Again(new(Center, HalfWidth, Count + 1)).Model, loaded);

        // The model calculates the coefficients again, which finds another formula.
        const string Formula = "The model calculates other values for 'trend.coefficients' than the file has.";
        AssertMismatch(Formula, Again(length: value => 1.00001 * value).Model, loaded);
        AssertMismatch(Formula, Again(variance: sd => sd).Model, loaded);
        AssertMismatch(Formula, Again(variance: sd => sd * sd * 1.00001).Model, loaded);
        AssertMismatch(Formula, Again(length: value => -value).Model, loaded);
        AssertMismatch("omit 'trend.coefficients'", Again().Model, loaded.Keep("length", "sd", "trend.z"));
        AssertMismatch("'trend.z' belongs to an approximate curve in the file, and not in the model.", Plain(), loaded);

        // The check skips a draw that can never regain weight, and no other.
        var weighted = SavedPosteriorFiles.Reload(draws.Reweight(
            draw => draw is { Chain: 0, Draw: 0 } ? double.NegativeInfinity : 0, cancellationToken: Token));
        _ = Again().Model.PredictExpectedResponse(weighted, Token);
        AssertMismatch(Formula, Again(variance: sd => sd).Model, weighted);

        static (Model Model, ApproximateGaussianProcess Curve) Again(HilbertSpaceBasis? basis = null, Func<Expr, Expr>? length = null,
            Func<Expr, Expr>? variance = null, double[]? inputs = null)
        {
            var model = new Model();
            var scale = model.Parameter("length", new LogNormal(0.1, 0.4));
            var sd = model.Parameter("sd", new HalfNormal(0.8));
            var curve = model.ApproximateGaussianProcess("trend", inputs ?? s_inputs, basis ?? Basis(),
                length?.Invoke(scale) ?? scale, variance?.Invoke(sd) ?? sd * sd);
            model.Observe("y", new Normal(curve.Values, Noise), Observed(curve.Values.Length));
            return (model, curve);
        }

        static Model Plain()
        {
            var model = new Model();
            model.Parameter("length", new LogNormal(0.1, 0.4));
            model.Parameter("sd", new HalfNormal(0.8));
            model.Deterministic("sum", model.Parameter("trend.z", new Normal(0, 1), new Dimension("frequency", Count)) + 1);
            return model;
        }

        static void AssertMismatch(string part, Model model, ParameterDraws draws)
        {
            var error = Assert.Throws<ArgumentException>(() => model.PredictExpectedResponse(draws, Token));
            Assert.StartsWith("The draws come from a file and do not match this model. ", error.Message, StringComparison.Ordinal);
            Assert.Contains(part, error.Message, StringComparison.Ordinal);
        }
    }

    // The unit of the curve must not decide which coefficients count as equal.
    [Theory]
    [InlineData(1e-12)]
    [InlineData(1)]
    [InlineData(1e12)]
    public void TheComparisonOfCoefficientsFollowsTheirSize(double variance)
    {
        var loaded = SavedPosteriorFiles.Reload(Sized(1).SamplePrior(20, 1, Token));
        _ = Sized(1).PredictExpectedResponse(loaded, Token);
        _ = Sized(1 + 1e-9).PredictExpectedResponse(loaded, Token);
        Assert.Throws<ArgumentException>(() => Sized(1 + 1e-5).PredictExpectedResponse(loaded, Token));

        Model Sized(double factor)
        {
            var model = new Model();
            model.Deterministic("values", model.ApproximateGaussianProcess("trend", s_inputs, Basis(), 1, factor * variance).Values);
            return model;
        }
    }

    // The file has no interval for this vector, so it came from another model although it looks right.
    [Fact]
    public void ReloadedDrawsOfAnOrdinaryVectorAreNotACurve()
    {
        var plain = new Model();
        plain.Parameter("trend.z", new Normal(0, 1), new Dimension("frequency", 3));
        var model = new Model();
        model.Deterministic("values", model.ApproximateGaussianProcess("trend", [0.0], new HilbertSpaceBasis(0, 2, 3), 1, 1).Values);
        var draws = plain.SamplePrior(5, 1, Token);
        Assert.Throws<ArgumentException>(() => model.PredictExpectedResponse(draws, Token));
        var error = Assert.Throws<ArgumentException>(() => model.PredictExpectedResponse(SavedPosteriorFiles.Reload(draws), Token));
        Assert.Contains("'trend.z'", error.Message, StringComparison.Ordinal);
        Assert.Contains("interval", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void TheCurveAtTheTrainingInputsIsMarkedInAFile(bool exact, bool repeated)
    {
        double[] inputs = repeated ? [0, 1, 0] : [0, 1, 2];
        var model = new Model();
        Expr values, elsewhere;
        if (exact)
        {
            var curve = model.GaussianProcess("trend", inputs, 1, 1, jitter: 1e-6);
            (values, elsewhere) = (curve.Values, curve.At([1.0]));
        }
        else
        {
            var curve = model.ApproximateGaussianProcess("trend", inputs, Basis(), 1, 1);
            (values, elsewhere) = (curve.Values, curve.At([1.0]));
        }

        model.Observe("y", new Normal(values, 1), [1, 2, 3]);
        model.Deterministic("plain", values);
        model.Deterministic("own", values, new Dimension("day", 3));
        model.Deterministic("named", values, new Dimension("day", ["Mon", "Tue", "Wed"]));
        model.Deterministic("grid", elsewhere);
        var fit = model.Sample(new NutsOptions(3) { Chains = 1, Warmup = 50, Draws = 5 }, cancellationToken: Token);
        foreach (var name in new[] { "plain", "own", "named" })
        {
            var kept = fit.Keep(name);
            Assert.Equal(SavedTrainingData.Derived, kept.TrainingData);
            var loaded = SavedPosteriorFiles.Reload(kept);
            Assert.Equal(SavedTrainingData.Derived, loaded.TrainingData);
            Assert.Equal(kept[name].Dimension!.Name, loaded[name].Dimension!.Name);
            Assert.Equal(kept[name].Dimension!.ElementNames, loaded[name].Dimension!.ElementNames);

            // An update records a copy of the fitted values.
            var update = kept.BeginUpdate();
            update.Deterministic("copy", update.Fitted(name));
            Assert.Equal(SavedTrainingData.Derived, update.Update(cancellationToken: Token).TrainingData);
        }

        Assert.Equal("day", fit["own"].Dimension!.Name);
        Assert.Equal("named[Tue]", fit["named"].Summary(1, 0.9, Token).Name);
        Assert.Equal(SavedTrainingData.None, fit.Keep("grid").TrainingData);
    }

    [Fact]
    public void ACopyOfTheCoefficientsKeepsTheCurve()
    {
        var (model, curve) = Declare("normal", s_inputs);
        var names = Enumerable.Range(1, Count).Select(i => $"wave {i}").ToArray();
        model.Deterministic("copy.coefficients", curve.Coefficients);
        model.Deterministic("own.coefficients", curve.Coefficients, new Dimension("wave", Count));
        model.Deterministic("named.coefficients", curve.Coefficients, new Dimension("wave", names));
        model.Deterministic("scaled", 2 * curve.Coefficients);
        var fit = model.Sample(new NutsOptions(3) { Chains = 1, Warmup = 50, Draws = 5 }, cancellationToken: Token);
        var expected = Bits(fit.PredictCurve("trend", s_grid, Token)["trend"]);
        foreach (var name in new[] { "copy", "own", "named" })
        {
            var kept = fit.Keep(name + ".coefficients");
            Assert.Same(curve.Basis, kept.Variables[0].Dimension!.Basis);
            Assert.Equal(GaussianProcessKernel.SquaredExponential, kept.Variables[0].Dimension!.Kernel);
            var loaded = SavedPosteriorFiles.Reload(kept);
            Assert.Equal(expected, Bits(loaded.PredictCurve(name, s_grid, Token)[name]));
            Assert.Equal(name == "copy" ? "frequency" : "wave", loaded.Variables[0].Dimension!.Name);
            Assert.Equal(name == "named" ? names : null, loaded.Variables[0].Dimension!.ElementNames);
            Assert.Equal(SavedTrainingData.None, loaded.TrainingData);
        }

        Assert.Null(fit["scaled"].Dimension);

        // The model checks the coefficients that it declared, so a caller can leave out the copies.
        var again = Declare("normal", s_inputs).Model;
        _ = again.PredictExpectedResponse(SavedPosteriorFiles.Reload(fit), Token);
        _ = model.PredictExpectedResponse(SavedPosteriorFiles.Reload(fit.Keep("length", "sd", "trend.z", "trend.coefficients")), Token);
    }

    private static long[] Bits(VariableDraws draws) =>
        [.. Enumerable.Range(0, draws.Length).SelectMany(i => draws.Draws(i)).Select(BitConverter.DoubleToInt64Bits)];

    private static HilbertSpaceBasis Basis() => new(Center, HalfWidth, Count);

    private static CompiledModel Finish(Model model, ApproximateGaussianProcess curve)
    {
        model.Observe("y", new Normal(curve.Values, 1), new double[curve.Values.Length]);
        return model.Compile();
    }

    private static (Model Model, ApproximateGaussianProcess Curve) Declare(string likelihood, double[] inputs)
    {
        var model = new Model();
        var length = model.Parameter("length", new LogNormal(0.1, 0.4));
        var sd = model.Parameter("sd", new HalfNormal(0.8));
        var curve = model.ApproximateGaussianProcess("trend", inputs, Basis(), length, sd * sd);
        var (successes, trials) = Counts(inputs.Length);
        switch (likelihood)
        {
            case "normal":
                model.Observe("y", new Normal(curve.Values, Noise), Observed(inputs.Length));
                break;
            case "binomial":
                model.Observe("y", new Binomial(Functions.Logistic(curve.Values)), Response.Binomial(successes, trials));
                break;
            default:
                var probability = Functions.Logistic(curve.Values);
                var other = Functions.Logistic(-curve.Values);
                model.Observe("y", new BetaBinomial(probability * Concentration, other * Concentration),
                    Response.Binomial(successes, trials));
                break;
        }

        return (model, curve);
    }

    private static double[] Observed(int rows) => [.. Enumerable.Range(0, rows).Select(i => (i * 5 % 11 / 5.0) - 1)];

    private static (int[] Successes, int[] Trials) Counts(int rows) =>
        ([.. Enumerable.Range(0, rows).Select(i => i * 3 % 5)], [.. Enumerable.Range(0, rows).Select(i => 4 + (i % 3))]);

    private static void CheckScalar(string likelihood, double[] inputs)
    {
        var graph = Declare(likelihood, inputs).Model.Compile();
        var gradient = new double[graph.CoordinateCount];
        var density = graph.Evaluate(s_point, gradient);
        var (expected, slopes) = Scalar(likelihood, inputs, s_point);
        var tolerance = TolerancePerRow * inputs.Length;
        AssertClose(expected, density, tolerance);
        for (var j = 0; j < slopes.Length; j++)
        {
            AssertClose(slopes[j], gradient[j], tolerance);
        }

        // More workers give the same bits.
        var parallel = new double[gradient.Length];
        Assert.Equal(density, graph.Evaluate(s_point, parallel, workers: 4, out _));
        Assert.Equal(gradient, parallel);
    }

    // The scalar calculation starts here. It uses only System.Math and the formulas in the paper, not the library.
    private static double Frequency(int j) => (j + 1) * Math.PI / (2 * HalfWidth);

    private static double Weight(int j, double length, double sd)
    {
        var t = length * Frequency(j);
        return Math.Sqrt(sd * sd * Math.Sqrt(2 * Math.PI) * length * Math.Exp(-0.5 * t * t));
    }

    private static double Wave(int j, double x) => Math.Sin(Frequency(j) * (x - Center + HalfWidth)) / Math.Sqrt(HalfWidth);

    private static double Curve(double x, double length, double sd, double[] z)
    {
        var sum = 0.0;
        for (var j = 0; j < Count; j++)
        {
            sum += Weight(j, length, sd) * z[j] * Wave(j, x);
        }

        return sum;
    }

    private static double LogNormalDensity(double x, double mean, double sd) =>
        (-0.5 * (x - mean) * (x - mean) / (sd * sd)) - Math.Log(sd) - (0.5 * Math.Log(2 * Math.PI));

    private static (double Density, double[] Gradient) Scalar(string likelihood, double[] inputs, double[] point)
    {
        var length = Math.Exp(point[0]);
        var sd = Math.Exp(point[1]);
        var z = point[2..];
        var gradient = new double[point.Length];
        var density = LogNormalDensity(point[0], 0.1, 0.4) + LogNormalDensity(sd, 0, 0.8) + Math.Log(2) + point[1];
        gradient[0] = -(point[0] - 0.1) / (0.4 * 0.4);
        gradient[1] = 1 - (sd * sd / (0.8 * 0.8));
        for (var j = 0; j < Count; j++)
        {
            density += LogNormalDensity(z[j], 0, 1);
            gradient[2 + j] = -z[j];
        }

        var observed = Observed(inputs.Length);
        var (successes, trials) = Counts(inputs.Length);
        for (var i = 0; i < inputs.Length; i++)
        {
            var value = Curve(inputs[i], length, sd, z);
            var (term, slope) = likelihood switch
            {
                "normal" => (LogNormalDensity(observed[i], value, Noise), (observed[i] - value) / (Noise * Noise)),
                "binomial" => Binomial(successes[i], trials[i], value),
                _ => BetaBinomial(successes[i], trials[i], value),
            };
            density += term;
            for (var j = 0; j < Count; j++)
            {
                // The weight is proportional to sd, √length and exp(−t²/4), where t is the length scale times the frequency.
                var weight = Weight(j, length, sd);
                var t = length * Frequency(j);
                gradient[0] += slope * Wave(j, inputs[i]) * z[j] * weight * (0.5 - (0.5 * t * t));
                gradient[1] += slope * Wave(j, inputs[i]) * z[j] * weight;
                gradient[2 + j] += slope * Wave(j, inputs[i]) * weight;
            }
        }

        return (density, gradient);
    }

    private static double Choose(int trials, int successes)
    {
        var result = 1.0;
        for (var i = 0; i < successes; i++)
        {
            result = result * (trials - i) / (i + 1);
        }

        return result;
    }

    private static (double Term, double Slope) Binomial(int successes, int trials, double logit)
    {
        var p = 1 / (1 + Math.Exp(-logit));
        return (Math.Log(Choose(trials, successes)) + (successes * Math.Log(p)) + ((trials - successes) * Math.Log(1 - p)),
            successes - (trials * p));
    }

    // The probability is a ratio of products of a, a + 1, … and b, b + 1, … over those of a + b.
    private static (double Term, double Slope) BetaBinomial(int successes, int trials, double logit)
    {
        var p = 1 / (1 + Math.Exp(-logit));
        var (a, b) = (p * Concentration, (1 - p) * Concentration);
        var term = Math.Log(Choose(trials, successes));
        var slope = 0.0;
        for (var i = 0; i < successes; i++)
        {
            term += Math.Log(a + i);
            slope += 1 / (a + i);
        }

        for (var i = 0; i < trials - successes; i++)
        {
            term += Math.Log(b + i);
            slope -= 1 / (b + i);
        }

        for (var i = 0; i < trials; i++)
        {
            term -= Math.Log(Concentration + i);
        }

        return (term, slope * Concentration * p * (1 - p));
    }

    private static void AssertClose(double expected, double actual, double tolerance) =>
        Assert.True(Math.Abs(expected - actual) <= tolerance, $"Expected {expected:R}, got {actual:R}. Tolerance {tolerance:R}.");
}
