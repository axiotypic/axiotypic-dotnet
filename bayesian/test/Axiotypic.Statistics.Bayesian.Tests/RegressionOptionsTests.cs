// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Reflection;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

public sealed class RegressionOptionsTests
{
    private static readonly NutsOptions s_short = new(7) { Chains = 1, Warmup = 20, Draws = 20 };
    private static readonly GaussianGroupPrior s_prior = GaussianGroupPrior.Diagonal(new HalfNormal(1));

    /// <summary>A regression with every optional input that its response accepts, and two new rows.</summary>
    private sealed record Case(RegressionSpec Spec, DesignMatrix Rows, Offset? Offset, int[] Trials, Expr? StandardDeviation)
    {
        public static Case Create(string response, bool grouped)
        {
            var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [-1, 0, 1]).Build();
            var spec = response switch
            {
                "binomial" => new RegressionSpec(design, Response.Binomial([1, 2, 3], 5), Link.Logit, Offset.Fixed([0.5, 0, -0.25])),
                "Poisson" => new RegressionSpec(design, Response.Poisson([1, 2, 3]), Link.Log, Offset.LogExposure([1d, 2, 3])),
                _ => new RegressionSpec(design, Response.Gaussian([0d, 1, 2]), Link.Identity),
            };
            if (grouped)
            {
                var groups = GroupIndex.Create(Series.Create(["B", "A", "B"], name: "school"), ["A", "B", "C"]);
                spec = spec.WithVarying(groups, new DesignMatrixBuilder(3).Intercept().Build());
            }

            ReadOnlyDataFrame frame = [ReadOnlySeries.Create([2d, -3], name: "x")];
            return new(spec, design.Schema.Transform(frame), response switch
            {
                "binomial" => Offset.Fixed([0.1, -0.2]),
                "Poisson" => Offset.LogExposure([2d, 5]),
                _ => null,
            }, response == "binomial" ? [10, 20] : [], response == "Gaussian" ? 1.5 : null);
        }

        public static GroupEffect ForNewRows(GroupEffect fitted) => ForNewRows(fitted, fitted.Design.Schema.Transform(2));

        public static GroupEffect ForNewRows(GroupEffect fitted, DesignMatrix local) =>
            fitted.ForRows(local, ((GroupIndex<string>)fitted.Block.Groups).Map(["C", "A"]));
    }

    /// <summary>Checks the density, its slope, the scores and both kinds of prediction, bit for bit.</summary>
    private static void AssertSame(Model expected, Model actual, string prefix = "")
    {
        var token = TestContext.Current.CancellationToken;
        var (left, right) = (expected.Compile(), actual.Compile());
        double[] point = [.. Enumerable.Range(0, left.CoordinateCount).Select(i => 0.3 * Math.Sin(i + 1))];
        var (slope, other) = (new double[point.Length], new double[point.Length]);
        Assert.Equal(left.Evaluate(point, slope), right.Evaluate(point, other));
        Assert.Equal(slope, other);
        Assert.NotEqual(0, slope[0]);

        var fit = expected.Sample(s_short, cancellationToken: token);
        var fitted = actual.Sample(s_short, cancellationToken: token);
        Assert.Equal(Scores(expected, fit), Scores(actual, fitted));

        foreach (var name in new[] { prefix + "y", prefix + "next" })
        {
            Assert.Equal(expected.PredictExpectedResponse(fit, token)[name].Draws(0),
                actual.PredictExpectedResponse(fitted, token)[name].Draws(0));
            Assert.Equal(expected.Simulate(fit, 11, token)[name].Draws(1), actual.Simulate(fitted, 11, token)[name].Draws(1));
        }

        double[] Scores(Model model, Posterior draws)
        {
            var scores = model.LogLikelihood(draws, prefix + "y", token).AsTensorSpan();
            var values = new double[scores.FlattenedLength];
            scores.FlattenTo(values);
            return values;
        }
    }

    [Theory]
    [InlineData("binomial", false)]
    [InlineData("binomial", true)]
    [InlineData("Poisson", false)]
    [InlineData("Poisson", true)]
    [InlineData("Gaussian", false)]
    [InlineData("Gaussian", true)]
    public void OptionsGiveTheLikelihoodAndPredictionsOfTheNamedArguments(string response, bool grouped)
    {
        var data = Case.Create(response, grouped);
        AssertSame(Build(false, false), Build(true, false));
        AssertSame(Build(false, true), Build(true, true), "site.");

        Model Build(bool options, bool scoped)
        {
            var model = new Model();
            var scope = scoped ? model.Scope("site") : model.Root;
            var beta = scope.Coefficients("beta", data.Spec.Design.Schema, new Normal(0, 1));
            var shift = scope.Parameter("shift", new Normal(0, 1));
            GroupEffect[] effects = grouped ? [scope.GroupEffects("school", data.Spec.Varying[0], s_prior)] : [];
            var next = Array.ConvertAll(effects, Case.ForNewRows);
            var observed = new RegressionObservationOptions
            {
                StandardDeviation = data.StandardDeviation,
                AdditionalPredictor = shift,
                Varying = effects,
            };
            var future = new RegressionOutcomeOptions
            {
                Offset = data.Offset,
                Trials = data.Trials,
                StandardDeviation = data.StandardDeviation,
                AdditionalPredictor = shift,
                Varying = next,
            };
            switch (options, scoped)
            {
                case (true, true):
                    scope.ObserveWithOptions("y", data.Spec, beta, observed);
                    scope.OutcomeWithOptions("next", data.Spec, data.Rows, beta, future);
                    break;
                case (true, false):
                    model.ObserveWithOptions("y", data.Spec, beta, observed);
                    model.OutcomeWithOptions("next", data.Spec, data.Rows, beta, future);
                    break;
                case (false, true):
                    scope.Observe("y", data.Spec, beta, data.StandardDeviation, shift, effects);
                    scope.Outcome("next", data.Spec, data.Rows, beta, data.Offset, data.Trials, data.StandardDeviation, shift, next);
                    break;
                default:
                    model.Observe("y", data.Spec, beta, data.StandardDeviation, shift, effects);
                    model.Outcome("next", data.Spec, data.Rows, beta, data.Offset, data.Trials, data.StandardDeviation, shift, next);
                    break;
            }

            return model;
        }
    }

    [Theory]
    [InlineData("binomial")]
    [InlineData("Poisson")]
    [InlineData("Gaussian")]
    public void OptionsGiveTheUpdateOfTheNamedArguments(string response)
    {
        var token = TestContext.Current.CancellationToken;
        var data = Case.Create(response, false);
        var model = new Model();
        model.Coefficients("beta", data.Spec.Design.Schema, new Normal(0, 1));
        model.Parameter("shift", new Normal(0, 1));
        var source = model.SamplePrior(50, 3, token);
        var (named, grouped) = (source.BeginUpdate(), source.BeginUpdate());

        named.Observe("y", data.Spec, named.FittedCoefficients("beta"), data.StandardDeviation, named.Fitted("shift"));
        named.Outcome("next", data.Spec, data.Rows, named.FittedCoefficients("beta"), data.Offset, data.Trials,
            data.StandardDeviation, named.Fitted("shift"));
        grouped.ObserveWithOptions("y", data.Spec, grouped.FittedCoefficients("beta"),
            new() { StandardDeviation = data.StandardDeviation, AdditionalPredictor = grouped.Fitted("shift") });
        grouped.OutcomeWithOptions("next", data.Spec, data.Rows, grouped.FittedCoefficients("beta"), new()
        {
            Offset = data.Offset,
            Trials = data.Trials,
            StandardDeviation = data.StandardDeviation,
            AdditionalPredictor = grouped.Fitted("shift"),
        });

        named.RetainAll();
        grouped.RetainAll();
        var (expected, actual) = (named.Update(seed: 5, cancellationToken: token), grouped.Update(seed: 5, cancellationToken: token));
        Assert.Equal(expected.Weights(), actual.Weights());
        Assert.NotEqual(expected.Weights()[0], expected.Weights()[1]);
        Assert.Equal(named.PredictExpectedResponse(expected, token)["next"].Draws(1),
            grouped.PredictExpectedResponse(actual, token)["next"].Draws(1));
        Assert.Equal(named.Simulate(expected, 6, token)["next"].Draws(0), grouped.Simulate(actual, 6, token)["next"].Draws(0));
    }

    // Each call compiles against the optional arguments. An overload with options would take over the ones that pass null
    // or default, and would then refuse the null.
    [Fact]
    public void OmittedNullAndDefaultArgumentsStillMeanNothingToAdd()
    {
        var data = Case.Create("binomial", false);
        var spec = new RegressionSpec(data.Spec.Design, data.Spec.Response, data.Spec.Link);
        int[] array = [10, 20];
        ReadOnlySpan<int> span = array;
        var reference = Declare((m, b) => m.ObserveWithOptions("y", spec, b, new()),
            (m, b) => m.OutcomeWithOptions("next", spec, data.Rows, b, new() { Trials = [10, 20] }));

        Action<Model, CoefficientExpr>[] observations =
        [
            (m, b) => m.Observe("y", spec, b),
            (m, b) => m.Observe("y", spec, b, null),
            (m, b) => m.Observe("y", spec, b, default),
            (m, b) => m.Observe("y", spec, b, null, null, null),
            (m, b) => m.Observe("y", spec, b, default, default, default),
            (m, b) => m.Observe("y", spec, b, standardDeviation: null, additionalPredictor: default, varying: []),
            (m, b) => m.Root.Observe("y", spec, b, null),
            (m, b) => m.ObserveWithOptions("y", spec, b, new RegressionObservationOptions { Varying = [] }),
        ];
        Action<Model, CoefficientExpr>[] outcomes =
        [
            (m, b) => m.Outcome("next", spec, data.Rows, b, trials: [10, 20]),
            (m, b) => m.Outcome("next", spec, data.Rows, b, null, array),
            (m, b) => m.Outcome("next", spec, data.Rows, b, default, array.AsSpan(), default, default, default),
            (m, b) => m.Outcome("next", spec, data.Rows, b, varying: null, trials: (ReadOnlySpan<int>)array, offset: null),
            (m, b) => m.Root.Outcome("next", spec, data.Rows, b, null, [10, 20]),
            (m, b) => m.OutcomeWithOptions("next", spec, data.Rows, b, new() { Trials = array }),
            (m, b) => m.OutcomeWithOptions("next", spec, data.Rows, b, new() { Trials = [.. array.AsSpan()] }),
            (m, b) => m.OutcomeWithOptions("next", spec, data.Rows, b, new() { Trials = new List<int> { 10, 20 } }),
        ];
        foreach (var (observe, outcome) in observations.Zip(outcomes))
        {
            AssertSame(reference, Declare(observe, outcome));
        }

        // A lambda cannot capture a span, so this call stands alone.
        var model = new Model();
        var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
        model.Observe("y", spec, beta);
        model.Outcome("next", spec, data.Rows, beta, null, span);
        AssertSame(reference, model);

        // A Poisson prediction takes no trials, so null and default are valid in every position.
        var poisson = new RegressionSpec(data.Spec.Design, Response.Poisson([1, 2, 3]), Link.Log);
        var plain = DeclarePoisson((m, b) => m.OutcomeWithOptions("next", poisson, data.Rows, b, new()));
        AssertSame(plain, DeclarePoisson((m, b) => m.Outcome("next", poisson, data.Rows, b)));
        AssertSame(plain, DeclarePoisson((m, b) => m.Outcome("next", poisson, data.Rows, b, null)));
        AssertSame(plain, DeclarePoisson((m, b) => m.Outcome("next", poisson, data.Rows, b, default)));
        AssertSame(plain, DeclarePoisson((m, b) => m.Outcome("next", poisson, data.Rows, b, null, default, null, null, null)));

        Model Declare(Action<Model, CoefficientExpr> observe, Action<Model, CoefficientExpr> outcome)
        {
            var model = new Model();
            var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
            observe(model, beta);
            outcome(model, beta);
            return model;
        }

        Model DeclarePoisson(Action<Model, CoefficientExpr> outcome)
        {
            var model = new Model();
            var beta = model.Coefficients("beta", poisson.Design.Schema, new Normal(0, 1));
            model.Observe("y", poisson, beta);
            outcome(model, beta);
            return model;
        }
    }

    [Fact]
    public void TheOptionsKeepTheirOwnCopyOfEachList()
    {
        var data = Case.Create("binomial", true);
        var model = new Model();
        var effect = model.GroupEffects("school", data.Spec.Varying[0], s_prior);
        int[] trials = [10, 20];
        List<GroupEffect> effects = [effect];
        var observed = new RegressionObservationOptions { Varying = effects };
        var future = new RegressionOutcomeOptions { Trials = trials, Varying = effects };
        var copy = future with { AdditionalPredictor = 1 };
        trials[0] = 99;
        effects.Clear();

        Assert.Equal([10, 20], future.Trials);
        Assert.Equal([10, 20], copy.Trials);
        Assert.Same(effect, Assert.Single(observed.Varying));
        Assert.Same(effect, Assert.Single(future.Varying));
        Assert.Throws<NotSupportedException>(() => ((IList<int>)future.Trials)[0] = 1);
        Assert.Throws<NotSupportedException>(() => ((IList<GroupEffect>)observed.Varying)[0] = effect);
        Assert.Null(future.AdditionalPredictor);

        int[] counts = [3, 4];
        var update = new RegressionUpdateOutcomeOptions { Trials = counts };
        counts[0] = 99;
        Assert.Equal([3, 4], update.Trials);
        Assert.Equal([3, 4], (update with { AdditionalPredictor = 1 }).Trials);
        Assert.Throws<NotSupportedException>(() => ((IList<int>)update.Trials)[0] = 1);
    }

    [Fact]
    public void TheModelCopiesTheTrialsOnceWithOrWithoutOptions()
    {
        const int Rows = 20_000;
        var design = new DesignMatrixBuilder(Rows).Intercept().Build();
        var trials = Enumerable.Repeat(5, Rows).ToArray();
        var spec = new RegressionSpec(design, Response.Binomial(new int[Rows], 5), Link.Logit);
        var options = new RegressionOutcomeOptions { Trials = trials };
        var named = AllocationCounter.Allocated(Prepare, m => Declare(m, false));
        var grouped = AllocationCounter.Allocated(Prepare, m => Declare(m, true));

        // Another copy would add 80,000 bytes.
        Assert.InRange(named, Rows * sizeof(int), long.MaxValue);
        Assert.InRange(grouped - named, -1_000, 1_000);

        (Model Model, CoefficientExpr Beta) Prepare()
        {
            var model = new Model();
            return (model, model.Coefficients("beta", design.Schema, new Normal(0, 1)));
        }

        object Declare((Model Model, CoefficientExpr Beta) target, bool grouped)
        {
            if (grouped)
            {
                target.Model.OutcomeWithOptions("next", spec, design, target.Beta, options);
            }
            else
            {
                target.Model.Outcome("next", spec, design, target.Beta, trials: trials);
            }

            return target.Model;
        }
    }

    [Fact]
    public void ANullListOrNullOptionsAreRefused()
    {
        var data = Case.Create("Poisson", false);
        var model = new Model();
        var beta = model.Coefficients("beta", data.Spec.Design.Schema, new Normal(0, 1));
        Assert.Throws<ArgumentNullException>("Varying", () => new RegressionObservationOptions { Varying = null! });
        Assert.Throws<ArgumentNullException>("Varying", () => new RegressionOutcomeOptions { Varying = null! });
        Assert.Throws<ArgumentNullException>("Trials", () => new RegressionOutcomeOptions { Trials = null! });
        Assert.Throws<ArgumentNullException>("Trials", () => new RegressionUpdateOutcomeOptions { Trials = null! });
        Assert.Throws<ArgumentNullException>("options", () => model.ObserveWithOptions("y", data.Spec, beta, null!));
        Assert.Throws<ArgumentNullException>("options", () => model.Root.ObserveWithOptions("y", data.Spec, beta, null!));
        Assert.Throws<ArgumentNullException>("options", () => model.OutcomeWithOptions("y", data.Spec, data.Rows, beta, null!));

        var update = model.SamplePrior(2, 1, TestContext.Current.CancellationToken).BeginUpdate();
        var fitted = update.FittedCoefficients("beta");
        Assert.Throws<ArgumentNullException>("options", () => update.ObserveWithOptions("y", data.Spec, fitted, null!));
        Assert.Throws<ArgumentNullException>("options", () => update.OutcomeWithOptions("y", data.Spec, data.Rows, fitted, null!));
    }

    [Theory]
    [InlineData("binomial")]
    [InlineData("Poisson")]
    [InlineData("Gaussian")]
    public void AnErrorNamesTheSettingAndLeavesTheModelUnchanged(string response)
    {
        var data = Case.Create(response, true);
        var (spec, rows) = (data.Spec, data.Rows);
        var model = new Model();
        var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
        var effect = model.GroupEffects("school", spec.Varying[0], s_prior);
        var observed = new RegressionObservationOptions { StandardDeviation = data.StandardDeviation, Varying = [effect] };
        var future = new RegressionOutcomeOptions
        {
            Offset = data.Offset,
            Trials = data.Trials,
            StandardDeviation = data.StandardDeviation,
            Varying = [Case.ForNewRows(effect)],
        };
        var before = model.Compile();
        var tooLong = Expr.Constant([1, 2, 3, 4]);
        var foreign = new Model().Parameter("other", new Normal(0, 1));

        Refuses<ArgumentException>("options.AdditionalPredictor", observed with { AdditionalPredictor = tooLong },
            future with { AdditionalPredictor = tooLong });
        Refuses<ArgumentException>("options.AdditionalPredictor", observed with { AdditionalPredictor = foreign },
            future with { AdditionalPredictor = foreign });
        Refuses<ArgumentException>("options.Varying", observed with { Varying = [effect, effect] },
            future with { Varying = [effect, effect] });
        Refuses<ArgumentException>("options.Varying", observed with { Varying = [null!] }, future with { Varying = [effect] });
        Assert.Throws<InvalidOperationException>(() => model.ObserveWithOptions("y", spec, beta, observed with { Varying = [] }));
        Assert.Throws<InvalidOperationException>(
            () => model.OutcomeWithOptions("y", spec, rows, beta, future with { Varying = [] }));
        if (response == "Gaussian")
        {
            Refuses<ArgumentNullException>("options.StandardDeviation", observed with { StandardDeviation = null },
                future with { StandardDeviation = null });
            Refuses<ArgumentOutOfRangeException>("options.StandardDeviation", observed with { StandardDeviation = -1 },
                future with { StandardDeviation = -1 });
            Refuses<ArgumentException>("options.StandardDeviation", observed with { StandardDeviation = tooLong },
                future with { StandardDeviation = tooLong });
        }
        else
        {
            Refuses<ArgumentException>("options.StandardDeviation", observed with { StandardDeviation = 1 },
                future with { StandardDeviation = 1 });
        }

        foreach (var trials in response == "binomial" ? [[], [1], [1, -1], [1, 2, 3]] : new int[][] { [1, 2] })
        {
            Refuses<ArgumentException>("options.Trials", null, future with { Trials = trials });
        }

        Offset?[] offsets = response switch
        {
            "binomial" => [null, Offset.LogExposure([1d, 2]), Offset.Fixed([1]), Offset.Fixed([1, 2, 3])],
            "Poisson" => [null, Offset.Fixed([1, 2]), Offset.LogExposure([1d])],
            _ => [Offset.Fixed([1, 2])],
        };
        foreach (var offset in offsets)
        {
            Refuses<ArgumentException>("options.Offset", null, future with { Offset = offset });
        }

        Assert.Throws<ArgumentException>("name", () => model.ObserveWithOptions("beta", spec, beta, observed));
        Assert.Throws<ArgumentException>("name", () => model.OutcomeWithOptions(" ", spec, rows, beta, future));

        // No failure changed the density, added a prediction or used up the name.
        var point = Enumerable.Repeat(0.25, before.CoordinateCount).ToArray();
        var slope = new double[point.Length];
        Assert.Equal(before.Evaluate(point, slope), model.Compile().Evaluate(point, slope));
        var draws = model.SamplePrior(2, 1, TestContext.Current.CancellationToken);
        Assert.Throws<InvalidOperationException>(() => model.Simulate(draws, 2, TestContext.Current.CancellationToken));
        model.ObserveWithOptions("y", spec, beta, observed);
        model.OutcomeWithOptions("next", spec, rows, beta, future);

        void Refuses<T>(string setting, RegressionObservationOptions? first, RegressionOutcomeOptions second) where T : ArgumentException
        {
            if (first is not null)
            {
                Assert.Throws<T>(setting, () => model.ObserveWithOptions("y", spec, beta, first));
            }

            Assert.Throws<T>(setting, () => model.OutcomeWithOptions("y", spec, rows, beta, second));
        }
    }

    [Theory]
    [InlineData("binomial")]
    [InlineData("Poisson")]
    [InlineData("Gaussian")]
    public void AnErrorInAnUpdateNamesTheSettingAndLeavesTheNameAvailable(string response)
    {
        var data = Case.Create(response, false);
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Coefficients("beta", data.Spec.Design.Schema, new Normal(0, 1));
        var draws = model.SamplePrior(5, 1, token);
        var update = draws.BeginUpdate();
        var beta = update.FittedCoefficients("beta");
        var observed = new RegressionUpdateObservationOptions { StandardDeviation = data.StandardDeviation };
        var future = new RegressionUpdateOutcomeOptions
        {
            Offset = data.Offset,
            Trials = data.Trials,
            StandardDeviation = data.StandardDeviation,
        };
        var tooLong = Expr.Constant([1, 2, 3, 4]);

        Assert.Throws<ArgumentException>("options.AdditionalPredictor",
            () => update.ObserveWithOptions("y", data.Spec, beta, observed with { AdditionalPredictor = tooLong }));
        Refuses("options.AdditionalPredictor", future with { AdditionalPredictor = tooLong });
        Assert.Throws<ArgumentException>("options.StandardDeviation",
            () => update.ObserveWithOptions("y", data.Spec, beta, observed with { StandardDeviation = tooLong }));
        Refuses("options.StandardDeviation", future with { StandardDeviation = tooLong });
        Refuses("options.Trials", future with { Trials = [1, 2, 3] });
        Refuses("options.Offset", future with { Offset = Offset.Fixed([1]) });

        update.ObserveWithOptions("y", data.Spec, beta, observed);
        update.OutcomeWithOptions("next", data.Spec, data.Rows, beta, future);
        var expected = draws.BeginUpdate();
        var original = expected.FittedCoefficients("beta");
        expected.Observe("y", data.Spec, original, data.StandardDeviation);
        expected.RetainAll();
        update.RetainAll();
        Assert.Equal(expected.Update(seed: 2, cancellationToken: token).Weights(),
            update.Update(seed: 2, cancellationToken: token).Weights());

        void Refuses(string setting, RegressionUpdateOutcomeOptions options) => Assert.Throws<ArgumentException>(setting,
            () => update.OutcomeWithOptions("next", data.Spec, data.Rows, beta, options));
    }

    [Fact]
    public void AnUpdateAddsFittedGroupEffectsAsAnAdditionalPredictor()
    {
        var data = Case.Create("Poisson", true);
        var population = new RegressionSpec(data.Spec.Design, data.Spec.Response, data.Spec.Link, data.Spec.Offset);
        var model = new Model();
        var original = model.Coefficients("beta", data.Spec.Design.Schema, new Normal(0, 1));
        var effect = model.GroupEffects("school", data.Spec.Varying[0], s_prior);
        var token = TestContext.Current.CancellationToken;
        var draws = model.SamplePrior(5, 1, token);
        var update = draws.BeginUpdate();
        var beta = update.FittedCoefficients("beta");

        // A specification with varying blocks needs group effects, which an update cannot take.
        Assert.Throws<InvalidOperationException>(() => update.ObserveWithOptions("y", data.Spec, beta, new()));
        Assert.Throws<InvalidOperationException>(
            () => update.OutcomeWithOptions("y", data.Spec, data.Rows, beta, new() { Offset = data.Offset }));

        // Adding the fitted deviations by row, as the documentation says, gives the means of the original model.
        model.Outcome("rate", data.Spec, data.Spec.Design, original, data.Spec.Offset, varying: [effect]);
        update.OutcomeWithOptions("rate", population, data.Spec.Design, beta, new()
        {
            Offset = data.Spec.Offset,
            AdditionalPredictor = Functions.ByRow(data.Spec.Varying[0].Groups, update.Fitted("school.intercept.effect")),
        });
        var expected = model.PredictExpectedResponse(draws, token)["rate"];
        var actual = update.PredictExpectedResponse(draws, token)["rate"];
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(expected.Draws(i), actual.Draws(i));
        }
    }

    [Fact]
    public void AnUpdateAddsAFittedSlopeTimesThePredictorOfEachRow()
    {
        var token = TestContext.Current.CancellationToken;
        var data = Case.Create("Poisson", false);
        var (population, groups) = (data.Spec, GroupIndex.Create(Series.Create(["B", "A", "B"], name: "school"), ["A", "B", "C"]));
        var spec = population.WithVarying(groups, population.Design, Covariance.Diagonal);
        var model = new Model();
        var beta = model.Coefficients("beta", population.Design.Schema, new Normal(0, 1));
        var prior = GaussianGroupPrior.Diagonal(new HalfNormal(1), new HalfNormal(1));
        var effect = model.GroupEffects("school", spec.Varying[0], prior);
        var draws = model.SamplePrior(5, 1, token);
        model.Outcome("rate", spec, data.Rows, beta, data.Offset, varying: [Case.ForNewRows(effect, data.Rows)]);

        // As the documentation says: look up each column, multiply the slope by its predictor and add.
        var schools = groups.Map(["C", "A"]);
        var update = draws.BeginUpdate();
        var intercept = Functions.ByRow(schools, update.Fitted("school.intercept.effect"));
        var slope = Functions.ByRow(schools, update.Fitted("school.slope.effect"));
        update.OutcomeWithOptions("rate", population, data.Rows, update.FittedCoefficients("beta"), new()
        {
            Offset = data.Offset,
            AdditionalPredictor = intercept + (slope * Functions.DesignColumn(data.Rows, draws["school.slope.effect"].EffectColumn!)),
        });
        var expected = model.PredictExpectedResponse(draws, token)["rate"];
        var actual = update.PredictExpectedResponse(draws, token)["rate"];
        for (var i = 0; i < 2; i++)
        {
            Assert.Equal(expected.Draws(i), actual.Draws(i));
        }
    }

    [Fact]
    public void TheBuildersAndTheOptionsUseTheSameNamesInTheSameOrder()
    {
        foreach (var (method, options, updateOptions) in new[]
        {
            (nameof(Model.Observe), typeof(RegressionObservationOptions), typeof(RegressionUpdateObservationOptions)),
            (nameof(Model.Outcome), typeof(RegressionOutcomeOptions), typeof(RegressionUpdateOutcomeOptions)),
        })
        {
            var expected = Names(typeof(Model), method, false);
            Assert.Equal(expected, Names(typeof(ModelScope), method, false));
            // An update takes no group effects, and they come last.
            Assert.Equal(expected.SkipLast(1), Names(typeof(UpdateModel), method, false));
            Assert.Equal("varying", expected[^1]);

            var settings = Settings(options);
            Assert.Equal(expected[^settings.Length..], settings);
            Assert.Equal(settings.SkipLast(1), Settings(updateOptions));
            // Neither type converts to the other, so the compiler refuses the options of a model in an update.
            Assert.False(options.IsAssignableTo(updateOptions) || updateOptions.IsAssignableTo(options));
            foreach (var (builder, type) in new[]
            {
                (typeof(Model), options), (typeof(ModelScope), options), (typeof(UpdateModel), updateOptions),
            })
            {
                Assert.Equal([.. expected[..^settings.Length], "options"], Names(builder, method + "WithOptions", true));
                Assert.Equal(type, Parameters(builder, method + "WithOptions", true)[^1].ParameterType);
            }
        }

        static string[] Settings(Type options) =>
            [.. options.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Select(property => char.ToLowerInvariant(property.Name[0]) + property.Name[1..])];

        static string[] Names(Type builder, string method, bool options) =>
            [.. Parameters(builder, method, options).Select(parameter => parameter.Name!)];

        static ParameterInfo[] Parameters(Type builder, string method, bool options) => Assert.Single(builder.GetMethods(),
            m => m.Name == method && m.GetParameters()[1].ParameterType == typeof(RegressionSpec)
                && (m.GetParameters()[^1].Name == "options") == options).GetParameters();
    }
}
