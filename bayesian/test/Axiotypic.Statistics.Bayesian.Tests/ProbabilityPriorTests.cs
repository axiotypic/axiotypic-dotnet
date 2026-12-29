// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.Optimization;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>
/// Compares priors for coefficients with 50-digit values and exact results. <c>ReferenceValues/README.md</c> gives the
/// tolerances.
/// </summary>
public sealed class ProbabilityPriorTests
{
    private static readonly JsonElement s_designs = ReferenceFile.Load("probability_priors.json").GetProperty("designs");

    public static TheoryData<string> Designs => ReferenceFile.Names(s_designs);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [MemberData(nameof(Designs))]
    public void TheDensityAndItsGradientMatch(string name)
    {
        var test = ReferenceFile.Find(s_designs, name);
        var (prior, _) = Read(test);
        var model = new Model();
        model.Coefficients("beta", prior);
        var target = model.Compile();
        foreach (var density in test.GetProperty("densities").EnumerateArray())
        {
            var point = ReferenceFile.Doubles(density.GetProperty("point"));
            var gradient = new double[point.Length];
            var expected = density.GetProperty("value").GetDouble();
            AssertClose(expected, prior.LogDensity(point));
            AssertClose(expected, target.Evaluate(point, gradient));
            foreach (var (slope, actual) in ReferenceFile.Doubles(density.GetProperty("gradient")).Zip(gradient))
            {
                AssertClose(slope, actual);
            }
        }

        // Without the change of variables, every value above would be wrong by this much.
        Assert.True(prior.ProbabilityPrior.LogDeterminant > 2.9);
    }

    [Theory]
    [MemberData(nameof(Designs))]
    public void SolvedCoefficientsReturnTheProbabilities(string name)
    {
        var (prior, _) = Read(ReferenceFile.Find(s_designs, name));
        var anchors = prior.ProbabilityPrior.Anchors;
        double[] probabilities = [.. Enumerable.Range(1, anchors.RowCount).Select(i => i / 7.0)];
        var coefficients = prior.Solve(probabilities);
        for (var i = 0; i < probabilities.Length; i++)
        {
            var logit = TensorPrimitives.Dot(anchors.RowSpan(i), coefficients);
            Assert.Equal(probabilities[i], 1 / (1 + Math.Exp(-logit)), 1e-12);
        }
    }

    [Theory]
    [MemberData(nameof(Designs))]
    public void DirectOptimizationFindsTheModeAndHessianOfTheAugmentedRegression(string name)
    {
        // The reference adds each prior to the data as a row of fractional counts and fits a logistic regression.
        var test = ReferenceFile.Find(s_designs, name);
        var target = Posterior(test).Compile();
        var order = target.CoordinateCount;
        var design = Read(test).Spec.Design;
        var information = test.GetProperty("information").EnumerateArray().SelectMany(ReferenceFile.Doubles).ToArray();

        // Search in units of the largest entry of each column, so that ages near 70 and an intercept of 1 are comparable.
        // Stop while a step still changes the density by more than its rounding error. Closer to the mode it does not, so a
        // line search can fail there. One Newton step then uses only the gradient.
        double[] units = [.. Enumerable.Range(0, order).Select(
            j => 1 / Enumerable.Range(0, design.RowCount).Max(i => Math.Abs(design[i, j])))];
        var found = new double[order];
        var result = Lbfgs.Minimize((point, gradient) =>
        {
            TensorPrimitives.Multiply(point, units, found);
            var value = -target.Evaluate(found, gradient);
            for (var j = 0; j < order; j++)
            {
                gradient[j] *= -units[j];
            }

            return value;
        }, new double[order], new LbfgsOptions { GradientTolerance = 1e-5 });
        Assert.True(result.Converged, result.Status.ToString());
        TensorPrimitives.Multiply(result.Point.Span, units, found);
        var newton = new double[order];
        target.Evaluate(found, newton);
        LuFactorization.Create(new ReadOnlyTensorSpan<double>(NegativeHessian(found), [order, order])).Solve(newton, newton);
        TensorPrimitives.Add(found, newton, found);

        var covariance = LuFactorization.Create(new ReadOnlyTensorSpan<double>(information, [order, order])).GetInverse();
        var mode = ReferenceFile.Doubles(test.GetProperty("mode"));
        for (var i = 0; i < order; i++)
        {
            Assert.Equal(mode[i], found[i], 1e-6 * Math.Sqrt(covariance[i, i]));
        }

        var hessian = NegativeHessian(mode);
        for (var i = 0; i < order; i++)
        {
            for (var j = 0; j < order; j++)
            {
                var scale = Math.Sqrt(information[(i * order) + i] * information[(j * order) + j]);
                Assert.Equal(information[(i * order) + j], hessian[(i * order) + j], 1e-6 * scale);
            }
        }

        // Central differences of the gradient. The reference only sets the size of each step.
        double[] NegativeHessian(double[] center)
        {
            var above = new double[order];
            var below = new double[order];
            var result = new double[order * order];
            for (var j = 0; j < order; j++)
            {
                var step = 1e-4 / Math.Sqrt(information[(j * order) + j]);
                var point = (double[])center.Clone();
                point[j] = center[j] + step;
                target.Evaluate(point, above);
                point[j] = center[j] - step;
                target.Evaluate(point, below);
                for (var i = 0; i < order; i++)
                {
                    result[(i * order) + j] = (below[i] - above[i]) / (2 * step);
                }
            }

            return result;
        }
    }

    [Fact]
    public void IntegralsOverCoefficientsMatchIntegralsOverProbabilities()
    {
        // The reference integrates over the two probabilities, so it never uses a density for the coefficients. A wrong
        // change of variables here would change the evidence.
        var test = ReferenceFile.Find(s_designs, "two temperatures");
        var (prior, _) = Read(test);
        var target = Posterior(test).Compile();
        var moments = test.GetProperty("moments");
        var gradient = new double[2];
        Assert.Equal(1, Integrate(point => prior.LogDensity(point))[0], 1e-7);
        var totals = Integrate(point => target.Evaluate(point, gradient));
        AssertRelative("evidence", totals[0]);
        AssertRelative("intercept", totals[1] / totals[0]);
        AssertRelative("slope", totals[2] / totals[0]);
        AssertRelative("probability65", totals[3] / totals[0]);

        void AssertRelative(string name, double actual)
        {
            var expected = moments.GetProperty(name).GetDouble();
            Assert.Equal(expected, actual, 1e-7 * Math.Abs(expected));
        }

        static double[] Integrate(Func<double[], double> logDensity)
        {
            // Add equally spaced points over c, the log odds at 65 °F, and d, the change per 10 °F. The slope is d / 10 and
            // the intercept c - 6.5 d, so an area in (c, d) is ten times the area in the coefficients. The density falls at
            // least as fast as exp(-0.577 |log odds|) at each anchor.
            const double Step = 0.25;
            var sums = new CompensatedSum[4];
            for (var i = -200; i <= 200; i++)
            {
                for (var j = -200; j <= 200; j++)
                {
                    var (c, d) = (i * Step, j * Step);
                    double[] point = [c - (6.5 * d), d / 10];
                    var weight = Math.Exp(logDensity(point)) * Step * Step / 10;
                    sums[0].Add(weight);
                    sums[1].Add(weight * point[0]);
                    sums[2].Add(weight * point[1]);
                    sums[3].Add(weight / (1 + Math.Exp(-c)));
                }
            }

            return [.. sums.Select(sum => sum.Value)];
        }
    }

    [Fact]
    public void SeparateGroupsKeepTheirExactBetaPosteriors()
    {
        // With one profile per group, s successes and f failures turn Beta(a, b) into Beta(a + s, b + f).
        var design = new DesignMatrixBuilder().Intercept().Categorical<string>("group", ["A", "B"], ["A", "B"]).Build();
        var prior = InducedPrior.Logit(ProfileProbabilityPrior.Create(design, new(4, 4), new(4, 1)));
        var updated = InducedPrior.Logit(ProfileProbabilityPrior.Create(design, new(4 + 7, 4 + 5), new(4 + 9, 1 + 3)));
        var model = new Model();
        var beta = model.Coefficients("beta", prior);
        model.Observe("y", new RegressionSpec(design, Response.Binomial([7, 9], [12, 12]), Link.Logit), beta);
        var target = model.Compile();

        // The evidence is a product of two beta-binomial probabilities, which are ratios of whole numbers here.
        // C(12, 7) B(11, 9) / B(4, 4) and C(12, 9) B(13, 4) / B(4, 1).
        var evidence = 792 * BetaFunction(11, 9) / BetaFunction(4, 4) * 220 * BetaFunction(13, 4) / BetaFunction(4, 1);
        var gradient = new double[2];
        foreach (var point in new double[][] { [0, 0], [0.5, 1], [-3, 4], [12, -30] })
        {
            AssertClose(updated.LogDensity(point) + Math.Log(evidence), target.Evaluate(point, gradient));
        }

        static double BetaFunction(int a, int b)
        {
            var value = 1.0 / a;
            for (var i = 1; i < b; i++)
            {
                value *= (double)i / (a + i);
            }

            return value;
        }
    }

    [Fact]
    public void PriorDrawsHaveTheExactMomentsOfTheLogOdds()
    {
        // The mean and variance of the log odds are ψ(a) - ψ(b) and ψ′(a) + ψ′(b), which are sums of fractions and π² / 6.
        var design = new DesignMatrixBuilder().Intercept().Categorical<string>("group", ["A", "B"], ["A", "B"]).Build();
        var prior = InducedPrior.Logit(ProfileProbabilityPrior.Create(design, new(4, 4), new(4, 1)));
        var model = new Model();
        var beta = model.Coefficients("beta", prior);
        model.Deterministic("p", Functions.Logistic(Functions.Dot(design, beta)));
        const int Count = 40_000;
        var draws = model.SamplePrior(Count, 1063, Token);
        var tail = (Math.PI * Math.PI / 6) - 1 - (1 / 4.0) - (1 / 9.0);
        var first = 2 * tail;
        var second = tail + (Math.PI * Math.PI / 6);
        var (intercept, difference) = (draws["beta"].Draws(0), draws["beta"].Draws(1));
        CheckMean(intercept, 0, first);
        CheckMean(difference, 11 / 6.0, first + second);
        // The groups are independent, but both coefficients contain the first group's log odds.
        CheckMean([.. intercept.Zip(difference, (a, b) => a * (b - (11 / 6.0)))], -first, null);
        CheckMean(draws["p"].Draws(0), 0.5, 1 / 36.0);
        CheckMean(draws["p"].Draws(1), 0.8, 4 / 150.0);

        static void CheckMean(double[] values, double expected, double? variance)
        {
            var mean = values.Average();
            var spread = values.Sum(value => (value - mean) * (value - mean)) / Count;
            Assert.Equal(expected, mean, 5 * Math.Sqrt(spread / Count));
            if (variance is { } exact)
            {
                Assert.Equal(exact, spread, 0.05 * exact);
            }
        }
    }

    [Fact]
    public void SamplingAndEvidenceMatchTheExactIntegrals()
    {
        var test = ReferenceFile.Find(s_designs, "two temperatures");
        var moments = test.GetProperty("moments");
        var model = Posterior(test, center: 65);
        model.IdentifyObservations(new("y", [.. Enumerable.Range(0, 8).Select(i => $"row {i}")], "successes", "prior"));
        var target = model.Compile();
        var fit = target.Sample(new NutsOptions(63) { Chains = 4, Warmup = 500, Draws = 1000 }, cancellationToken: Token);
        Assert.Equal(0, fit.Divergences);
        var slope = moments.GetProperty("slope").GetDouble();
        var center = moments.GetProperty("intercept").GetDouble() + (65 * slope);
        CheckMean(fit["beta"].Summary(0, 0.9, Token), center);
        CheckMean(fit["beta"].Summary(1, 0.9, Token), slope);

        var evidence = target.EstimateEvidence(100_000, 64, "log odds", cancellationToken: Token);
        var expected = Math.Log(moments.GetProperty("evidence").GetDouble());
        Assert.InRange(evidence.LogEvidenceStandardError, 0, 0.05);
        Assert.Equal(expected, evidence.LogEvidence, 5 * evidence.LogEvidenceStandardError);

        static void CheckMean(ElementSummary summary, double expected)
        {
            Assert.InRange(summary.MonteCarloStandardError, 0, 0.1 * summary.StandardDeviation);
            Assert.Equal(expected, summary.Mean, 5 * summary.MonteCarloStandardError);
        }
    }

    [Fact]
    public void FitsKeepTheSchemaThePriorAndTheirPlaceInAnUpdate()
    {
        var test = ReferenceFile.Find(s_designs, "two temperatures");
        var (prior, spec) = Read(test, center: 65);
        var schema = spec.Design.Schema;
        var model = new Model();
        var beta = model.Scope("launch").Coefficients("beta", prior);
        model.Observe("y", spec, beta);
        Assert.Same(schema, beta.Schema);
        var fit = model.Sample(new NutsOptions(5) { Chains = 2, Warmup = 50, Draws = 20 }, cancellationToken: Token);
        Assert.Same(schema, fit["launch.beta"].Schema);
        var logs = model.LogPrior(fit, Token);
        Assert.Equal("launch.beta", Assert.Single(logs.Names));
        var draw = fit.GetDraw(1, 3);
        AssertClose(prior.LogDensity([draw["launch.beta", 0], draw["launch.beta", 1]]), logs.Total[1, 3]);
        Assert.Equal(["launch.beta"], model.Sensitivity(fit, cancellationToken: Token).PriorNames);

        var saved = SavedPosteriorFiles.Reload(fit);
        Assert.Equal(fit["launch.beta"].Draws(1), saved["launch.beta"].Draws(1));
        var batch = saved.BeginUpdate();
        var fitted = batch.FittedCoefficients("launch.beta");
        batch.RetainAll();
        Assert.Equal(schema.ColumnCount, fitted.Schema.ColumnCount);
        batch.Deterministic("p", Functions.Logistic(Functions.Dot(prior.ProbabilityPrior.Anchors, batch.Coefficients("new", prior))));
        var updated = batch.Update(3, 9, cancellationToken: Token);
        Assert.Same(schema, updated["new"].Schema);
        // A new block has 120 independent draws. Its mean probabilities are 1 / 1.577 and 0.577 / 1.577.
        var spread = Math.Sqrt(0.577 / (1.577 * 1.577 * 2.577) / 120);
        Assert.Equal(1 / 1.577, updated["p"].Draws(0).Average(), 5 * spread);
        Assert.Equal(0.577 / 1.577, updated["p"].Draws(1).Average(), 5 * spread);
    }

    [Fact]
    public void UnitsDoNotDecideWhetherProfilesAreIndependent()
    {
        // The same two temperatures, with a unit so small or so large that the rows look almost equal or enormous.
        double[] scales = [1e-150, 1, 1e150];
        var values = scales.Select(scale =>
        {
            var anchors = Encode([[1, 55 * scale], [1, 75 * scale]]);
            var prior = InducedPrior.Logit(ProfileProbabilityPrior.Create(anchors, new(2, 3), new(4, 1)));
            var coefficients = prior.Solve([0.25, 0.75]);
            // For a slope in other units, the density has that unit too.
            return (coefficients[0], coefficients[1] * scale, prior.LogDensity(coefficients) - Math.Log(scale));
        }).ToArray();
        foreach (var (intercept, slope, density) in values)
        {
            Assert.Equal(-6.5 * Math.Log(3), intercept, 1e-12);
            Assert.Equal(0.1 * Math.Log(3), slope, 1e-13);
            // p^2 q^3 / B(2, 3) and p^4 q / B(4, 1), with determinant 20.
            Assert.Equal(Math.Log(20 * 27 * 12 * 81 * 4 / Math.Pow(4, 10)), density, 1e-11);
        }
    }

    [Theory]
    [InlineData(0, 1, 2)]
    [InlineData(1, 2, 0)]
    public void ARepeatedProfileIsNamed(params int[] order)
    {
        // The last of these is halfway between the other two. Rounding leaves a determinant near 1e-16 and not zero.
        double[][] rows = [[1, 0.1, 0.7], [1, 0.3, 0.1], [1, 0.2, 0.4]];
        var error = Assert.Throws<ArgumentException>("anchors", () => ProfileProbabilityPrior.Create(
            Encode([.. order.Select(i => rows[i])]), new(1, 1), new(1, 1), new(1, 1)));
        Assert.Matches("^Profile [012] repeats", error.Message);

        // An exact copy adds nothing, so the message must name it or its twin.
        rows = [[1, 5, 2], [1, 7, 11], [1, 5, 2]];
        error = Assert.Throws<ArgumentException>("anchors", () => ProfileProbabilityPrior.Create(
            Encode([.. order.Select(i => rows[i])]), new(1, 1), new(1, 1), new(1, 1)));
        Assert.DoesNotContain($"Profile {Array.IndexOf(order, 1)} ", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AColumnOfZerosIsRefused()
    {
        Assert.Throws<ArgumentException>("anchors",
            () => ProfileProbabilityPrior.Create(Encode([[1, 0], [1, 0]]), new(1, 1), new(1, 1)));
    }

    [Fact]
    public void CloseProfilesAreAccepted()
    {
        var prior = InducedPrior.Logit(ProfileProbabilityPrior.Create(Encode([[1, 1], [1, 1.000001]]), new(1, 1), new(1, 1)));
        // The two log odds differ by ln 3 over a distance of one millionth.
        Assert.Equal(1e6 * Math.Log(3), prior.Solve([0.5, 0.75])[1], 1e-3);
    }

    [Fact]
    public void BadAnchorsPriorsAndProbabilitiesAreRefused()
    {
        BetaDistribution flat = new(1, 1);
        var design = Encode([[1, 55], [1, 75]]);
        Assert.Throws<ArgumentNullException>("anchors", () => ProfileProbabilityPrior.Create(null!, flat));
        Assert.Throws<ArgumentNullException>("probabilities", () => ProfileProbabilityPrior.Create(design, flat, null!));
        Assert.Throws<ArgumentException>("probabilities", () => ProfileProbabilityPrior.Create(design, flat));
        Assert.Throws<ArgumentException>("probabilities", () => ProfileProbabilityPrior.Create(design, flat, flat, flat));
        Assert.Throws<ArgumentException>("anchors",
            () => ProfileProbabilityPrior.Create(Encode([[1, 55], [1, 75], [1, 65]]), flat, flat));

        var training = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [1, 2, 4]).Build();
        ReadOnlyDataFrame frame = [ReadOnlySeries.Create([1, double.NaN], name: "x")];
        var error = Assert.Throws<ArgumentException>("anchors",
            () => ProfileProbabilityPrior.Create(training.Schema.Transform(frame), flat, flat));
        Assert.Contains("Missing 'x' at row 1", error.Message, StringComparison.Ordinal);

        Assert.Throws<ArgumentNullException>("prior", () => InducedPrior.Logit(null!));
        var prior = InducedPrior.Logit(ProfileProbabilityPrior.Create(design, flat, flat));
        Assert.Throws<ArgumentException>("probabilities", () => prior.Solve([0.5]));
        foreach (var probability in new[] { 0, 1, -0.5, double.NaN })
        {
            Assert.Throws<ArgumentOutOfRangeException>("probabilities", () => prior.Solve([0.5, probability]));
        }

        Assert.Throws<ArgumentException>("coefficients", () => prior.LogDensity([0, 0, 0]));
        Assert.Throws<ArgumentException>("coefficients", () => prior.LogDensity([0, double.PositiveInfinity]));

        var model = new Model();
        Assert.Throws<ArgumentNullException>("prior", () => model.Coefficients("beta", null!));
        var beta = model.Coefficients("beta", prior);
        Assert.Throws<ArgumentException>("name", () => model.Coefficients("beta", prior));
        // Coefficients that belong to the anchors cannot meet rows with another encoding.
        Assert.Throws<ArgumentException>(() => Functions.Dot(training, beta));
        Assert.Equal(2, model.Compile().CoordinateCount);
    }

    // Reads the prior and the regression of a case. Subtracting a center from the temperature changes the intercept only.
    private static (InducedPrior Prior, RegressionSpec Spec) Read(JsonElement test, double center = 0)
    {
        var rows = Rows("rows");
        var builder = new DesignMatrixBuilder().Intercept();
        for (var j = 1; j < rows[0].Length; j++)
        {
            builder.Continuous<double>($"x{j}", [.. rows.Select(row => row[j])], center == 0 ? default : Center.At(center));
        }

        var design = builder.Build();
        var anchors = Rows("anchors");
        ReadOnlyDataFrame frame =
            [.. Enumerable.Range(1, rows[0].Length - 1).Select(j => ReadOnlySeries.Create([.. anchors.Select(row => row[j])], name: $"x{j}"))];
        var shapes = ReferenceFile.Doubles(test.GetProperty("alpha")).Zip(ReferenceFile.Doubles(test.GetProperty("beta")));
        var prior = ProfileProbabilityPrior.Create(design.Schema.Transform(frame),
            [.. shapes.Select(pair => new BetaDistribution(pair.First, pair.Second))]);
        return (InducedPrior.Logit(prior), new RegressionSpec(design,
            Response.Binomial(Counts("successes"), Counts("trials")), Link.Logit));

        double[][] Rows(string key) => [.. test.GetProperty(key).EnumerateArray().Select(ReferenceFile.Doubles)];
        int[] Counts(string key) => [.. test.GetProperty(key).EnumerateArray().Select(value => value.GetInt32())];
    }

    private static Model Posterior(JsonElement test, double center = 0)
    {
        var (prior, spec) = Read(test, center);
        var model = new Model();
        model.Observe("y", spec, model.Coefficients("beta", prior));
        return model;
    }

    // Makes a design from rows that start with the intercept.
    private static DesignMatrix Encode(double[][] rows)
    {
        var builder = new DesignMatrixBuilder().Intercept();
        for (var j = 1; j < rows[0].Length; j++)
        {
            builder.Continuous<double>($"x{j}", [.. rows.Select(row => row[j])]);
        }

        return builder.Build();
    }

    private static void AssertClose(double expected, double actual) =>
        Assert.Equal(expected, actual, 1e-10 + (1e-8 * Math.Abs(expected)));
}
