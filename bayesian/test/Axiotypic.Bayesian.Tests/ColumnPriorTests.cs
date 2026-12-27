// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;
using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

public sealed class ColumnPriorTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void TheDensityGradientAndPriorDrawsMatchSeparateParameters()
    {
        double[] x = [-2, 0, 1];
        double[] heights = [152, 155, 157];
        var design = new DesignMatrixBuilder().Intercept().Continuous("weight", x).Build();
        var schema = design.Schema;
        var model = new Model();
        var width = model.Parameter("width", new HalfNormal(2));
        var beta = model.Scope("height").CoefficientsByColumn("beta", schema,
            [(schema.Columns[1], new LogNormal(0, width)), (schema.Columns[0], new Normal(155, 10))]);
        model.Observe("height", new RegressionSpec(design, Response.Gaussian(heights), Link.Identity), beta, 3);

        var separate = new Model();
        var scale = separate.Parameter("width", new HalfNormal(2));
        var intercept = separate.Parameter("a", new Normal(155, 10));
        var slope = separate.Parameter("b", new LogNormal(0, scale));
        separate.Observe("height", new Normal(intercept + slope * Expr.Constant(x), 3), heights);

        var target = model.Compile();
        var reference = separate.Compile();
        CheckDensity(reference, target, [0.1, 154, -0.4]);
        CheckDensity(reference, target, [-0.7, 156, 0.3]);
        var block = target.Parameters[1];
        Assert.Equal("height.beta", block.Name);
        Assert.Equal(1, block.Offset);
        Assert.Equal(2, block.Length);
        Assert.Same(schema, block.Schema);
        Assert.Equal(ParameterTransform.Mixed, block.Transform);
        Assert.Equal(ParameterTransform.Identity, block.TransformAt(0));
        Assert.Equal(ParameterTransform.Log, block.TransformAt(1));
        Assert.Throws<ArgumentOutOfRangeException>(() => block.TransformAt(2));
        var expected = reference.SamplePrior(32, 17, Token);
        var draws = target.SamplePrior(32, 17, Token);
        Assert.Equal(expected["a"].Draws(), draws["height.beta"].Draws(0));
        Assert.Equal(expected["b"].Draws(), draws["height.beta"].Draws(1));
        Assert.All(draws["height.beta"].Draws(1), value => Assert.True(value > 0));
        var means = target.PredictExpectedResponse(draws, Token)["height"];
        var expectedMeans = reference.PredictExpectedResponse(expected, Token)["height"];
        for (var i = 0; i < x.Length; i++)
        {
            Assert.Equal(expectedMeans.Draws(i), means.Draws(i), (a, b) => Math.Abs(a - b) < 1e-12);
        }
    }

    private static void CheckDensity(CompiledModel expected, CompiledModel actual, double[] point)
    {
        var gradient = new double[point.Length];
        var reference = new double[point.Length];
        Assert.Equal(expected.Evaluate(point, reference), actual.Evaluate(point, gradient), 11);
        for (var i = 0; i < point.Length; i++)
        {
            Assert.Equal(reference[i], gradient[i], 11);
        }
    }

    [Fact]
    public void ThePriorsFollowAgeAndDoseInEitherOrder()
    {
        foreach (var reverse in new[] { false, true })
        {
            var schema = new DesignMatrixBuilder().Continuous<double>(reverse ? "dose" : "age", [1, 2])
                .Continuous<double>(reverse ? "age" : "dose", [2, 3]).Build().Schema;
            var dose = schema.Columns[schema.Term("dose").ColumnIndices.Single()];
            var age = schema.Columns[schema.Term("age").ColumnIndices.Single()];
            var model = new Model();
            (DesignColumn, RealDistribution)[] priors = [(dose, new HalfNormal(2)), (age, new Normal(-1, 3))];
            model.CoefficientsByColumn("beta", schema, priors);
            priors[0] = (age, new Normal(0, 1));
            var separate = new Model();
            foreach (var column in schema.Columns)
            {
                separate.Parameter(column == dose ? "dose" : "age", column == dose ? new HalfNormal(2) : new Normal(-1, 3));
            }

            var target = model.Compile();
            CheckDensity(separate.Compile(), target, [0.4, -0.7]);
            var expected = separate.SamplePrior(8, 27, Token);
            var draws = target.SamplePrior(8, 27, Token)["beta"];
            Assert.Equal(expected["age"].Draws(), draws.Draws(age.Index));
            Assert.Equal(expected["dose"].Draws(), draws.Draws(dose.Index));
        }
    }

    [Fact]
    public void PosteriorPredictionsAndUpdatesKeepTheColumnOrderAndScales()
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [-1, 0, 1]).Build();
        var spec = new RegressionSpec(design, Response.Gaussian([-2, -1, 0]), Link.Identity);
        var schema = design.Schema;
        var model = new Model();
        var beta = model.CoefficientsByColumn("beta", schema, [(schema.Columns[1], new LogNormal(0, 0.5))], new Normal(-1, 1));
        model.Observe("y", spec, beta, 1);
        var fit = model.Sample(new NutsOptions(12) { Chains = 2, Warmup = 40, Draws = 16 }, cancellationToken: Token);
        var prior = model.LogPrior(fit, Token);
        Assert.Equal("beta", Assert.Single(prior.Names));
        for (var c = 0; c < fit.Chains; c++)
        {
            for (var d = 0; d < fit.Draws; d++)
            {
                var draw = fit.GetDraw(c, d);
                var centered = draw["beta", 0] + 1;
                var logSlope = Math.Log(draw["beta", 1]);
                // N(-1, 1) and LogNormal(0, 0.5) have a joint normalizing constant of 1 / π.
                var expectedLogPrior = -Math.Log(Math.PI) - 0.5 * centered * centered - 2 * logSlope * logSlope - logSlope;
                Assert.Equal(expectedLogPrior, prior["beta"][c, d], 1e-12);
            }
        }

        var saved = Reload(fit);
        for (var i = 0; i < 2; i++)
        {
            Assert.Equal(fit["beta"].Draws(i), saved["beta"].Draws(i));
            Assert.Equal($"beta[{schema.Columns[i].DisplayName}]", saved["beta"].Summary(i).Name);
        }

        Assert.All(saved["beta"].Draws(1), value => Assert.True(value > 0));
        var means = model.PredictExpectedResponse(saved, Token)["y"];
        Assert.Equal(saved["beta"].Draws(0), means.Draws(1));
        Assert.Equal(saved["beta"].Draws(0).Zip(saved["beta"].Draws(1), (a, b) => a + b), means.Draws(2));

        var other = new Model();
        var swapped = other.CoefficientsByColumn("beta", schema, [(schema.Columns[0], new LogNormal(0, 0.5))], new Normal(-1, 1));
        other.Observe("y", spec, swapped, 1);
        var mismatch = Assert.Throws<ArgumentException>(() => other.PredictExpectedResponse(saved, Token));
        Assert.Contains("transform", mismatch.Message, StringComparison.Ordinal);

        var batch = saved.BeginUpdate();
        var fitted = batch.FittedCoefficients("beta");
        batch.RetainAll();
        Assert.Same(saved["beta"].Schema, fitted.Schema);
        ReadOnlyDataFrame frame = [ReadOnlySeries.Create([2d], name: "x")];
        var rows = new RegressionSpec(fitted.Schema.Transform(frame), Response.Gaussian([1.1]), Link.Identity);
        batch.Observe("more", rows, fitted, 1);
        var extra = batch.CoefficientsByColumn("extra", fitted.Schema,
            [(fitted.Schema.Columns[1], new Beta(2, 3))], new Normal(Functions.Gather(fitted.Values, [0]), 1));
        batch.Deterministic("sum", rows.LinearPredictor(extra));
        var updated = batch.Update(2, 9, cancellationToken: Token);
        var predictions = batch.PredictExpectedResponse(updated, Token)["more"].Draws();
        var expected = saved["beta"].Draws(0).Zip(saved["beta"].Draws(1), (a, b) => a + 2 * b);
        Assert.Equal(expected.SelectMany(value => new[] { value, value }), predictions);
        var moved = batch.ResampleAndMove(updated, 1, 0.2, 2, 17, Token);
        foreach (var draws in new ParameterDraws[] { updated, moved, Reload(moved) })
        {
            var added = draws["extra"];
            Assert.All(added.Draws(1), value => Assert.InRange(value, 0, 1));
            Assert.Equal(added.Draws(0).Zip(added.Draws(1), (a, b) => a + 2 * b), draws["sum"].Draws());
        }
    }

    [Theory]
    [InlineData(2, 5)]
    [InlineData(-4, -1)]
    public void UniformPriorsKeepEachColumnsBounds(double lower, double upper)
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [0, 1]).Build();
        var schema = design.Schema;
        Model Regression(double end)
        {
            var model = new Model();
            var beta = model.CoefficientsByColumn("beta", schema,
                [(schema.Columns[1], new Uniform(lower, end))], new Uniform(2, 5));
            model.Deterministic("means", Functions.Dot(design, beta));
            return model;
        }

        var model = Regression(upper);
        var block = Assert.Single(model.Compile().Parameters);
        Assert.Equal(lower == 2 ? ParameterTransform.ScaledLogit : ParameterTransform.Mixed, block.Transform);
        Assert.Equal(ParameterTransform.ScaledLogit, block.TransformAt(1));
        Assert.Equal(2, block.LowerBoundAt(0));
        Assert.Equal(5, block.UpperBoundAt(0));
        Assert.Equal(lower, block.LowerBoundAt(1));
        Assert.Equal(upper, block.UpperBoundAt(1));

        var saved = Reload(model.SamplePrior(16, 8, Token));
        var intercepts = saved["beta"].Draws(0);
        var slopes = saved["beta"].Draws(1);
        Assert.All(intercepts, value => Assert.InRange(value, 2, 5));
        Assert.All(slopes, value => Assert.InRange(value, lower, upper));
        var means = model.PredictExpectedResponse(saved, Token)["means"];
        Assert.Equal(intercepts, means.Draws(0));
        Assert.Equal(intercepts.Zip(slopes, (a, b) => a + b), means.Draws(1));
        var changed = Regression(upper + 1);
        Assert.Throws<ArgumentException>(() => changed.PredictExpectedResponse(saved, Token));

        var batch = saved.BeginUpdate();
        var fitted = batch.FittedCoefficients("beta");
        batch.Deterministic("slope", Functions.Gather(fitted.Values, [1]));
        batch.Observe("y", new Normal(Functions.Gather(fitted.Values, [0]), 1), [3d]);
        var updated = batch.Update(smooth: false, cancellationToken: Token);
        Assert.Equal(slopes, updated["slope"].Draws());
    }

    [Fact]
    public void ACategoryWithARoundedProbabilityRetainsItsLogOddsAfterReload()
    {
        string[] groups = ["A", "B", "C"];
        var design = new DesignMatrixBuilder().Categorical("group", groups, groups, Coding.Indicators()).Build();
        var columns = design.Schema.Columns;
        var model = new Model();
        var beta = model.CoefficientsByColumn("beta", design.Schema,
            [(columns[1], new Beta(0.05, 0.05)), (columns[2], new LogNormal(0, 1))], new Normal(0, 1));
        model.Deterministic("logQ", Functions.Log(1 - Functions.Gather(beta.Values, [1])));
        model.Deterministic("means", Functions.Dot(design, beta));
        var prior = model.SamplePrior(128, 5, Token);
        Assert.Contains(1, prior["beta"].Draws(1));
        var saved = Reload(prior);
        var predicted = model.PredictExpectedResponse(saved, Token);
        for (var i = 0; i < columns.Count; i++)
        {
            Assert.Equal(prior["beta"].Draws(i), predicted["means"].Draws(i));
        }

        var batch = saved.BeginUpdate();
        var fitted = batch.FittedCoefficients("beta");
        batch.Deterministic("again", Functions.Log(1 - Functions.Gather(fitted.Values, [1])));
        batch.Observe("y", new Normal(Functions.Gather(fitted.Values, [2]), 1), [1d]);
        var updated = batch.Update(smooth: false, cancellationToken: Token);
        Assert.Equal(prior["logQ"].Draws(), updated["again"].Draws());
    }

    private static T Reload<T>(T draws) where T : ParameterDraws
    {
        using var stream = new MemoryStream();
        draws.Save(stream);
        stream.Position = 0;
        return ParameterDraws.Load<T>(stream);
    }

    [Fact]
    public void InvalidAssignmentsLeaveTheGraphAndNameAvailable()
    {
        static DesignSchema Schema() => new DesignMatrixBuilder().Intercept().Continuous<double>("x", [1, 2]).Build().Schema;
        var schema = Schema();
        var a = schema.Columns[0];
        var b = schema.Columns[1];
        var prior = new Normal(0, 1);
        var model = new Model();
        var foreign = new Model().Parameter("scale", new HalfNormal(1));
        var vector = new Normal(0, Expr.Constant([1d, 2]));
        Assert.Throws<ArgumentException>("priors", () => model.CoefficientsByColumn("beta", schema, [(a, prior)]));
        Assert.Throws<ArgumentException>("priors", () => model.CoefficientsByColumn("beta", schema, [(a, prior), (a, prior)], prior));
        Assert.Throws<ArgumentException>("priors", () => model.CoefficientsByColumn("beta", schema,
            [(a, prior), (Schema().Columns[1], prior)]));
        Assert.Throws<ArgumentException>("priors", () => model.CoefficientsByColumn("beta", schema,
            [(a, prior), (b, new Normal(0, foreign))]));
        Assert.Throws<ArgumentException>("priors", () => model.CoefficientsByColumn("beta", schema, [(b, vector)], prior));
        Assert.Throws<ArgumentException>("defaultPrior", () => model.CoefficientsByColumn("beta", schema, [], vector));
        Assert.Throws<ArgumentNullException>("priors", () => model.CoefficientsByColumn("beta", schema, [(b, null!)], prior));
        var beta = model.CoefficientsByColumn("beta", schema, [(b, new LogNormal(0, 1))], defaultPrior: prior);
        Assert.Same(schema, beta.Schema);
        var block = Assert.Single(model.Compile().Parameters);
        Assert.Equal(0, block.Offset);
        Assert.Equal(ParameterTransform.Identity, block.TransformAt(0));
        Assert.Equal(ParameterTransform.Log, block.TransformAt(1));
    }

    [Theory]
    [InlineData("default", 1, 2, 2, 1, 1)]
    [InlineData("B", 2, 1, 2, 1, 1)]
    [InlineData("levels", 1, 1, 1, 0, 2)]
    public void CodingDeterminesThePriorOnGroupMeans(string reference, int varA, int varB, int varC, int covBC, int varDifference)
    {
        string[] groups = ["A", "B", "C"];
        var builder = new DesignMatrixBuilder();
        if (reference != "levels")
        {
            builder.Intercept();
        }

        var coding = reference switch
        {
            "levels" => Coding.Indicators(),
            "B" => Coding.Treatment("B"),
            _ => null,
        };
        var design = builder.Categorical("group", groups, groups, coding).Build();
        var model = new Model();
        var beta = model.CoefficientsByColumn("beta", design.Schema, [], defaultPrior: new Normal(0, 1));
        model.Deterministic("means", Functions.Dot(design, beta));
        var draws = model.SamplePrior(8, 42, Token);
        var means = model.PredictExpectedResponse(draws, Token)["means"].ChainValues(0);
        var values = draws["beta"].ChainValues(0);
        for (var d = 0; d < draws.Draws; d++)
        {
            var (a, b, c) = (values[d, 0], values[d, 1], values[d, 2]);
            var expected = reference switch
            {
                "levels" => (a, b, c),
                "B" => (a + b, a, a + c),
                _ => (a, a + b, a + c),
            };
            Assert.Equal(expected, (means[d, 0], means[d, 1], means[d, 2]));
        }

        // Independent standard normals have identity covariance, so Cov(Xβ) = XXᵀ exactly.
        double Cov(int i, int j) => Enumerable.Range(0, 3).Sum(k => design[i, k] * design[j, k]);
        Assert.Equal(varA, Cov(0, 0));
        Assert.Equal(varB, Cov(1, 1));
        Assert.Equal(varC, Cov(2, 2));
        Assert.Equal(covBC, Cov(1, 2));
        Assert.Equal(varDifference, Cov(1, 1) + Cov(0, 0) - 2 * Cov(1, 0));
    }
}
