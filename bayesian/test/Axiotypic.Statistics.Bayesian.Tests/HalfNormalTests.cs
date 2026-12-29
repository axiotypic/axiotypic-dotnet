// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

public sealed class HalfNormalTests
{
    private static readonly Dimension s_site = new("site", 3);

    [Theory]
    [InlineData(0.4, -0.3, 0.8, -1.2)]
    [InlineData(-1.1, 0.2, -2.5, 0.6)]
    public void AnEstimatedScaleAddsEveryTermOncePerValue(double logScale, double a, double b, double c)
    {
        var model = new Model();
        var scale = model.Parameter("scale", new HalfNormal(2));
        model.Parameter("spread", new HalfNormal(scale), s_site);
        var target = model.Compile();
        double[] point = [logScale, a, b, c];
        var expected = LogDensity(logScale, 2);
        foreach (var u in new[] { a, b, c })
        {
            expected += LogDensity(u, Math.Exp(logScale));
        }

        Assert.Equal(expected, target.Evaluate(point, new double[4]), 12);
        GraphTests.CheckGradient(target, point);
    }

    [Fact]
    public void AVectorScalePairsWithTheValuesInOrder()
    {
        double[] fixedScales = [0.5, 1, 4];
        double[] logs = [0.3, -0.7, 1.1];
        double[] values = [-0.2, 0.5, 0.9];
        var constant = new Model();
        constant.Parameter("spread", new HalfNormal(Expr.Constant(fixedScales)), s_site);
        Assert.Equal(values.Zip(fixedScales, LogDensity).Sum(), constant.Compile().Evaluate(values, new double[3]), 12);
        GraphTests.CheckGradient(constant.Compile(), [.. values]);

        var estimated = new Model();
        var scale = estimated.Parameter("scale", new HalfNormal(1), s_site);
        estimated.Parameter("spread", new HalfNormal(scale), s_site);
        var expected = logs.Sum(u => LogDensity(u, 1)) + values.Zip(logs, (u, s) => LogDensity(u, Math.Exp(s))).Sum();
        double[] point = [.. logs, .. values];
        Assert.Equal(expected, estimated.Compile().Evaluate(point, new double[6]), 12);
        GraphTests.CheckGradient(estimated.Compile(), point);
    }

    [Fact]
    public void OneFixedValueKeepsTheOriginalDensityAndDrawsExactly()
    {
        // The same prior, written by hand.
        var original = new Model();
        var u = original.FreeParameter("s");
        original.AddLogDensity(Functions.Sum(new Normal(0, 0.7).LogTerms(Functions.Exp(u))) + Math.Log(2) + u);
        var number = new Model();
        number.Parameter("s", new HalfNormal(0.7));
        var expression = new Model();
        expression.Parameter("s", new HalfNormal(Expr.Constant(0.7)));
        var expected = new double[1];
        var actual = new double[1];
        foreach (var model in new[] { number, expression })
        {
            var target = model.Compile();
            foreach (var x in new[] { -800, -3.1, -0.4, 0, 0.9, 2.3, 300, 800 })
            {
                Assert.Equal(original.Compile().Evaluate([x], expected), target.Evaluate([x], actual));
                Assert.Equal(expected, actual);
            }

            var options = new NutsOptions(83) { Chains = 2, Warmup = 100, Draws = 50 };
            var token = TestContext.Current.CancellationToken;
            var draws = original.Sample(options, cancellationToken: token)["s"].Draws();
            Assert.Equal(Array.ConvertAll(draws, Math.Exp), model.Sample(options, cancellationToken: token)["s"].Draws());
        }
    }

    [Fact]
    public void PriorDrawsTheScaleBeforeEveryValue()
    {
        var model = new Model();
        var scale = model.Parameter("scale", new HalfNormal(0.5));
        model.Parameter("spread", new HalfNormal(scale), s_site);
        var elementwise = Expr.Constant([1, 10, 100]);
        model.Parameter("wide", new HalfNormal(scale * elementwise), s_site);
        var draws = model.SamplePrior(40, 67, TestContext.Current.CancellationToken);
        Assert.Same(s_site, draws["spread"].Dimension);
        var rng = InferenceStreams.Create(67, InferenceOperation.Prior, 0, 0);
        for (var i = 0; i < draws.Draws; i++)
        {
            var sd = Next(rng, 0.5);
            Assert.Equal(sd, draws["scale"].ChainValues(0)[i, 0]);
            foreach (var (name, factors) in new[] { ("spread", new double[] { 1, 1, 1 }), ("wide", [1, 10, 100]) })
            {
                for (var j = 0; j < 3; j++)
                {
                    Assert.Equal(Next(rng, sd * factors[j]), draws[name].ChainValues(0)[i, j]);
                }
            }
        }
    }

    [Fact]
    public void PosteriorKeepsTheDimensionAndMatchesTheKnownMeans()
    {
        double[] scales = [0.5, 1, 2];
        var model = new Model();
        model.Parameter("spread", new HalfNormal(Expr.Constant(scales)), s_site);
        var fit = model.Sample(new NutsOptions(29) { Chains = 4, Warmup = 500, Draws = 1000 },
            cancellationToken: TestContext.Current.CancellationToken);
        var spread = fit["spread"];
        Assert.Same(s_site, spread.Dimension);
        Assert.Same(s_site, fit.Parameters[0].Dimension);
        Assert.Equal(ParameterTransform.Log, fit.Parameters[0].Transform);
        Assert.Equal(["spread[0]", "spread[1]", "spread[2]"],
            spread.Summaries(TestContext.Current.CancellationToken).Select(s => s.Name));
        for (var j = 0; j < 3; j++)
        {
            Assert.All(spread.Draws(j), value => Assert.True(value > 0));
            // A half-normal value has mean scale * sqrt(2 / pi). A missing change of variables moves it.
            Assert.InRange(spread.Summary(j, 0.9, TestContext.Current.CancellationToken).Mean / scales[j],
                Math.Sqrt(2 / Math.PI) - 0.06, Math.Sqrt(2 / Math.PI) + 0.06);
        }
    }

    [Fact]
    public void UpdatesDrawNewValuesFromFittedAndNewScales()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("scale", new HalfNormal(1));
        var source = model.SamplePrior(400, 31, token);
        var batch = source.BeginUpdate();
        var spread = batch.Parameter("spread", new HalfNormal(batch.Retain("scale")), s_site);
        var fresh = batch.Parameter("fresh", new HalfNormal(2));
        batch.Parameter("nested", new HalfNormal(fresh), s_site);
        batch.Observe("y", new Normal(spread, 1), [0.5, 1, 1.5]);
        var updated = batch.Update(2, 77, cancellationToken: token);
        Assert.Same(s_site, updated["spread"].Dimension);
        var rng = InferenceStreams.Create(77, InferenceOperation.Update, 1, 0);
        for (var i = 0; i < updated.Draws; i++)
        {
            var sd = source["scale"].ChainValues(0)[i / 2, 0];
            for (var j = 0; j < 3; j++)
            {
                Assert.Equal(Next(rng, sd), updated["spread"].ChainValues(0)[i, j]);
            }

            sd = Next(rng, 2);
            Assert.Equal(sd, updated["fresh"].ChainValues(0)[i, 0]);
            for (var j = 0; j < 3; j++)
            {
                Assert.Equal(Next(rng, sd), updated["nested"].ChainValues(0)[i, j]);
            }
        }

        var moved = batch.ResampleAndMove(updated, 2, 0.1, maxDepth: 4, seed: 5, cancellationToken: token);
        Assert.Same(s_site, moved["spread"].Dimension);
        for (var j = 0; j < 3; j++)
        {
            Assert.All(moved["spread"].Draws(j), value => Assert.True(value > 0));
        }
    }

    [Fact]
    public void AFailedDeclarationLeavesTheModelUnchanged()
    {
        var groups = GroupIndex.Create(Series.Create(["a", "b", "a"], name: "school"), ["a", "b"]);
        var others = GroupIndex.Create(Series.Create(["c", "d", "d"], name: "class"), ["c", "d"]);
        var model = new Model();
        var scale = model.Parameter("scale", new HalfNormal(1));
        var bySchool = model.Parameter("bySchool", new HalfNormal(scale), Dimension.ForGroups(groups));
        var before = model.Compile();
        foreach (var bad in new[] { 0, -1, double.NaN, double.PositiveInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>("scale", () => model.Parameter("x", new HalfNormal(bad)));
        }

        Assert.Throws<ArgumentNullException>("scale", () => model.Parameter("x", new HalfNormal(null!), s_site));
        Assert.Throws<ArgumentOutOfRangeException>("scale", () => model.Parameter("x", new HalfNormal(0), s_site));
        Assert.Throws<ArgumentOutOfRangeException>("scale", () => model.Parameter("x",
            new HalfNormal(Expr.Constant([1, 0, 2])), s_site));
        Assert.Throws<ArgumentOutOfRangeException>("scale", () => model.Parameter("x",
            new HalfNormal(Expr.Constant([1, 2, -1])), s_site));
        Assert.Throws<ArgumentException>(() => model.Parameter("x", new HalfNormal(Expr.Constant([1, double.NaN, 1])),
            s_site));
        Assert.Throws<ArgumentException>(() => model.Parameter("x", new HalfNormal(Expr.Constant([1, 2])), s_site));
        Assert.Throws<ArgumentException>(() => model.Parameter("x", new HalfNormal(Expr.Constant([1, 2]))));
        var foreign = new Model().Parameter("scale", new HalfNormal(1));
        Assert.Throws<ArgumentException>(() => model.Parameter("x", new HalfNormal(foreign), s_site));
        Assert.Throws<ArgumentException>(() => model.Parameter("x", new HalfNormal(bySchool), Dimension.ForGroups(others)));
        Assert.Throws<ArgumentException>(() => model.Parameter("scale", new HalfNormal(scale), s_site));

        var after = model.Compile();
        Assert.Equal(before.Parameters, after.Parameters);
        double[] point = [0.1, 0.2, 0.3];
        Assert.Equal(before.Evaluate(point, new double[3]), after.Evaluate(point, new double[3]));
        model.Parameter("x", new HalfNormal(bySchool), Dimension.ForGroups(groups));
        Assert.Equal(5, model.Compile().CoordinateCount);
    }

    [Fact]
    public void AnExpressionThatIsNotPositiveIsRejectedAtEachPosition()
    {
        var model = new Model();
        var scale = model.Parameter("scale", new Normal(0, 1));
        model.Parameter("spread", new HalfNormal(scale), s_site);
        var target = model.Compile();
        var gradient = new double[4];
        foreach (var bad in new[] { 0, -1.0 })
        {
            Assert.Equal(double.NegativeInfinity, target.Evaluate([bad, 0, 0, 0], gradient));
            Assert.All(gradient, g => Assert.True(double.IsNaN(g)));
        }

        Assert.True(double.IsFinite(target.Evaluate([1, 0, 0, 0], gradient)));
        Assert.Throws<ArithmeticException>(() => model.SamplePrior(50, 3, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void AScopeQualifiesTheNameAndPassesTheDimension()
    {
        var model = new Model();
        var scope = model.Scope("study");
        scope.Parameter("spread", new HalfNormal(scope.Parameter("scale", new HalfNormal(1))), s_site);
        var block = model.Compile().Parameters[1];
        Assert.Equal("study.spread", block.Name);
        Assert.Same(s_site, block.Dimension);
    }

    // log f(x) + log(dx / du) for x = exp(u), written with scalars and no graph.
    private static double LogDensity(double u, double scale)
    {
        var x = Math.Exp(u);
        return (0.5 * Math.Log(2 / Math.PI)) - Math.Log(scale) - (x * x / (2 * scale * scale)) + u;
    }

    private static double Next(IRandomSource rng, double scale) =>
        Math.Exp(Math.Log(Math.Abs(Math.FusedMultiplyAdd(scale, NormalDistribution.Standard.Sample(rng), 0))));
}
