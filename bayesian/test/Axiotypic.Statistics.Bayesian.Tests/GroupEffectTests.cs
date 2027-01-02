// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

namespace Axiotypic.Statistics.Bayesian;

public sealed class GroupEffectTests
{
    private static GroupIndex<string> Groups() =>
        GroupIndex.Create(Series.Create(["B", "A", "B"], name: "school"), ["A", "B", "C"]);

    [Fact]
    public void FittedDimensionsDistinguishEqualLengthsAndSurviveDeterministicAndUpdate()
    {
        var groups = Groups();
        var model = new Model();
        var sd = model.Parameter("sd", new HalfNormal(1));
        var z = model.Parameter("z", new Normal(0, 1), Dimension.ForGroups(groups));
        var effect = model.Deterministic("effect", sd * z);
        Assert.Throws<ArgumentException>(() => Functions.ByRow(Groups(), effect));
        Assert.Throws<ArgumentException>(() => Functions.ByRow(groups, Expr.Constant([1d, 2, 3])));
        var other = model.Parameter("other", new Normal(0, 1), Dimension.ForGroups(Groups()));
        Assert.Throws<ArgumentException>(() => Expr.Add(effect, other));
        var token = TestContext.Current.CancellationToken;
        var prior = model.SamplePrior(16, 143, token);
        Assert.Same(groups, prior["effect"].Dimension!.Groups);
        var next = prior.BeginUpdate();
        var selected = Functions.ByRow(groups.Map(["C", "A", "C"]), next.Retain("effect"));
        next.Outcome("next", new Normal(selected, 1), 3);
        next.Observe("extra", new Normal(selected, 1), [0d, 0, 0]);
        var draws = next.Update(1, 14, cancellationToken: token);
        var predicted = next.PredictExpectedResponse(draws, token);
        Assert.Equal(prior["effect"].Draws(2), predicted["next"].Draws(0));
        Assert.Equal(prior["effect"].Draws(0), predicted["next"].Draws(1));
        Assert.Equal(prior["effect"].Draws(2), predicted["next"].Draws(2));
    }

    [Fact]
    public void GaussianFitConditionsOnReorderedSchoolsAndReplicatesRows()
    {
        var token = TestContext.Current.CancellationToken;
        var groups = Groups();
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [-1, 0, 1]).Build();
        var spec = new RegressionSpec(design, Response.Gaussian([0d, 1, 2]), Link.Identity, Offset.Fixed([2d, 0, -1]))
            .WithVarying(groups, design);
        var model = new Model();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
        var prior = GaussianGroupPrior.Correlated([new HalfNormal(1), new HalfNormal(0.5)], CorrelationPrior.Lkj(2));
        var u = model.GroupEffects("school", spec.Varying[0], prior);
        model.Observe("score", spec, beta, varying: [u], standardDeviation: 1);
        ReadOnlyDataFrame frame = [ReadOnlySeries.Create([2d, 0, 2], name: "x")];
        var rows = design.Schema.Transform(frame);
        var remapped = u.ForRows(rows, groups.Map(["A", "B", "A"]));
        Assert.Throws<ArgumentException>(() => spec.PredictMean(rows, beta, varying: [u], offset: Offset.Fixed([1d, 0, 1])));
        var wrongAge = u.ForRows(design, groups.Map(["A", "B", "A"]));
        Assert.Throws<ArgumentException>(() => spec.PredictMean(rows, beta, varying: [wrongAge], offset: Offset.Fixed([1d, 0, 1])));
        model.Outcome("future", spec, rows, beta, varying: [remapped], offset: Offset.Fixed([1d, 0, 1]), standardDeviation: 1);

        var target = model.Compile();
        var fit = target.Sample(new NutsOptions(175) { Warmup = 150, Draws = 80, Chains = 2 }, cancellationToken: token);
        var predicted = target.PredictExpectedResponse(fit, token);
        var simulated = target.Simulate(fit, 532, token);
        var terms = target.LogLikelihood(fit, "score", token).AsTensorSpan();
        Assert.Equal(predicted["future"].Draws(0), predicted["future"].Draws(2));
        Assert.NotEqual(simulated["future"].Draws(0), simulated["future"].Draws(2));
        Assert.Same(groups, fit["school.intercept.effect"].Dimension!.Groups);
        for (var c = 0; c < fit.Chains; c++)
        {
            for (var d = 0; d < fit.Draws; d++)
            {
                var draw = fit.GetDraw(c, d);
                var b0 = draw["beta", 0];
                var b1 = draw["beta", 1];
                // Evaluate the population and school terms separately, then add the offset last.
                var schoolA = draw["school.intercept.effect", 0] + 2 * draw["school.slope.effect", 0];
                var future = b0 + 2 * b1 + schoolA + 1;
                Assert.Equal(future, predicted.GetDraw(c, d)["future", 0]);
                var schoolB = draw["school.intercept.effect", 1] - draw["school.slope.effect", 1];
                var mean = b0 - b1 + schoolB + 2;
                Assert.Equal(mean, predicted.GetDraw(c, d)["score", 0]);
                Assert.Equal(-0.5 * (Math.Log(2 * Math.PI) + mean * mean), terms[c, d, 0]);
            }
        }
    }

    [Fact]
    public void CrossedInterceptAndSlopeAddBeforePoissonLinkIncludingSingleGroupAndExposure()
    {
        var x = Series.Create([-1d, 0, 1], name: "x");
        var school = Series.Create([1, 1, 1], name: "school");
        var site = Series.Create([2, 1, 2], name: "site");
        var terms = Intercept + Varying(Intercept, school, levels: [1]) + Varying(Effect(x), site, levels: [1, 2]);
        var spec = Poisson(Series.Create([1, 2, 3], name: "y")).On(terms, offset: Offset.LogExposure([1d, 2, 3]));
        var model = new Model();
        var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
        var prior = GaussianGroupPrior.Diagonal(new HalfNormal(0.3));
        var a = model.GroupEffects("a", spec.Varying[0], prior);
        var b = model.GroupEffects("b", spec.Varying[1], prior);
        Assert.Throws<ArgumentException>(() => model.Observe("y", spec, beta, varying: [a]));
        Assert.Throws<ArgumentException>(() => model.Observe("y", spec, beta, varying: [b, a]));
        Assert.Throws<ArgumentException>(() => model.Observe("y", spec, beta, varying: [a, a]));
        model.Observe("y", spec, beta, varying: [a, b]);
        var token = TestContext.Current.CancellationToken;
        var draws = model.SamplePrior(50, 392, token);
        var predictions = model.PredictExpectedResponse(draws, token);
        for (var d = 0; d < draws.Draws; d++)
        {
            var sample = draws.GetDraw(0, d);
            var intercept = sample["beta"] + sample["a.intercept.effect"];
            var slope = sample["b.slope.effect", 1];
            var predicted = predictions.GetDraw(0, d);
            Assert.Equal(Math.Exp(intercept - slope), predicted["y", 0], 11);
            Assert.Equal(2 * Math.Exp(intercept), predicted["y", 1], 11);
            Assert.Equal(3 * Math.Exp(intercept + slope), predicted["y", 2], 11);
        }
    }

    [Fact]
    public void ExplicitRebindingCanKeepTheOriginalInterceptAndMembership()
    {
        var groups = Groups();
        var population = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [-1, 0, 1]).Build();
        var local = new DesignMatrixBuilder(3).Intercept().Build();
        var spec = new RegressionSpec(population, Response.Gaussian([0d, 1, 2]), Link.Identity)
            .WithVarying(groups, local);
        var model = new Model();
        var beta = model.Coefficients("beta", population.Schema, new Normal(0, 1));
        var u = model.GroupEffects("school", spec.Varying[0], GaussianGroupPrior.Diagonal(new HalfNormal(1)));
        model.Observe("y", spec, beta, varying: [u], standardDeviation: 1);
        ReadOnlyDataFrame frame = [ReadOnlySeries.Create([1d, 1, 1], name: "x")];
        var rows = population.Schema.Transform(frame);
        Assert.Throws<ArgumentException>(() => spec.PredictMean(rows, beta, varying: [u]));
        var mapped = u.ForRows(u.Block.Design, u.Block.Groups);
        model.Deterministic("mean", spec.PredictMean(rows, beta, varying: [mapped]));
        model.Outcome("future", spec, rows, beta, varying: [mapped], standardDeviation: 1);
        var token = TestContext.Current.CancellationToken;
        var draws = model.SamplePrior(10, 491, token);
        var expected = model.PredictExpectedResponse(draws, token);
        Assert.Equal(draws["mean"].Draws(0), expected["future"].Draws(0));
        Assert.Equal(expected["y"].Draws(2), expected["future"].Draws(0));
        Assert.Throws<ArgumentException>(() => spec.PredictMean(rows, beta, varying: [u]));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GroupEffectsAndYourOwnDeviationsBothEnterThePredictor(bool counts)
    {
        var groups = Groups();
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [-1, 0, 1]).Build();
        var population = counts
            ? new RegressionSpec(design, Response.Binomial([1, 2, 3], 5), Link.Logit, Offset.Fixed([0.5, 0, -0.25]))
            : new RegressionSpec(design, Response.Gaussian([0d, 1, 2]), Link.Identity, Offset.Fixed([0.5, 0, -0.25]));
        var spec = population.WithVarying(groups, design);
        Expr? sd = counts ? null : 1;
        int[] trials = counts ? [5, 5, 5] : [];
        var together = Build(true);
        var byHand = Build(false);
        double[] point = [.. Enumerable.Range(0, together.CoordinateCount).Select(i => 0.3 * Math.Sin(i + 1))];
        var gradient = new double[point.Length];
        var expected = new double[point.Length];
        Assert.Equal(byHand.Evaluate(point, expected), together.Evaluate(point, gradient), 12);
        for (var i = 0; i < point.Length; i++)
        {
            Assert.Equal(expected[i], gradient[i], 12);
        }

        var token = TestContext.Current.CancellationToken;
        var means = together.PredictExpectedResponse(together.SamplePrior(10, 3, token), token);
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(means["y"].Draws(i), means["next"].Draws(i));
        }

        CompiledModel Build(bool one)
        {
            var model = new Model();
            var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
            var shift = model.Parameter("shift", new Normal(0, 1), new Dimension("row", 3));
            var u = model.GroupEffects("school", spec.Varying[0],
                GaussianGroupPrior.Correlated([new HalfNormal(1), new HalfNormal(0.5)], CorrelationPrior.Lkj(2)));
            if (one)
            {
                // A list works as well as a collection expression.
                List<GroupEffect> effects = [u];
                model.Observe("y", spec, beta, sd, additionalPredictor: shift, varying: effects);
                model.Outcome("next", spec, design, beta, spec.Offset, trials, sd, additionalPredictor: shift, varying: effects);
            }
            else
            {
                model.Observe("y", population, beta, sd, additionalPredictor: u.Contribution + shift);
            }

            return model.Compile();
        }
    }

    [Theory]
    [InlineData("binomial", false)]
    [InlineData("binomial", true)]
    [InlineData("Poisson", false)]
    [InlineData("Poisson", true)]
    [InlineData("Gaussian", false)]
    [InlineData("Gaussian", true)]
    public void ARecordedMeanIncludesTheSameDeviationsAsTheResponse(string response, bool grouped)
    {
        var groups = Groups();
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [-1, 0, 1]).Build();
        var spec = response switch
        {
            "binomial" => new RegressionSpec(design, Response.Binomial([1, 2, 3], 5), Link.Logit, Offset.Fixed([0.5, 0, -0.25])),
            "Poisson" => new RegressionSpec(design, Response.Poisson([1, 2, 3]), Link.Log, Offset.LogExposure([1d, 2, 3])),
            _ => new RegressionSpec(design, Response.Gaussian([0d, 1, 2]), Link.Identity),
        };
        var newOffset = response switch
        {
            "binomial" => Offset.Fixed([0.1, -0.2]),
            "Poisson" => Offset.LogExposure([2d, 5]),
            _ => null,
        };
        ReadOnlyDataFrame frame = [ReadOnlySeries.Create([2d, -3], name: "x")];
        var rows = design.Schema.Transform(frame);
        Expr? sd = response == "Gaussian" ? 1 : null;
        int[] trials = response == "binomial" ? [10, 20] : [];

        var model = new Model();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
        var common = model.Parameter("common", new Normal(1, 1));
        var byRow = model.Parameter("byRow", new Normal(0, 1), new Dimension("row", 3));
        var shift = common + byRow;
        if (grouped)
        {
            spec = spec.WithVarying(groups, design);
            var u = model.GroupEffects("school", spec.Varying[0],
                GaussianGroupPrior.Correlated([new HalfNormal(1), new HalfNormal(0.5)], CorrelationPrior.Lkj(2)));
            var next = u.ForRows(rows, groups.Map(["C", "A"]));
            model.Observe("y", spec, beta, sd, shift, [u]);
            model.Outcome("next", spec, rows, beta, newOffset, trials, sd, common, [next]);
            model.Deterministic("baseEta", spec.LinearPredictor(beta, [u]));
            model.Deterministic("eta", spec.LinearPredictor(beta, shift, [u]));
            model.Deterministic("nextEta", spec.LinearPredictor(rows, beta, newOffset, common, [next]));
            model.Deterministic("yMean", spec.PredictMean(beta, shift, [u]));
            model.Deterministic("nextMean", spec.PredictMean(rows, beta, newOffset, common, [next]));
        }
        else
        {
            model.Observe("y", spec, beta, sd, shift);
            model.Outcome("next", spec, rows, beta, newOffset, trials, sd, common);
            model.Deterministic("baseEta", spec.LinearPredictor(beta));
            model.Deterministic("eta", spec.LinearPredictor(beta, shift));
            model.Deterministic("nextEta", spec.LinearPredictor(rows, beta, newOffset, common));
            model.Deterministic("yMean", spec.PredictMean(beta, additionalPredictor: shift));
            model.Deterministic("nextMean", spec.PredictMean(rows, beta, newOffset, additionalPredictor: common));
        }

        var token = TestContext.Current.CancellationToken;
        var draws = model.SamplePrior(20, 7, token);
        var responses = model.PredictExpectedResponse(draws, token);
        for (var d = 0; d < draws.Draws; d++)
        {
            var recorded = draws.GetDraw(0, d);
            var expected = responses.GetDraw(0, d);
            // The first new row has x = 2. Reconstruct its predictor independently so two
            // prediction paths cannot agree just because they both count a deviation twice.
            var eta = recorded["beta", 0] + 2 * recorded["beta", 1];
            if (grouped)
            {
                // The new rows are C and A. The fitted levels are A, B and C.
                eta += recorded["school.intercept.effect", 2] + 2 * recorded["school.slope.effect", 2];
            }

            eta += recorded["common"];
            Assert.Equal(eta + (newOffset is null ? 0 : newOffset.Values[0]), recorded["nextEta", 0], 1e-12);
            var first = response switch
            {
                "binomial" => 1 / (1 + Math.Exp(-(eta + 0.1))),
                "Poisson" => 2 * Math.Exp(eta),
                _ => eta,
            };
            Close(first, recorded["nextMean", 0]);

            for (var i = 0; i < 3; i++)
            {
                var shifted = recorded["baseEta", i] + recorded["common"] + recorded["byRow", i];
                Assert.Equal(shifted, recorded["eta", i], 1e-12);
                Close(expected["y", i], recorded["yMean", i] * (response == "binomial" ? 5 : 1));
            }

            for (var i = 0; i < 2; i++)
            {
                Close(expected["next", i], recorded["nextMean", i] * (response == "binomial" ? trials[i] : 1));
            }
        }

        static void Close(double expected, double actual) =>
            Assert.InRange(actual, expected - 1e-12 * Math.Abs(expected), expected + 1e-12 * Math.Abs(expected));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnExpressionFromAnotherModelNamesTheArgument(bool counts)
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [-1, 0, 1]).Build();
        var population = counts
            ? new RegressionSpec(design, Response.Binomial([1, 2, 3], 5), Link.Logit)
            : new RegressionSpec(design, Response.Gaussian([0d, 1, 2]), Link.Identity);
        var spec = population.WithVarying(Groups(), new DesignMatrixBuilder(3).Intercept().Build());
        Expr? sd = counts ? null : 1;
        int[] trials = counts ? [5, 5, 5] : [];
        var model = new Model();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
        var shift = model.Parameter("shift", new Normal(0, 1));
        var u = model.GroupEffects("school", spec.Varying[0], GaussianGroupPrior.Diagonal(new HalfNormal(1)));
        var other = new Model();
        var foreign = other.Parameter("shift", new Normal(0, 1));
        var foreignBeta = other.Coefficients("beta", design.Schema, new Normal(0, 1));

        foreach (var action in new Action[]
        {
            () => model.Observe("y", population, beta, sd, foreign),
            () => model.Observe("y", spec, beta, sd, foreign, [u]),
            () => model.Outcome("y", population, design, beta, null, trials, sd, foreign),
            () => model.Outcome("y", spec, design, beta, null, trials, sd, foreign, [u]),
            () => population.LinearPredictor(beta, foreign),
            () => spec.LinearPredictor(beta, foreign, [u]),
            () => spec.LinearPredictor(design, beta, null, foreign, [u]),
            () => population.PredictMean(beta, foreign),
            () => spec.PredictMean(beta, foreign, [u]),
            () => spec.PredictMean(design, beta, null, foreign, [u]),
        })
        {
            Assert.Throws<ArgumentException>("additionalPredictor", action);
        }

        // The deviation is right here, so the error must name the coefficients.
        Assert.Throws<ArgumentException>("coefficients", () => model.Observe("y", population, foreignBeta, sd, shift));
        Assert.Throws<ArgumentException>("coefficients", () => model.Observe("y", spec, foreignBeta, sd, shift, [u]));
        Assert.Throws<ArgumentException>("coefficients",
            () => model.Outcome("y", population, design, foreignBeta, null, trials, sd, shift));

        // A constant belongs to no model.
        model.Observe("y", spec, beta, sd, 0.5, [u]);
        model.Outcome("next", spec, design, beta, null, trials, sd, Expr.Constant([1, 2, 3]), [u]);
    }

    [Fact]
    public void GroupEffectsMustMatchTheBlocksOfTheSpecification()
    {
        var groups = Groups();
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [-1, 0, 1]).Build();
        var population = new RegressionSpec(design, Response.Gaussian([0d, 1, 2]), Link.Identity);
        var spec = population.WithVarying(groups, new DesignMatrixBuilder(3).Intercept().Build());
        var model = new Model();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
        var u = model.GroupEffects("school", spec.Varying[0], GaussianGroupPrior.Diagonal(new HalfNormal(1)));
        var tooLong = Expr.Constant([1, 2, 3, 4]);

        // The specification has a block, so its effects are not optional.
        Assert.Throws<InvalidOperationException>(() => model.Observe("y", spec, beta, 1));
        Assert.Throws<InvalidOperationException>(() => model.Observe("y", spec, beta, 1, varying: []));
        Assert.Throws<InvalidOperationException>(() => model.Outcome("y", spec, design, beta, standardDeviation: 1));
        Assert.Throws<InvalidOperationException>(() => spec.PredictMean(design, beta));
        Assert.Throws<InvalidOperationException>(() => spec.LinearPredictor(beta));
        Assert.Throws<ArgumentException>("varying", () => spec.LinearPredictor(beta, [u, u]));
        Assert.Throws<ArgumentException>("additionalPredictor", () => spec.LinearPredictor(beta, tooLong, [u]));
        Assert.Throws<ArgumentException>("varying", () => model.Observe("y", population, beta, 1, varying: [u]));
        Assert.Throws<ArgumentException>("varying", () => model.Root.Observe("y", spec, beta, 1, varying: [u, u]));
        Assert.Throws<ArgumentException>("varying", () => model.Observe("y", spec, beta, 1, varying: [null!]));
        Assert.Throws<ArgumentException>("additionalPredictor",
            () => model.Observe("y", spec, beta, 1, additionalPredictor: tooLong, varying: [u]));
        model.Observe("y", population, beta, 1, varying: []);
        model.Observe("z", spec, beta, 1, varying: [u]);
    }

    [Fact]
    public void PredictionMatchesGroupKeysAgainstSameNamedPopulationFactors()
    {
        var groups = Groups();
        var population = new DesignMatrixBuilder().Intercept()
            .Categorical<string>("school", ["B", "A", "B"], ["B", "A", "C"]).Build();
        var local = new DesignMatrixBuilder(3).Intercept().Build();
        var spec = new RegressionSpec(population, Response.Gaussian([0d, 1, 2]), Link.Identity)
            .WithVarying(groups, local);
        var model = new Model();
        var beta = model.Coefficients("beta", population.Schema, new Normal(0, 1));
        var u = model.GroupEffects("school", spec.Varying[0], GaussianGroupPrior.Diagonal(new HalfNormal(1)));
        ReadOnlyDataFrame frame = [ReadOnlySeries.Create(["C", "A", "C"], name: "school")];
        var rows = population.Schema.Transform(frame);
        var original = u.ForRows(local, groups);
        Assert.Throws<ArgumentException>("varying", () => spec.PredictMean(rows, beta, varying: [original]));
        Assert.Throws<ArgumentException>("varying", () => spec.LinearPredictor(rows, beta, varying: [original]));
        Assert.Throws<ArgumentException>("varying",
            () => model.Outcome("next", spec, rows, beta, standardDeviation: 1, varying: [original]));
        Assert.Throws<ArgumentException>("options.Varying",
            () => model.OutcomeWithOptions("next", spec, rows, beta, new() { StandardDeviation = 1, Varying = [original] }));
        var mapped = u.ForRows(local, groups.Map(["C", "A", "C"]));
        Assert.Equal(3, spec.PredictMean(rows, beta, varying: [mapped]).Length);
        model.OutcomeWithOptions("next", spec, rows, beta, new() { StandardDeviation = 1, Varying = [mapped] });
    }

    [Fact]
    public void AnEffectWithOtherPredictorValuesThanTheNewRowsIsNamedInTheError()
    {
        var groups = Groups();
        var population = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [-1, 0, 1]).Build();
        var slope = new DesignMatrixBuilder().Continuous<double>("x", [-1, 0, 1]).Build();
        var spec = new RegressionSpec(population, Response.Gaussian([0d, 1, 2]), Link.Identity).WithVarying(groups, slope);
        var model = new Model();
        var beta = model.Coefficients("beta", population.Schema, new Normal(0, 1));
        var effect = model.GroupEffects("school", spec.Varying[0], GaussianGroupPrior.Diagonal(new HalfNormal(1)));
        ReadOnlyDataFrame frame = [ReadOnlySeries.Create([2d, 3, 4], name: "x")];
        var rows = population.Schema.Transform(frame);
        var old = effect.ForRows(slope, groups);
        Assert.Throws<ArgumentException>("varying",
            () => model.Outcome("next", spec, rows, beta, standardDeviation: 1, varying: [old]));
        Assert.Throws<ArgumentException>("options.Varying",
            () => model.OutcomeWithOptions("next", spec, rows, beta, new() { StandardDeviation = 1, Varying = [old] }));
        var mapped = effect.ForRows(slope.Schema.Transform(frame), groups);
        model.OutcomeWithOptions("next", spec, rows, beta, new() { StandardDeviation = 1, Varying = [mapped] });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TwoEffectsThatDisagreeAboutARowAreNamedInTheError(bool doseFirst)
    {
        // One block groups by dose. The other has the dose as a local predictor, so each can contradict the other.
        var doses = GroupIndex.Create(Series.Create([1d, 2, 1], name: "dose"), [1d, 2, 3]);
        var sites = GroupIndex.Create(Series.Create(["N", "S", "N"], name: "site"), ["N", "S"]);
        var level = new DesignMatrixBuilder(3).Intercept().Build();
        var slope = new DesignMatrixBuilder().Continuous<double>("dose", [1, 2, 1]).Build();
        var plain = new RegressionSpec(level, Response.Gaussian([0d, 1, 2]), Link.Identity);
        var spec = doseFirst ? plain.WithVarying(doses, level).WithVarying(sites, slope)
            : plain.WithVarying(sites, slope).WithVarying(doses, level);
        var model = new Model();
        var beta = model.Coefficients("beta", level.Schema, new Normal(0, 1));
        var prior = GaussianGroupPrior.Diagonal(new HalfNormal(1));
        GroupEffect[] effects = [model.GroupEffects("u", spec.Varying[0], prior), model.GroupEffects("v", spec.Varying[1], prior)];
        ReadOnlyDataFrame frame = [ReadOnlySeries.Create([3d, 2, 3], name: "dose")];
        var local = slope.Schema.Transform(frame);

        var wrong = Map(doses);
        Assert.Throws<ArgumentException>("varying",
            () => model.Outcome("next", spec, level, beta, standardDeviation: 1, varying: wrong));
        Assert.Throws<ArgumentException>("options.Varying",
            () => model.OutcomeWithOptions("next", spec, level, beta, new() { StandardDeviation = 1, Varying = wrong }));
        model.OutcomeWithOptions("next", spec, level, beta, new() { StandardDeviation = 1, Varying = Map(doses.Map([3d, 2, 3])) });

        GroupEffect[] Map(GroupIndex groups) => Array.ConvertAll(effects,
            effect => effect.Groups == doses ? effect.ForRows(level, groups) : effect.ForRows(local, sites));
    }

    [Fact]
    public void TwoEffectsWithDifferentValuesOfOnePredictorAreNamedInTheError()
    {
        var level = new DesignMatrixBuilder(3).Intercept().Build();
        var slope = new DesignMatrixBuilder().Continuous<double>("x", [-1, 0, 1]).Build();
        var sites = GroupIndex.Create(Series.Create(["N", "S", "N"], name: "site"), ["N", "S"]);
        var spec = new RegressionSpec(level, Response.Gaussian([0d, 1, 2]), Link.Identity)
            .WithVarying(Groups(), slope).WithVarying(sites, slope);
        var model = new Model();
        var beta = model.Coefficients("beta", level.Schema, new Normal(0, 1));
        var prior = GaussianGroupPrior.Diagonal(new HalfNormal(1));
        var first = model.GroupEffects("u", spec.Varying[0], prior);
        var second = model.GroupEffects("v", spec.Varying[1], prior);
        ReadOnlyDataFrame frame = [ReadOnlySeries.Create([2d, 3, 4], name: "x")];
        GroupEffect[] wrong = [first.ForRows(slope, first.Groups), second.ForRows(slope.Schema.Transform(frame), sites)];
        Assert.Throws<ArgumentException>("varying",
            () => model.Outcome("next", spec, level, beta, standardDeviation: 1, varying: wrong));
        Assert.Throws<ArgumentException>("options.Varying",
            () => model.OutcomeWithOptions("next", spec, level, beta, new() { StandardDeviation = 1, Varying = wrong }));
    }

    [Fact]
    public void TwoBlocksOnOneGroupingNeedTheSameGroupForEachRow()
    {
        var groups = Groups();
        var level = new DesignMatrixBuilder(3).Intercept().Build();
        var slope = new DesignMatrixBuilder().Continuous<double>("x", [-1, 0, 1]).Build();
        var spec = new RegressionSpec(level, Response.Gaussian([0d, 1, 2]), Link.Identity)
            .WithVarying(groups, level).WithVarying(groups, slope);
        var model = new Model();
        var beta = model.Coefficients("beta", level.Schema, new Normal(0, 1));
        var prior = GaussianGroupPrior.Diagonal(new HalfNormal(1));
        var first = model.GroupEffects("first", spec.Varying[0], prior).ForRows(level, groups.Map(["C", "A", "C"]));
        var second = model.GroupEffects("second", spec.Varying[1], prior);
        var other = second.ForRows(slope, groups.Map(["A", "C", "C"]));
        var error = Assert.Throws<ArgumentException>(() => spec.PredictMean(level, beta, varying: [first, other]));
        Assert.StartsWith("Supply the same row membership", error.Message, StringComparison.Ordinal);
        var same = second.ForRows(slope, groups.Map(["C", "A", "C"]));
        Assert.Equal(3, spec.PredictMean(level, beta, varying: [first, same]).Length);
    }

    [Fact]
    public void AnOutputCannotTakeTheLabelsOfAnotherGrouping()
    {
        var model = new Model();
        var schools = Dimension.ForGroups(Groups());
        var effect = model.Parameter("a", new Normal(0, 1), schools);
        Assert.Throws<ArgumentException>(() => model.Deterministic("twice", 2 * effect, Dimension.ForGroups(Groups())));
        model.Deterministic("twice", 2 * effect, schools);
        Assert.Same(schools, model.SamplePrior(1, 1, TestContext.Current.CancellationToken)["twice"].Dimension);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void InvalidGaussianPriorLeavesTheGraphAndParameterNameAvailable(bool mismatchInMean)
    {
        var model = new Model();
        var schools = Dimension.ForGroups(Groups());
        var sites = Dimension.ForGroups(Groups());
        var a = model.Parameter("a", new Normal(0, 1), schools);
        var wrong = mismatchInMean ? new Normal(a, 1) : new Normal(0, Functions.Exp(a));
        Assert.Throws<ArgumentException>(() => model.Parameter("b", wrong, sites));
        Assert.Equal(3, model.Compile().CoordinateCount);
        model.Parameter("b", wrong, schools);
        Assert.Equal(6, model.Compile().CoordinateCount);
    }

    [Fact]
    public void IncompatibleMeanAndScaleCannotRegisterAnOutcomeOrLikelihood()
    {
        var model = new Model();
        var schools = Dimension.ForGroups(Groups());
        var a = model.Parameter("a", new Normal(0, 1), schools);
        var b = model.Parameter("b", new Normal(0, 1), Dimension.ForGroups(Groups()));
        var wrong = new Normal(a, Functions.Exp(b));
        Assert.Throws<ArgumentException>(() => model.Outcome("next", wrong, 3));
        Assert.Throws<ArgumentException>(() => model.Observe("y", wrong, [1d, 2, 3]));
        Assert.Throws<ArgumentException>(() => model.Parameter("c", wrong, new Dimension("other", 3)));
        var valid = new Normal(a, Functions.Exp(a));
        model.Outcome("next", valid, 3);
        model.Observe("y", valid, [1d, 2, 3]);
        model.Parameter("c", valid, schools);
        Assert.Equal(9, model.Compile().CoordinateCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASpreadWithAnyPositivePriorMatchesAModelBuiltByHand(bool correlated)
    {
        var groups = Groups();
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [-1, 0, 1]).Build();
        var basic = new RegressionSpec(design, Response.Binomial([1, 2, 3], 5), Link.Logit);
        var spec = basic.WithVarying(groups, design, correlated ? Covariance.Unstructured : Covariance.Diagonal);
        RealDistribution[] priors = [new LogNormal(-0.5, 0.8), new Beta(2, 3)];
        var model = new Model();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
        var effect = model.GroupEffects("u", spec.Varying[0],
            correlated ? GaussianGroupPrior.Correlated(priors, CorrelationPrior.Lkj(2)) : GaussianGroupPrior.Diagonal(priors));
        model.Observe("y", spec, beta, varying: [effect]);

        var hand = new Model();
        var population = hand.Coefficients("beta", design.Schema, new Normal(0, 1));
        var dimension = Dimension.ForGroups(groups);
        Expr first, second, a, b;
        if (correlated)
        {
            first = hand.Parameter("first", priors[0]);
            second = hand.Parameter("second", priors[1]);
            var factor = hand.CorrelationMatrix("omega", 2, CorrelationPrior.Lkj(2)).Cholesky;
            a = hand.Parameter("a", new Normal(0, 1), dimension);
            b = hand.Parameter("b", new Normal(0, 1), dimension);
            b = second * ((factor[1, 0] * a) + (factor[1, 1] * b));
        }
        else
        {
            first = hand.Parameter("first", priors[0]);
            a = hand.Parameter("a", new Normal(0, 1), dimension);
            second = hand.Parameter("second", priors[1]);
            b = second * hand.Parameter("b", new Normal(0, 1), dimension);
        }

        var delta = Functions.ByRow(groups, first * a)
            + (Functions.ByRow(groups, b) * Functions.DesignColumn(design, design.Schema.Columns[1]));
        hand.Observe("y", basic, population, additionalPredictor: delta);

        var target = model.Compile();
        var expected = hand.Compile();
        var length = target.CoordinateCount;
        Assert.Equal([ParameterTransform.Log, ParameterTransform.Logit],
            target.Parameters.Where(p => p.Name.EndsWith(".scale", StringComparison.Ordinal)).Select(p => p.Transform));
        var random = new Philox(19, 0);
        for (var i = 0; i < 50; i++)
        {
            double[] point = [.. Enumerable.Range(0, length).Select(_ => (4 * random.NextDouble()) - 2)];
            var gradient = new double[length];
            var expectedGradient = new double[length];
            Assert.Equal(expected.Evaluate(point, expectedGradient), target.Evaluate(point, gradient), 12);
            Assert.All(gradient.Zip(expectedGradient), pair => Assert.Equal(pair.Second, pair.First, 12));
        }

        // The density of the log-normal scale by itself, from the formula. At the second point its logarithm moves alone.
        var place = target.Parameters.Single(p => p.Name == "u.intercept.scale").Offset;
        var change = Density(model, place, 0.7) - Density(model, place, -0.5);
        Assert.Equal(-0.5 * (1.2 / 0.8) * (1.2 / 0.8), change, 12);

        var token = TestContext.Current.CancellationToken;
        var draws = model.SamplePrior(400, 5, token);
        var handDraws = hand.SamplePrior(400, 5, token);
        Assert.Equal(handDraws["first"].Draws(), draws["u.intercept.scale"].Draws());
        Assert.Equal(handDraws["second"].Draws(), draws["u.slope.scale"].Draws());

        // With standard effects of zero, neither the data nor any other prior depends on this scale.
        static double Density(Model model, int offset, double value)
        {
            var point = new double[model.Compile().CoordinateCount];
            point[offset] = value;
            return model.Compile().Evaluate(point, new double[point.Length]);
        }
    }

    [Fact]
    public void ASpreadThatCouldBeNegativeIsRefused()
    {
        Assert.Throws<ArgumentException>("scales", () => GaussianGroupPrior.Diagonal(new Normal(1, 0.1)));
        Assert.Throws<ArgumentException>("scales", () =>
            GaussianGroupPrior.Correlated([new HalfNormal(1), new Normal(1, 0.1)], CorrelationPrior.Lkj(2)));
        Assert.Throws<ArgumentException>("scales", () => GaussianGroupPrior.Diagonal(new HalfNormal(1), null!));
    }

    [Fact]
    public void InvalidBlocksDoNotRegisterPartialPriorsOrLikelihoods()
    {
        var groups = Groups();
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [-1, 0, 1]).Build();
        var basic = new RegressionSpec(design, Response.Binomial([1, 2, 3], 5), Link.Logit);
        var independent = basic.WithVarying(groups, design, Covariance.Diagonal);
        var spec = basic.WithVarying(groups, design);
        var model = new Model();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
        var first = new HalfNormal(1);
        HalfNormal[] scales = [first, new HalfNormal(0.5)];
        var diagonal = GaussianGroupPrior.Diagonal(scales);
        var correlated = GaussianGroupPrior.Correlated(scales, CorrelationPrior.Lkj(2));
        scales[0] = new HalfNormal(3);
        Assert.Same(first, correlated.Scales[0]);
        Assert.Throws<ArgumentException>(() => model.GroupEffects("s", spec.Varying[0], diagonal));
        Assert.Throws<ArgumentException>(() => model.GroupEffects("s", independent.Varying[0], correlated));
        var shortPrior = GaussianGroupPrior.Diagonal(new HalfNormal(1));
        Assert.Throws<ArgumentException>(() => model.GroupEffects("s", independent.Varying[0], shortPrior));
        model.Deterministic("busy.slope.effect", beta.Values);
        Assert.Throws<ArgumentException>(() => model.GroupEffects("busy", spec.Varying[0], correlated));
        Assert.Equal(2, model.Compile().CoordinateCount);
        var u = model.GroupEffects("s", spec.Varying[0], correlated);
        var foreign = new Model().GroupEffects("s", spec.Varying[0], correlated);
        Assert.Throws<InvalidOperationException>(() => model.Observe("y", spec, beta));
        Assert.Throws<InvalidOperationException>(() => model.Observe("y", spec, beta, additionalPredictor: u.Contribution));
        Assert.Throws<InvalidOperationException>(() => spec.PredictMean(beta));
        Assert.Throws<ArgumentException>(() => model.Observe("y", spec, beta, varying: [foreign]));
        Assert.Throws<ArgumentException>(() => model.Observe("y", independent, beta, varying: [u]));
        Assert.Throws<ArgumentException>("groups", () => u.ForRows(design, Groups()));
        var reordered = u.ForRows(design, groups.Map(["A", "B", "B"]));
        Assert.Throws<ArgumentException>(() => model.Observe("y", spec, beta, varying: [reordered]));
        Assert.Equal(3, spec.PredictMean(design, beta, varying: [reordered]).Length);
        model.Observe("y", spec, beta, varying: [u]);
        Assert.Equal(11, model.Compile().CoordinateCount);
    }
}
