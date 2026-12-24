// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;
using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

/// <summary>Checks the Student t, half-Student t and half-Cauchy distributions beyond what every distribution shares.</summary>
public sealed class StudentTTests
{
    private static readonly double[] s_data = [0.3, -1.1, 0.8, 9.5, 0.1, -0.4];

    // Eight Schools with the values of posteriordb, and a regression with the prior scale that posteriordb gives kidiq.
    // posteriordb.org has both. The data of the regression are made up, because the prior does not depend on them.
    [Theory]
    [InlineData("schools", 5)]
    [InlineData("regression", 2.5)]
    public void AHalfCauchyScaleMatchesTheOneWrittenByHand(string name, double priorScale)
    {
        var prior = Declare(name, model => model.Parameter("scale", new HalfCauchy(priorScale)));
        var hand = Declare(name, model =>
        {
            // The change of variables from the scale to its logarithm, then the density without its constant.
            var log = model.Parameter("scale");
            var scale = Functions.Exp(log);
            var ratio = scale / priorScale;
            model.AddLogDensity(log - Functions.Log(1 + (ratio * ratio)));
            return scale;
        });
        var constant = Math.Log(2 / (Math.PI * priorScale));
        var random = new Philox(23, 0);
        for (var i = 0; i < 200; i++)
        {
            double[] point = [.. Enumerable.Range(0, prior.CoordinateCount).Select(_ => 6 * (random.NextDouble() - 0.5))];
            var gradient = new double[point.Length];
            var expected = new double[point.Length];
            var density = hand.Evaluate(point, expected) + constant;
            Assert.Equal(density, prior.Evaluate(point, gradient), 1e-13 * Math.Max(1, Math.Abs(density)));
            for (var j = 0; j < point.Length; j++)
            {
                Assert.Equal(expected[j], gradient[j], 1e-13 * Math.Max(1, Math.Abs(expected[j])));
            }
        }

        static CompiledModel Declare(string name, Func<Model, Expr> declareScale)
        {
            var model = new Model();
            if (name == "schools")
            {
                double[] y = [28, 8, -3, 7, -1, 1, 18, 12];
                var z = model.Parameter("z", new Normal(0, 1), new Dimension("school", y.Length));
                var mean = model.Parameter("mean", new Normal(0, 5));
                model.Observe("y", new Normal(mean + (declareScale(model) * z),
                    Expr.Constant([15, 10, 16, 11, 9, 11, 10, 18])), y);
            }
            else
            {
                var beta = model.Parameter("beta", new Dimension("coefficient", 2));
                var scale = declareScale(model);
                var mean = Functions.Gather(beta, [0]) + (Functions.Gather(beta, [1]) * Expr.Constant([1.21, 0.89, 1.15, 0.99]));
                model.Observe("y", new Normal(mean, scale), [2.5, 1.8, 3.1, 2.2]);
            }

            return model.Compile();
        }
    }

    [Theory]
    [InlineData(0.05)]
    [InlineData(0.5)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(30)]
    [InlineData(1e15)]
    public void DrawsHaveTheExpectedQuantiles(double freedom)
    {
        const int Count = 40_000;
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("x", new StudentT(freedom, -2, 3));
        var half = freedom == 1 ? (RealDistribution)new HalfCauchy(3) : new HalfStudentT(freedom, 3);
        model.Parameter("size", half);
        var draws = model.SamplePrior(Count, 12, token);
        var (values, sizes) = (draws["x"].Draws(), draws["size"].Draws());
        // Numerics calculates these by integration, and its own tests check them.
        var expected = new StudentTDistribution(freedom);
        foreach (var p in new[] { 0.01, 0.05, 0.25, 0.5, 0.75, 0.95, 0.99 })
        {
            var limit = 5 * Math.Sqrt(p * (1 - p) / Count);
            Assert.InRange(Fraction(values, -2 + (3 * expected.Quantile(p))) - p, -limit, limit);
            Assert.InRange(Fraction(sizes, 3 * expected.Quantile(0.5 + (0.5 * p))) - p, -limit, limit);
        }

        static double Fraction(double[] draws, double quantile) => draws.Count(x => x <= quantile) / (double)draws.Length;
    }

    // The inputs are fixed, because the derivative for a scale of 1e-300 can overflow when the density does not.
    [Fact]
    public void AnExtremeInputNeverGivesADensityThatIsNotANumber()
    {
        foreach (var freedom in new[] { 1e-300, 1e-10, 0.5, 1, 30, 1e6, 1e15, 1e300 })
        {
            foreach (var scale in new[] { 1e-300, 1e-5, 1, 1e300 })
            {
                // The logarithms of the smallest and largest doubles, and some between them.
                foreach (var log in new[] { -744, -300, -1, 0, 1, 300, 709.5 })
                {
                    var prior = new Model();
                    prior.Parameter("x", new HalfStudentT(freedom, scale));
                    Assert.True(double.IsFinite(prior.Compile().Evaluate([log], new double[1])),
                        $"Prior at {freedom:R}, {scale:R}, {log:R}.");

                    // As with a normal distribution, a value too many scales from the center has a density of zero.
                    foreach (var value in new[] { Math.Exp(log), -Math.Exp(log) })
                    {
                        var data = new Model();
                        data.Parameter("unused", new Normal(0, 1));
                        data.Observe("y", new StudentT(freedom, 0, scale), [value]);
                        var density = data.Compile().Evaluate([0], new double[1]);
                        Assert.True(double.IsFinite(value / scale) ? double.IsFinite(density) : density == double.NegativeInfinity,
                            $"Data at {freedom:R}, {scale:R}, {value:R} give {density:R}.");
                    }
                }
            }
        }
    }

    [Fact]
    public void ALargeNumberOfDegreesOfFreedomGivesTheNormalDensity()
    {
        double[] point = [0.4, -0.3];
        var gradient = new double[2];
        var expected = new double[2];
        var density = Density(m => new Normal(m.Parameter("mean"), m.Parameter("sd", new HalfNormal(1))), expected);
        Assert.Equal(density,
            Density(m => new StudentT(1e300, m.Parameter("mean"), m.Parameter("sd", new HalfNormal(1))), gradient), 13);
        Assert.Equal(expected[0], gradient[0], 13);
        Assert.Equal(expected[1], gradient[1], 13);

        double Density(Func<Model, RealDistribution> create, double[] gradient)
        {
            var model = new Model();
            model.Observe("y", create(model), s_data);
            return model.Compile().Evaluate(point, gradient);
        }
    }

    // The group keys and the element names of an input must survive, so that a result can have them too.
    [Fact]
    public void TermsKeepTheGroupsAndTheOrderOfAnInput()
    {
        CheckInputNames(x => new StudentT(4, x, 1));
        CheckInputNames(x => new StudentT(Functions.Exp(x), 0, 1));
        CheckInputNames(x => new HalfStudentT(Functions.Exp(x), 1));
    }

    [Fact]
    public void APredictionLeavesOutAResponseWithoutAMean()
    {
        var token = TestContext.Current.CancellationToken;
        foreach (var (distribution, reason) in new (RealDistribution, string)[]
        {
            (new StudentT(1, 2, 3), "mean of a Student t"), (new StudentT(0.5, 2, 3), "mean of a Student t"),
            (new HalfStudentT(1, 3), "half-Student t"), (new HalfStudentT(0.5, 3), "half-Student t"),
            (new HalfCauchy(3), "half-Cauchy distribution has no mean"),
        })
        {
            var model = new Model();
            var center = model.Parameter("center", new Normal(0, 1));
            model.Deterministic("twice", 2 * center);
            model.Outcome("before", new Normal(center, 1), 1);
            model.Outcome("y", distribution, 2);
            model.Outcome("after", new Normal(3 * center, 1), 1);
            var prior = model.SamplePrior(5, 1, token);
            var means = model.Predict(prior, token);
            Assert.Equal(["twice", "before", "after"], means.Variables.Select(v => v.Name));
            Assert.Equal(3, means.Summary().Count);
            Assert.Equal(prior["center"].Draws().Select(x => 3 * x), means["after"].Draws());
            foreach (var ask in new Action[] { () => _ = means["y"], () => _ = means.GetDraw(0, 0)["y"] })
            {
                var error = Assert.Throws<InvalidOperationException>(ask);
                Assert.Contains("'y'", error.Message, StringComparison.Ordinal);
                Assert.Contains(reason, error.Message, StringComparison.Ordinal);
            }

            Assert.Throws<KeyNotFoundException>(() => means["z"]);
            // A value can be simulated all the same.
            Assert.All(model.Simulate(prior, 2, token)["y"].Draws(), x => Assert.True(double.IsFinite(x)));

            // An update does the same. Without anything else to predict, the call itself gives the reason.
            var batch = prior.BeginUpdate();
            batch.Retain("center");
            batch.Outcome("next", distribution, 1);
            var updated = batch.Update(cancellationToken: token);
            Assert.Contains("'next'", Assert.Throws<InvalidOperationException>(() => batch.Predict(updated, token)).Message,
                StringComparison.Ordinal);
        }
    }

    [Fact]
    public void OneDrawWithoutAMeanLeavesOutTheResponse()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var freedom = model.Parameter("freedom", new LogNormal(1.5, 1));
        model.Outcome("y", new StudentT(freedom, 2, 3), 1);
        model.Outcome("z", new StudentT(1 + freedom, 2, 3), 1);
        var prior = model.SamplePrior(200, 1, token);
        Assert.InRange(prior["freedom"].Draws().Count(x => x <= 1), 1, 100);
        var means = model.Predict(prior, token);
        Assert.Throws<InvalidOperationException>(() => means["y"]);
        Assert.All(means["z"].Draws(), x => Assert.Equal(2, x));

        // An input that is not allowed is still an error, and not a missing mean.
        var bad = new Model();
        bad.Parameter("x", new Normal(0, 1));
        bad.Outcome("y", new StudentT(bad.Parameter("nu", new Normal(-5, 0.1)), 0, 1), 1);
        bad.Outcome("other", new Normal(0, 1), 1);
        Assert.Throws<ArithmeticException>(() => bad.Predict(bad.SamplePrior(3, 1, token), token));
    }

    [Fact]
    public void AMeanThatExistsIsTheLocation()
    {
        var token = TestContext.Current.CancellationToken;
        var valid = new Model();
        valid.Parameter("unused", new Normal(0, 1));
        valid.Outcome("y", new StudentT(Expr.Constant([1.01, 40]), 2, 3), 2);
        var means = valid.Predict(valid.SamplePrior(1, 1, token), token)["y"];
        Assert.Equal(2, means.Draws(0)[0]);
        Assert.Equal(2, means.Draws(1)[0]);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void AFitAndLeaveOneOutAgreeWithIntegration()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var location = model.Parameter("location", new Normal(0, 10));
        model.Observe("y", new StudentT(4, location, 0.7), s_data);
        var fit = model.Sample(new NutsOptions(61) { Chains = 4, Warmup = 500, Draws = 4000 }, cancellationToken: token);
        var all = Integrate(-1);
        var summary = fit["location"].Summary();
        var error = all.Sd / Math.Sqrt(summary.EffectiveSampleSize);
        Assert.InRange(Math.Abs(summary.Mean - all.Mean), 0, 5 * error);
        Assert.InRange(Math.Abs(summary.StandardDeviation - all.Sd), 0, 0.05 * all.Sd);
        // The value of 9.5 hardly moves the estimate. The mean of the data is 1.5.
        Assert.InRange(all.Mean, -0.5, 0.5);

        var loo = model.LogLikelihood(fit, "y", token).Loo(token);
        for (var i = 0; i < s_data.Length; i++)
        {
            Assert.InRange(Math.Abs(loo.Pointwise[i].Elpd - (all.LogMass - Integrate(i).LogMass)), 0, 0.03);
        }

        // The density with 4 degrees of freedom is (3/8) (1 + z²/4)^(-5/2).
        static (double LogMass, double Mean, double Sd) Integrate(int omitted)
        {
            double mass = 0, first = 0, second = 0;
            for (var x = -40.0; x <= 40; x += 0.001)
            {
                var log = -x * x / 200;
                for (var i = 0; i < s_data.Length; i++)
                {
                    var z = (s_data[i] - x) / 0.7;
                    log += i == omitted ? 0 : Math.Log(0.375 / 0.7) - (2.5 * Math.Log(1 + (z * z / 4)));
                }

                var weight = Math.Exp(log);
                mass += weight;
                first += weight * x;
                second += weight * x * x;
            }

            var mean = first / mass;
            return (Math.Log(mass), mean, Math.Sqrt((second / mass) - (mean * mean)));
        }
    }

    [Fact]
    public void AFitGivesTheSameDrawsForAnyNumberOfWorkers()
    {
        var token = TestContext.Current.CancellationToken;
        var random = new Philox(8, 0);
        var model = new Model();
        var location = model.Parameter("location", new StudentT(3, 0, 1));
        var scale = model.Parameter("scale", new HalfStudentT(3, 1));
        double[] data = [.. Enumerable.Range(0, 5000).Select(_ => Next(NormalDistribution.Standard.Sample(random), 4, random))];
        model.Observe("y", new StudentT(4, location, scale), data);
        AssertSameDraws(model, token);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AGroupSpreadCanHaveAHeavyTail(bool cauchy) =>
        CheckGroupSpread(cauchy ? new HalfCauchy(0.5) : new HalfStudentT(3, 0.5), TestContext.Current.CancellationToken);

    internal static void CheckInputNames(Func<Expr, RealDistribution> create)
    {
        var groups = Dimension.ForGroups(GroupIndex.Create(Series.Create(["a", "b", "c"], name: "site"), ["a", "b", "c"]));
        var data = Expr.Constant([0.2, 0.4, 0.6]);
        var model = new Model();
        model.Deterministic("grouped", create(model.Parameter("x", groups)).ObservedTerms(data), groups);
        var named = model.Parameter("named", new Dimension("site", ["a", "b", "c"]));
        Assert.Throws<ArgumentException>("dimension", () => model.Deterministic("reordered",
            create(named).ObservedTerms(data), new Dimension("site", ["c", "b", "a"])));
    }

    // A row can run on any thread, and a chain can too. The model needs enough rows to use several workers.
    internal static void AssertSameDraws(Model model, CancellationToken token)
    {
        Assert.True(model.Compile().RepaysWorkers);
        Posterior? first = null;
        foreach (var workers in new[] { 1, 3 })
        {
            var fit = model.Sample(new NutsOptions(5) { Chains = 2, Warmup = 20, Draws = 10, MaxDegreeOfParallelism = workers },
                cancellationToken: token);
            first ??= fit;
            Assert.All(first.Variables, variable => Assert.Equal(variable.Draws(), fit[variable.Name].Draws()));
        }
    }

    // The group effects use the prior as the same model built from separate parameters does.
    internal static void CheckGroupSpread(RealDistribution prior, CancellationToken token)
    {
        var groups = GroupIndex.Create(Series.Create(["a", "b", "a"], name: "school"), ["a", "b"]);
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [-1, 0, 1]).Build();
        var basic = new RegressionSpec(design, Response.Binomial([1, 2, 3], 5), Link.Logit);
        var spec = basic.WithVarying(groups, design, Covariance.Diagonal);
        var model = new Model();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
        var scales = GaussianGroupPrior.Diagonal(prior, new HalfNormal(1));
        model.Observe("y", spec, beta, varying: [model.GroupEffects("u", spec.Varying[0], scales)]);

        var hand = new Model();
        var population = hand.Coefficients("beta", design.Schema, new Normal(0, 1));
        var dimension = Dimension.ForGroups(groups);
        var spread = hand.Parameter("spread", prior);
        var first = spread * hand.Parameter("first", new Normal(0, 1), dimension);
        var second = hand.Parameter("other", new HalfNormal(1)) * hand.Parameter("second", new Normal(0, 1), dimension);
        var delta = Functions.ByRow(groups, first)
            + (Functions.ByRow(groups, second) * Functions.DesignColumn(design, design.Schema.Columns[1]));
        hand.Observe("y", basic, population, additionalPredictor: delta);
        double[] point = [0.4, 0.3, -0.8, 1.1, -0.2, 0.5, 0.9, -0.6];
        Assert.Equal(hand.Compile().Evaluate(point, new double[8]), model.Compile().Evaluate(point, new double[8]), 13);
        Assert.Equal(hand.SamplePrior(50, 4, token)["spread"].Draws(),
            model.SamplePrior(50, 4, token)["u.intercept.scale"].Draws());
        var fit = model.Sample(new NutsOptions(3) { Chains = 1, Warmup = 100, Draws = 20 }, cancellationToken: token);
        Assert.All(fit["u.intercept.scale"].Draws(), x => Assert.True(x > 0));
    }

    /// <summary>Divides a normal value by the root of a chi-squared one over its degrees of freedom.</summary>
    internal static double Next(double normal, double freedom, IRandomSource rng) =>
        normal / Math.Sqrt(Math.Exp(PositiveAndUnitPriorTests.NextLogGamma(rng, freedom / 2)) / (freedom / 2));
}
