// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.GaussianProcesses;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Formulas;
using static Axiotypic.Statistics.Bayesian.SavedPosteriorFiles;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Uses draws from a file with a model that the caller declares again.</summary>
public class RedeclaredModelTests
{
    private static readonly double[] s_inputs = [-1, 0, 0.5, 2];
    private static readonly double[] s_values = [0.2, -0.3, 0.1, 0.8];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void PredictionsKeepTheirBits()
    {
        AssertSamePredictions(Schools);
        AssertSamePredictions(() => Items());
        AssertSamePredictions(() => Curve());
        AssertSamePredictions(() => Process());
        AssertSamePredictions(Amounts);
    }

    // Each kind of draws, from the first model and then from a second one that shares no objects with it.
    private static void AssertSamePredictions(Func<Model> declare)
    {
        var model = declare();
        var fit = Fit(model);
        var weighted = fit.Reweight(draw => draw is { Chain: 0, Draw: 0 } ? double.NegativeInfinity : 0.1 * draw.Draw,
            cancellationToken: Token);
        var batch = weighted.BeginUpdate();
        batch.RetainAll();
        var added = batch.Parameter("added", new Normal(0, 1));
        batch.Observe("z", new Normal(added, 1), [0.3]);
        var expanded = batch.Update(2, cancellationToken: Token);
        ParameterDraws[] sources = [model.SamplePrior(30, 4, Token), fit, weighted, expanded, expanded.Resample(cancellationToken: Token),
            batch.ResampleAndMove(expanded, 1, 0.2, cancellationToken: Token)];
        foreach (var draws in sources)
        {
            var again = declare();
            var loaded = Reload(draws);
            AssertSameValues(model.PredictExpectedResponse(draws, Token), again.PredictExpectedResponse(loaded, Token));
            AssertSameValues(model.Simulate(draws, 71, Token), again.Simulate(loaded, 71, Token));

            // Draws that come from reloaded draws still match the model.
            AssertSameValues(model.PredictExpectedResponse(draws.Reweight(_ => 0, cancellationToken: Token), Token),
                again.PredictExpectedResponse(loaded.Reweight(_ => 0, cancellationToken: Token), Token));
        }
    }

    [Fact]
    public void AProcessPredictsAtNewPoints()
    {
        var model = Process();
        var fit = Fit(model);
        var weighted = fit.Reweight(draw => 0.1 * draw.Draw, cancellationToken: Token);
        foreach (var draws in (ParameterDraws[])[model.SamplePrior(30, 4, Token), fit, weighted, weighted.Resample(cancellationToken: Token)])
        {
            AssertSameValues(model.PredictGaussianProcess("y", draws, [0.25, 3], seed: 5, cancellationToken: Token),
                Process().PredictGaussianProcess("y", Reload(draws), [0.25, 3], seed: 5, cancellationToken: Token));
        }
    }

    [Fact]
    public void AProcessWithOtherTrainingDataFails()
    {
        var fit = Fit(Process());
        var batch = fit.BeginUpdate();
        batch.RetainAll();
        var added = batch.Parameter("added", new Normal(0, 1));
        batch.Observe("z", new Normal(added, 1), [0.3]);
        foreach (var draws in (ParameterDraws[])[Reload(fit), Reload(fit).Keep("noise", "length", "variance"),
            Reload(batch.Update(3, cancellationToken: Token))])
        {
            _ = Predict(Process(), draws);
            AssertMismatch("log density", () => Predict(Process(values: [0.2, -0.3, 0.1, 0.9]), draws));
            AssertMismatch("log density", () => Predict(Process(inputs: [-1, 0, 0.5, 2.1]), draws));
            AssertMismatch("log density", () => Predict(Process(noise: 0.6), draws));
            AssertMismatch("log density", () => Predict(Process(kernel: GaussianProcessKernel.Matern52), draws));
        }

        static Predictions Predict(Model model, ParameterDraws draws) =>
            model.PredictGaussianProcess("y", draws, [0.25], cancellationToken: Token);
    }

    [Fact]
    public void AFiniteTotalCannotHideAnInvalidStepAfterReload()
    {
        var loaded = Reload(Fit(Process()));
        var changed = Process();
        // A reciprocal maps the overflowing exponential back to zero, leaving the final sum unchanged.
        changed.AddLogDensity(1 / Functions.Exp(1000));
        AssertMismatch("log density", () => changed.PredictGaussianProcess("y", loaded, [0.25], cancellationToken: Token));
    }

    [Fact]
    public void ALatentCurveWithOtherPointsFails()
    {
        var loaded = Reload(Fit(Curve()));
        AssertMismatch("curve 'curve'", () => Curve(inputs: [-1, 0, 0.5, 2.1]).PredictExpectedResponse(loaded, Token));
        AssertMismatch("curve 'curve'", () => Curve(kernel: GaussianProcessKernel.Matern52).PredictExpectedResponse(loaded, Token));
        AssertMismatch("omit 'curve'", () => Curve().PredictExpectedResponse(loaded.Keep("length", "curve.z"), Token));

        // The first draw is permanently excluded, so the check skips it.
        var weighted = Reload(Fit(Curve()).Reweight(draw => draw is { Chain: 0, Draw: 0 } ? double.NegativeInfinity : 0,
            cancellationToken: Token));
        _ = Curve().PredictExpectedResponse(weighted, Token);
        AssertMismatch("curve 'curve'", () => Curve(inputs: [-1, 0, 0.5, 2.1]).PredictExpectedResponse(weighted, Token));
    }

    [Fact]
    public void APointThatOnlyMattersInOneDrawIsFound()
    {
        // The moved point changes nothing if the length scale is short, and here only one draw in the middle has a long one.
        double[] inputs = [0, 1, 4];
        double[] moved = [0, 1, 4.4];
        AssertFinds(Marginal, (model, draws) => model.PredictGaussianProcess("y", draws, [2], cancellationToken: Token));
        AssertFinds(Latent, (model, draws) => model.PredictExpectedResponse(draws, Token));

        void AssertFinds(Func<double[], Model> declare, Func<Model, ParameterDraws, Predictions> predict)
        {
            for (var seed = 1UL; seed <= 200; seed++)
            {
                // The seed search was calibrated at this target to find an isolated long length scale.
                var options = new NutsOptions(seed) { Chains = 1, Warmup = 20, Draws = 5, TargetAcceptance = 0.8 };
                var fit = declare(inputs).Sample(options, cancellationToken: Token);
                var length = fit["length"].Draws();
                if (length[2] > 1 && length.Where((_, draw) => draw != 2).All(value => value < 0.3))
                {
                    var loaded = Reload(fit);
                    _ = predict(declare(inputs), loaded);
                    AssertMismatch("in the file", () => predict(declare(moved), loaded));

                    // An unseeded prediction still uses a draw whose weight rounded to zero.
                    var weighted = Reload(fit.Reweight(draw => draw.Draw == 2 ? -2000 : 0, smooth: false, cancellationToken: Token));
                    Assert.Equal(0, weighted.Weights()[2]);
                    _ = predict(declare(inputs), weighted);
                    AssertMismatch("in the file", () => predict(declare(moved), weighted));
                    return;
                }
            }

            Assert.Fail("No seed gave one long length scale in the middle.");
        }

        static Model Marginal(double[] points)
        {
            var model = new Model();
            model.ObserveGaussianProcess("y", points, [0.2, -0.3, 0.1],
                model.Parameter("length", new LogNormal(-1.5, 2)), 1, 0.5);
            return model;
        }

        static Model Latent(double[] points)
        {
            var model = new Model();
            var curve = model.GaussianProcess("curve", points, model.Parameter("length", new LogNormal(-1.5, 2)), 1,
                jitter: 1e-6);
            model.Observe("y", new Normal(curve.Values, 1), [0.2, -0.3, 0.1]);
            return model;
        }
    }

    [Theory]
    [InlineData(1e-150)]
    [InlineData(1e-8)]
    [InlineData(1)]
    [InlineData(1e6)]
    public void ACurveIsComparedAtItsOwnSize(double size)
    {
        // The unit of measurement must not decide which curves count as equal. Try several shapes.
        double[] inputs = [.. Enumerable.Range(0, 40).Select(i => i / 10.0)];
        for (var seed = 1UL; seed <= 20; seed++)
        {
            var loaded = Reload(Sized(inputs).SamplePrior(1, seed, Token));
            _ = Sized(Rounded(inputs)).PredictExpectedResponse(loaded, Token);
            AssertMismatch("curve 'curve'", () => Sized([.. inputs[..^1], 5]).PredictExpectedResponse(loaded, Token));
            AssertMismatch("curve 'curve'", () => Sized(inputs, GaussianProcessKernel.Matern52).PredictExpectedResponse(loaded, Token));
        }

        Model Sized(double[] points, GaussianProcessKernel kernel = GaussianProcessKernel.SquaredExponential)
        {
            var model = new Model();
            var variance = size * size;
            _ = model.GaussianProcess("curve", points, 1, variance, kernel, 1e-10 * variance);
            return model;
        }
    }

    [Theory]
    [InlineData(1e-12, 1)]
    [InlineData(1e-6, 1)]
    [InlineData(1e-12, 1e-145)]
    public void ANearlySingularProcessAllowsForRounding(double noise, double size)
    {
        double[] inputs = [.. Enumerable.Range(0, 40).Select(i => i / 10.0)];
        double[] values = [.. inputs.Select(x => size * Math.Sin(x))];
        var loaded = Reload(Fit(Smooth(inputs, values)));
        _ = Predict(Smooth(Rounded(inputs), values));
        values[20] += 0.01 * size;
        AssertMismatch("log density", () => Predict(Smooth(inputs, values)));

        Predictions Predict(Model model) => model.PredictGaussianProcess("y", loaded, [0.25], cancellationToken: Token);

        Model Smooth(double[] points, double[] observed)
        {
            var model = new Model();
            model.ObserveGaussianProcess("y", points, observed, model.Parameter("length", new HalfNormal(1)), size * size,
                noise * size * size * (1 + model.Parameter("extra", new HalfNormal(1))));
            return model;
        }
    }

    [Fact]
    public void AProcessBesideManyRowsPredictsAfterAReload()
    {
        // The check of the density must hold for a likelihood of any size, however the model evaluates it.
        double[] rows = [.. Enumerable.Range(0, 5000).Select(i => Math.Sin(i))];
        var model = Declare(0.5);
        var fit = model.Sample(new NutsOptions(7) { Chains = 1, Warmup = 10, Draws = 5 }, cancellationToken: Token);
        var loaded = Reload(fit);
        AssertSameValues(model.PredictGaussianProcess("y", fit, [0.25], cancellationToken: Token),
            Declare(0.5).PredictGaussianProcess("y", loaded, [0.25], cancellationToken: Token));
        AssertMismatch("log density", () => Declare(0.6).PredictGaussianProcess("y", loaded, [0.25], cancellationToken: Token));

        Model Declare(double noise)
        {
            var model = new Model();
            var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", rows, Center.Mean).Build();
            var beta = model.Coefficients("beta", design.Schema, new Normal(0, 2));
            model.Observe("rows", new RegressionSpec(design, Response.Gaussian(rows), Link.Identity), beta,
                model.Parameter("sigma", new HalfNormal(1)));
            model.ObserveGaussianProcess("y", s_inputs, s_values, model.Parameter("length", new HalfNormal(1)), 1, noise);
            return model;
        }
    }

    [Fact]
    public void ANearlySingularModelDoesNotAcceptAnyDensity()
    {
        // Two inputs that are almost equal make the rounding error larger than the whole difference between the models.
        var loaded = Reload(Fit(Close([0, 1, 2])));
        _ = Predict([0, 1, 2]);
        foreach (var middle in new[] { 1e-8, 1e-7 })
        {
            var error = Assert.Throws<ArithmeticException>(() => Predict([0, middle, 2]));
            Assert.Contains("cannot show whether the model is the same", error.Message, StringComparison.Ordinal);
        }

        // Rounding cannot explain these differences.
        AssertMismatch("log density", () => Predict([0, 1e-4, 2]));
        AssertMismatch("log density", () => Predict([0, 1.01, 2]));

        Predictions Predict(double[] inputs) => Close(inputs).PredictGaussianProcess("y", loaded, [0.5], cancellationToken: Token);

        static Model Close(double[] inputs)
        {
            var model = new Model();
            model.ObserveGaussianProcess("y", inputs, [0.2, -0.3, 0.1],
                1 + model.Parameter("length", new HalfNormal(1)), 1, 0, jitter: 1e-15);
            return model;
        }
    }

    [Fact]
    public void ANearlySingularCurveCannotBeCompared()
    {
        var loaded = Reload(Fit(Close([0, 1, 2])));
        _ = Close([0, 1, 2]).PredictExpectedResponse(loaded, Token);
        var error = Assert.Throws<ArithmeticException>(() => Close([0, 1e-8, 2]).PredictExpectedResponse(loaded, Token));
        Assert.Contains("The curve 'curve' of the model differs", error.Message, StringComparison.Ordinal);
        AssertMismatch("The curve 'curve' has other values", () => Close([0, 1.01, 2]).PredictExpectedResponse(loaded, Token));

        static Model Close(double[] inputs)
        {
            var model = new Model();
            var curve = model.GaussianProcess("curve", inputs, 1 + model.Parameter("length", new HalfNormal(1)), 1,
                jitter: 1e-15);
            model.Observe("y", new Normal(curve.Values, 0.5), [0.2, -0.3, 0.1]);
            return model;
        }
    }

    [Fact]
    public void ACalculationCanShareTheDimensionOfACurve()
    {
        var loaded = Reload(Fit(Curve()));
        var model = new Model();
        var curve = model.GaussianProcess("curve", [-1, 0, 0.5, 2], model.Parameter("length", new HalfNormal(1)), 1,
            jitter: 1e-6);
        model.Deterministic("doubled", 2 * curve.Values, loaded["curve"].Dimension);
        var predictions = model.PredictExpectedResponse(loaded, Token);
        Assert.Equal(2 * loaded["curve"].ChainValues(0)[3, 1], predictions["doubled"].ChainValues(0)[3, 1]);
    }

    [Fact]
    public void ACovarianceThatCannotBeFactoredIsNotAMismatch()
    {
        // A slightly nonzero jitter lets both fits run. Without it this covariance is singular in double precision.
        double[] inputs = [.. Enumerable.Range(0, 40).Select(i => i / 10.0)];
        double[] values = [.. inputs.Select(Math.Sin)];
        AssertFails(Marginal(0), Marginal(1e-6), (model, draws) => model.PredictGaussianProcess("y", draws, [0.25], cancellationToken: Token));
        AssertFails(Latent(0), Latent(1e-6), (model, draws) => model.PredictExpectedResponse(draws, Token));

        static void AssertFails(Model singular, Model fitted, Func<Model, ParameterDraws, Predictions> predict)
        {
            var loaded = Reload(Fit(fitted));
            var error = Assert.Throws<ArithmeticException>(() => predict(singular, loaded));
            Assert.StartsWith("Cannot factor the covariance of Gaussian process 'y'.", error.Message, StringComparison.Ordinal);
        }

        Model Marginal(double jitter)
        {
            var model = new Model();
            model.ObserveGaussianProcess("y", inputs, values, 2 + model.Parameter("length", new HalfNormal(1)), 1, 0,
                jitter: jitter);
            return model;
        }

        Model Latent(double jitter)
        {
            var model = new Model();
            _ = model.GaussianProcess("y", inputs, 2 + model.Parameter("length", new HalfNormal(1)), 1, jitter: jitter);
            return model;
        }
    }

    // Moves each point by its last bit. That changes the covariance about as much as the rounding of another processor does.
    private static double[] Rounded(double[] points) =>
        [.. points.Select((x, i) => i % 3 == 0 ? x : i % 3 == 1 ? Math.BitIncrement(x) : Math.BitDecrement(x))];

    [Fact]
    public void NewRowsUseTheFittedSchools()
    {
        var (model, beta, effects, _) = DeclareSchools([0, 2, 4, 0, 2, 4], ["C", "A", "B"]);
        Extend(model, beta, effects);
        var fit = Fit(model);
        var (again, otherBeta, otherEffects, _) = DeclareSchools([0, 2, 4, 0, 2, 4], ["C", "A", "B"]);
        Extend(again, otherBeta, otherEffects);
        var predictions = again.PredictExpectedResponse(Reload(fit), Token);
        AssertSameValues(model.PredictExpectedResponse(fit, Token), predictions);

        // The new row is in school B, with an age of 3. The six ages have a mean of 2 and a sum of squares of 16.
        var encoded = 1 / Math.Sqrt(16.0 / 5);
        for (var draw = 0; draw < fit.Draws; draw++)
        {
            var row = fit.GetDraw(1, draw);
            Assert.Equal(row["beta"] + row["school.intercept.effect", 2] + (encoded * row["school.slope.effect", 2]),
                predictions["future"].ChainValues(1)[draw, 0], 12);
        }

        static void Extend(Model model, CoefficientExpr beta, GroupEffect effects)
        {
            ReadOnlyDataFrame rows = [ReadOnlySeries.Create([3.0], name: "age")];
            var schools = ((GroupIndex<string>)effects.Block.Groups).Map(["B"]);
            var mapped = effects.ForRows(effects.Block.Design.Schema.Transform(rows), schools);
            model.Outcome("future", new Normal(beta.Values + mapped.Contribution, 0.5), 1);
        }
    }

    [Fact]
    public void ANewSchoolGetsTheSameEffects()
    {
        var model = Declare();
        var fit = Fit(model);
        var weighted = fit.Reweight(draw => 0.1 * draw.Draw, cancellationToken: Token);
        foreach (var draws in (ParameterDraws[])[model.SamplePrior(30, 4, Token), fit, weighted, weighted.Resample(cancellationToken: Token)])
        {
            var loaded = Reload(draws);
            AssertSameValues(model.PredictExpectedResponseWithNewGroups(draws, 9, Token), Declare().PredictExpectedResponseWithNewGroups(loaded, 9, Token));
            AssertSameValues(model.Simulate(draws, 9, Token), Declare().Simulate(loaded, 9, Token));
        }

        static Model Declare()
        {
            var (model, beta, effects, spec) = DeclareSchools([0, 2, 4, 0, 2, 4], ["C", "A", "B"]);
            ReadOnlyDataFrame rows = [ReadOnlySeries.Create([3.0, 1], name: "age")];
            model.OutcomeWithNewGroups("future", spec, spec.Design.Schema.Transform(2), beta,
                [effects.ForPrediction<string>(effects.Block.Design.Schema.Transform(rows), ["D", "B"])], standardDeviation: 0.5);
            return model;
        }
    }

    [Fact]
    public void AModelWithOtherSchoolsOrAgesFails()
    {
        var loaded = Reload(Fit(Schools()));
        double[] ages = [0, 2, 4, 0, 2, 4];
        AssertMismatch("groups of", () => DeclareSchools(ages, ["A", "B", "C"]).Model.PredictExpectedResponse(loaded, Token));

        // Only the varying block has the age, so the parameters alone would match.
        AssertMismatch("varying block of 'school.intercept.effect'",
            () => DeclareSchools([10, 12, 14, 10, 12, 14], ["C", "A", "B"]).Model.PredictExpectedResponse(loaded, Token));
        AssertMismatch("omit 'school.slope.effect'", () => Schools().PredictExpectedResponse(loaded.Keep([.. loaded.Variables
            .Select(variable => variable.Name).Where(name => name != "school.slope.effect")]), Token));
    }

    [Fact]
    public void AModelWithOtherColumnsFails()
    {
        var loaded = Reload(Fit(Line([-1, 0, 2, 4], "x")));
        _ = Line([-1, 0, 2, 4], "x").PredictExpectedResponse(loaded, Token);

        // The schema in the file needs no training rows.
        var model = new Model();
        _ = model.Coefficients("beta", loaded["beta"].Schema!, new Normal(0, 2));
        model.Deterministic("scale", model.Parameter("sigma", new HalfNormal(1)));
        Assert.Equal(loaded["sigma"].Draws(), model.PredictExpectedResponse(loaded, Token)["scale"].Draws());
        AssertMismatch("design of 'beta'", () => Line([-1, 0, 2, 4], "other").PredictExpectedResponse(loaded, Token));
        AssertMismatch("design of 'beta'", () => Line([-1, 0, 2, 5], "x").PredictExpectedResponse(loaded, Token));

        // The JSON writer replaces half of a surrogate pair with U+FFFD, which would make these two names equal.
        var replaced = Reload(Fit(Line([-1, 0, 2, 4], "x\uFFFD")));
        AssertMismatch("design of 'beta'", () => Line([-1, 0, 2, 4], "x\uD800").PredictExpectedResponse(replaced, Token));
    }

    [Fact]
    public void AModelWithOtherParametersFails()
    {
        var loaded = Reload(Fit(Items()));
        AssertMismatch("'items' where the file has 'item'", () => Items(name: "items").PredictExpectedResponse(loaded, Token));
        AssertMismatch("length 3 in the model and 2", () => Items(count: 3).PredictExpectedResponse(loaded, Token));
        AssertMismatch("another dimension", () => Items(dimension: "other").PredictExpectedResponse(loaded, Token));
        AssertMismatch("transform Log", () => Items(positive: true).PredictExpectedResponse(loaded, Token));
        AssertMismatch("no parameter in that position", () =>
        {
            var model = Items();
            model.Deterministic("extra.copy", model.Parameter("extra", new HalfNormal(1)));
            model.PredictExpectedResponse(loaded, Token);
        });

        // A step after the reload does not hide that the file had another parameter.
        var weighted = loaded.Reweight(_ => 0, cancellationToken: Token);
        foreach (var draws in (ParameterDraws[])[loaded, loaded.Keep("item"), weighted, weighted.Resample(cancellationToken: Token)])
        {
            AssertMismatch("The file has the parameter 'scale', and the model does not",
                () => WithoutScale().PredictExpectedResponse(draws, Token));
        }

        // What warm-up learned says how many parameters the original fit had, so an update does not hide one either.
        var step = Expand(Weighted(Fit(Items())));
        foreach (var draws in (ParameterDraws[])[Weighted(Fit(Items())), step.Updated, step.Updated.Resample(5, Token), Move(step)])
        {
            var updated = Reload(draws);
            _ = Items().PredictExpectedResponse(updated, Token);
            AssertMismatch("The file has the parameter 'scale', and the model does not",
                () => WithoutScale().PredictExpectedResponse(updated, Token));

            // An older file cannot say which parameters are new.
            _ = WithoutScale().PredictExpectedResponse(AsVersion(4, Save(draws))(), Token);
        }

        Assert.Contains("omit 'item'", Assert.Throws<ArgumentException>(
            () => Items().PredictExpectedResponse(loaded.Keep("scale"), Token)).Message, StringComparison.Ordinal);
    }

    // The parameters are the same, so without this check the draws of a logistic regression give a Poisson model wrong means.
    [Fact]
    public void AModelWithAnotherDistributionFails()
    {
        var fit = Fit(Doses(Binary));
        var step = Expand(Weighted(fit));
        foreach (var draws in (ParameterDraws[])[fit, fit.Keep("beta"), Weighted(fit), step.Updated, step.Updated.Resample(5, Token),
            Move(step)])
        {
            var loaded = Reload(draws);
            _ = Doses(Binary).PredictExpectedResponse(loaded, Token);
            var model = Doses(Counts());
            foreach (var predict in (Action[])[() => model.PredictExpectedResponse(loaded, Token),
                () => model.Simulate(loaded, 12, Token), () => model.CheckPredictions(loaded, "y", 12, cancellationToken: Token),
                () => model.PredictExpectedResponse(loaded.Reweight(_ => 0, cancellationToken: Token), Token)])
            {
                AssertMismatch("The response 'y' has the distribution 'Poisson' in the model and the distribution 'Binomial' in the file.",
                    predict);
            }
        }

        // The draws of the prior do not depend on the likelihood.
        _ = Doses(Counts()).PredictExpectedResponse(Reload(Doses(Binary).SamplePrior(5, 3, Token)), Token);
    }

    [Fact]
    public void ReorderedResponsesStillMatchByNameAfterAnOmission()
    {
        var original = new Model();
        var rate = original.Parameter("rate", new Gamma(2, 1));
        original.Observe("first", new Normal(rate, 1), [0.0]);
        original.Observe("omitted", new Normal(rate, 1), [1.0]);
        original.Observe("last", new Poisson(rate), Response.Poisson([2]));
        var loaded = Reload(Fit(original));

        var model = new Model();
        rate = model.Parameter("rate", new Gamma(2, 1));
        model.Observe("last", new Poisson(rate), Response.Poisson([2]));
        model.Observe("first", new Normal(rate, 1), [0.0]);
        Assert.Equal(loaded["rate"].Draws(), model.PredictExpectedResponse(loaded, Token)["last"].Draws());

        var changed = new Model();
        rate = changed.Parameter("rate", new Gamma(2, 1));
        changed.Observe("last", new Normal(rate, 1), [2.0]);
        changed.Observe("first", new Normal(rate, 1), [0.0]);
        AssertMismatch("The response 'last' has the distribution 'Normal' in the model and the distribution 'Poisson' in the file.",
            () => changed.PredictExpectedResponse(loaded, Token));
    }

    [Fact]
    public void AModelWithAnotherOffsetFails()
    {
        var offsets = new (string Text, Offset? Value)[]
        {
            ("no offset", null),
            ("a fixed offset", Offset.Fixed([0.0, 0.7, 0.7, 1.1])),
            ("a log exposure", Offset.LogExposure([1.0, 2, 2, 3])),
        };
        foreach (var (file, fitted) in offsets)
        {
            var loaded = Reload(Fit(Doses(Counts(fitted))));
            foreach (var (model, declared) in offsets)
            {
                if (model == file)
                {
                    _ = Doses(Counts(declared)).PredictExpectedResponse(loaded, Token);
                    continue;
                }

                AssertMismatch($"The response 'y' has {model} in the model and {file} in the file.",
                    () => Doses(Counts(declared)).PredictExpectedResponse(loaded, Token));
            }
        }
    }

    // Each distribution has one link today. A later version could add another.
    [Fact]
    public void AModelWithAnotherLinkFails()
    {
        var load = Change(Save(Fit(Doses(Counts()))), (manifest, _) =>
            manifest["content"]!["responses"]![0]!["link"] = "identity");
        AssertMismatch("The response 'y' has the link Log in the model and the link Identity in the file.",
            () => Doses(Counts()).PredictExpectedResponse(load(), Token));
    }

    [Fact]
    public void LogLikelihoodsAreNotADistribution()
    {
        var byRow = Reload(Fit(Share(ByRow)));
        var byDistribution = Reload(Fit(Share(Distribution)));

        // Such a response has no predictions, so the model fails later, with another error.
        Assert.Throws<InvalidOperationException>(() => Share(ByRow).PredictExpectedResponse(byRow, Token));
        AssertMismatch("The response 'y' has the distribution 'Binomial' in the model and log likelihoods and no distribution in the file.",
            () => Share(Distribution).PredictExpectedResponse(byRow, Token));
        AssertMismatch("The response 'y' has log likelihoods and no distribution in the model and the distribution 'Binomial' in the file.",
            () => Share(ByRow).PredictExpectedResponse(byDistribution, Token));

        // A distribution of the caller can have any name.
        AssertMismatch("log likelihoods and no distribution in the model and the distribution 'Custom'", () =>
            Share(ByRow).PredictExpectedResponse(Change(Save(Fit(Share(ByRow))), (manifest, _) =>
                manifest["content"]!["responses"]![0]!["distribution"] = "Custom")(), Token));

        static Model Share(Action<Model, Expr> observe)
        {
            var model = new Model();
            observe(model, model.Parameter("share", new Beta(2, 2)));
            return model;
        }

        static void Distribution(Model model, Expr share) =>
            model.Observe("y", new Binomial(share), Response.Binomial([1], 1));

        static void ByRow(Model model, Expr share) =>
            model.ObserveLogLikelihoods("y", Functions.Log(share), LikelihoodKind.Probability, [1], [1]);
    }

    // The caller chooses the name, and the file holds nothing else about the distribution.
    [Fact]
    public void ARenamedCustomDistributionFails()
    {
        foreach (var declare in (Func<string, Model>[])[Waits, Visits])
        {
            var fit = Fit(declare("first"));
            var loaded = Reload(fit);
            var expected = declare("first").PredictExpectedResponse(loaded, Token)["y"].Draws();
            Assert.Equal(fit["rate"].Draws(), expected);
            AssertMismatch("The response 'y' has the distribution 'second' in the model and the distribution 'first' in the file.",
                () => declare("second").PredictExpectedResponse(loaded, Token));
        }

        static Model Waits(string name)
        {
            var model = new Model();
            var rate = model.Parameter("rate", new Gamma(2, 1));
            model.Observe("y", new CustomDistribution(name, DistributionSupport.Positive, [rate],
                (wait, p) => -Functions.Log(p[0]) - wait / p[0], mean: rate), [0.4]);
            return model;
        }

        static Model Visits(string name)
        {
            var model = new Model();
            var rate = model.Parameter("rate", new Gamma(2, 1));
            model.Observe("y", new CustomCountDistribution(name, [rate],
                (counts, p) => new Poisson(p[0]).LogProbabilities(counts), mean: rate), Response.Poisson([3]));
            return model;
        }
    }

    // The fitted model gives the expected values from the draws in memory, where no check applies.
    [Fact]
    public void OtherDeclarationsOfTheSameLikelihoodKeepTheirBits()
    {
        var exposure = Offset.LogExposure([1.0, 2, 2, 3]);
        AssertSame(Binary, (model, eta) => model.Observe("y", new Binomial(Functions.Logistic(eta)), (BinomialResponse)Binary.Response),
            (model, eta) => model.Outcome("y", new Binomial(Functions.Logistic(eta)), ((BinomialResponse)Binary.Response).Trials));
        AssertSame(Counts(exposure),
            (model, eta) => model.Observe("y", new Poisson(Functions.Exp(eta)), (PoissonResponse)Counts().Response),
            (model, eta) => model.Outcome("y", new Poisson(Functions.Exp(eta)), 4));

        static void AssertSame(RegressionSpec spec, Action<Model, Expr> observe, Action<Model, Expr> outcome)
        {
            var original = Doses(spec);
            var fit = Fit(original);
            var byHand = Declare(spec, observe);
            var fitByHand = Fit(byHand);
            var expected = original.PredictExpectedResponse(fit, Token);
            var simulated = original.Simulate(fit, 71, Token);
            var loaded = Reload(fit);
            foreach (var model in (Model[])[Doses(spec), Declare(spec, observe), Declare(spec, outcome)])
            {
                AssertSameValues(expected, model.PredictExpectedResponse(loaded, Token));
                AssertSameValues(simulated, model.Simulate(loaded, 71, Token));
            }

            // The other way round, the file has no link.
            AssertSameValues(byHand.PredictExpectedResponse(fitByHand, Token),
                Doses(spec).PredictExpectedResponse(Reload(fitByHand), Token));

            // Without the response, new rows can have a name of their own, or another distribution.
            var rows = new Model();
            var beta = rows.Coefficients("beta", loaded["beta"].Schema!, new Normal(0, 1));
            rows.Outcome("next", new Normal(Functions.Gather(beta.Values, [1]), 1), 1);
            Assert.Equal(fit["beta"].Draws(1), rows.PredictExpectedResponse(loaded, Token)["next"].Draws());
        }

        static Model Declare(RegressionSpec spec, Action<Model, Expr> declare)
        {
            var model = new Model();
            var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
            declare(model, spec.LinearPredictor(beta));
            return model;
        }
    }

    [Fact]
    public void AFileOfAnOlderVersionHasNoCheckOfTheLikelihood()
    {
        var bytes = Save(Fit(Doses(Binary)));
        foreach (var version in (int[])[1, 2])
        {
            // The means are wrong, as before. Nothing in the file shows that.
            _ = Doses(Counts()).PredictExpectedResponse(AsVersion(version, bytes)(), Token);
        }
    }

    // A name in a file can hold a control sequence that clears a terminal, or a line break that adds a line to a log.
    [Fact]
    public void AMessageEscapesANameFromTheFile()
    {
        var bytes = Save(Fit(Items()));
        foreach (var (index, declare) in new (int, Func<Model>)[] { (0, () => Items()), (1, OneParameter) })
        {
            var load = Change(bytes, (manifest, _) =>
                manifest["content"]!["parameters"]![index]!["name"] = "x\u001b[2J\r\nadded line");
            var error = Assert.Throws<ArgumentException>(() => declare().PredictExpectedResponse(load(), Token));
            Assert.Contains("[2J", error.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(error.Message, char.IsControl);
        }

        var renamed = Change(bytes, (manifest, _) =>
            manifest["content"]!["responses"]![0]!["distribution"] = "x\u001b[2J\r\nadded line");
        var message = Assert.Throws<ArgumentException>(() => Items().PredictExpectedResponse(renamed(), Token)).Message;
        Assert.Contains("[2J", message, StringComparison.Ordinal);
        Assert.DoesNotContain(message, char.IsControl);

        static Model OneParameter()
        {
            var model = new Model();
            model.Deterministic("double", 2 * model.Parameter("item", new Normal(0, 1), new Dimension("row", 2)));
            return model;
        }
    }

    [Fact]
    public void DrawsInMemoryStillNeedTheirOwnModel()
    {
        var fit = Fit(Items());
        Assert.StartsWith("Use draws of 'item' from this model.",
            Assert.Throws<ArgumentException>(() => Items().PredictExpectedResponse(fit, Token)).Message, StringComparison.Ordinal);
        var process = Fit(Process());
        Assert.Throws<ArgumentException>(() => Process().PredictGaussianProcess("y", process, [0.25], cancellationToken: Token));
    }

    [Fact]
    public void ALogLikelihoodStillNeedsTheOriginalFit() =>
        Assert.StartsWith("TrainingDataRequired. ", Assert.Throws<InvalidOperationException>(
            () => Items().LogLikelihood(Reload(Fit(Items())), "y", Token)).Message, StringComparison.Ordinal);

    [Fact]
    public void ElementNamesInAnotherOrderFail()
    {
        var loaded = Reload(Fit(Sites(["Leeds", "York"])));
        var expected = Sites(["Leeds", "York"]).PredictExpectedResponse(loaded, Token);
        var actual = Sites(null).PredictExpectedResponse(loaded, Token);
        foreach (var name in new[] { "double", "y" })
        {
            Assert.Equal(expected[name].Draws(0), actual[name].Draws(0));
            Assert.Equal(expected[name].Draws(1), actual[name].Draws(1));
        }

        AssertMismatch("elements of 'rate'", () => Sites(["York", "Leeds"]).PredictExpectedResponse(loaded, Token));
        AssertMismatch("elements of 'rate'", () => Sites(["Leeds", "york"]).PredictExpectedResponse(loaded, Token));

        // A model can add names to draws that had none.
        var named = Sites(["Leeds", "York"]).PredictExpectedResponse(Reload(Fit(Sites(null))), Token);
        Assert.Equal(["double[Leeds]", "double[York]"], named["double"].Summaries(Token).Select(summary => summary.Name));

        static Model Sites(string[]? names)
        {
            var model = new Model();
            var site = names is null ? new Dimension("site", 2) : new Dimension("site", names);
            var rate = model.Parameter("rate", new Normal(0, 1), site);
            model.Deterministic("double", 2 * rate, site);
            model.Observe("y", new Normal(rate, 1), [0.4, -0.7]);
            return model;
        }
    }

    private static Model Items(string name = "item", int count = 2, string dimension = "row", bool positive = false)
    {
        var model = new Model();
        var row = new Dimension(dimension, count);
        var item = positive ? model.Parameter(name, new HalfNormal(1), row) : model.Parameter(name, new Normal(0, 1), row);
        var scale = model.Parameter("scale", new HalfNormal(1));
        model.Deterministic("double", 2 * item);
        model.Observe("y", new Normal(item, scale), new double[count]);
        return model;
    }

    private static Model WithoutScale()
    {
        var model = new Model();
        model.Deterministic("double", 2 * model.Parameter("item", new Normal(0, 1), new Dimension("row", 2)));
        return model;
    }

    // Data and new rows from each continuous distribution whose values have limits.
    private static Model Amounts()
    {
        var model = new Model();
        var size = model.Parameter("size", new LogNormal(0, 0.5));
        model.Observe("errors", new HalfNormal(size), [0, 0.4, 1.7]);
        model.Observe("costs", new LogNormal(size, 1), [0.6, 5.2]);
        model.Observe("shares", new Beta(size, 2), [0.1, 0.45, 0.8]);
        model.Outcome("next error", new HalfNormal(size), 2);
        model.Outcome("next cost", new LogNormal(size, 1), 2);
        model.Outcome("next share", new Beta(size, 2), 2);
        return model;
    }

    private static Model Line(double[] x, string name)
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>(name, x, Center.Mean).Build();
        var model = new Model();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 2));
        model.Observe("y", new RegressionSpec(design, Response.Gaussian([0.1, 0.9, 3.2, 5.1]), Link.Identity), beta,
            model.Parameter("sigma", new HalfNormal(1)));
        return model;
    }

    private static RegressionSpec Binary { get; } = new(DoseDesign(), Response.Binomial([1, 2, 4, 7], 8), Link.Logit);

    private static RegressionSpec Counts(Offset? offset = null) =>
        new(DoseDesign(), Response.Poisson([1, 2, 4, 7]), Link.Log, offset);

    private static DesignMatrix DoseDesign() =>
        new DesignMatrixBuilder().Intercept().Continuous<double>("dose", [0, 1, 2, 3]).Build();

    private static Model Doses(RegressionSpec spec)
    {
        var model = new Model();
        model.Observe("y", spec, model.Coefficients("beta", spec.Design.Schema, new Normal(0, 1)));
        return model;
    }

    private static Model Schools() => DeclareSchools([0, 2, 4, 0, 2, 4], ["C", "A", "B"]).Model;

    private static (Model Model, CoefficientExpr Beta, GroupEffect Effects, RegressionSpec Spec) DeclareSchools(
        double[] ages, string[] keys)
    {
        var age = Series.Create(ages, name: "age");
        var school = Series.Create(["B", "A", "C", "B", "C", "A"], name: "school",
            categories: new CategorySet<string>(keys, ordered: true));
        var slope = Continuous(age, Center.Mean, Scale.SampleStandardDeviation);
        var spec = Gaussian(Series.Create([0.3, -0.4, 0.5, 0.7, -0.8, 0.1], name: "y"))
            .On(Intercept + ((Intercept + slope) | school));
        var model = new Model();
        var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
        var effects = model.GroupEffects("school", spec.Varying[0],
            GaussianGroupPrior.Correlated([new HalfNormal(1), new HalfNormal(0.5)], CorrelationPrior.Lkj(2)));
        model.Observe("y", spec, beta, varying: [effects], standardDeviation: 0.5);
        return (model, beta, effects, spec);
    }

    private static Model Process(double[]? inputs = null, double[]? values = null, double noise = 0.5,
        GaussianProcessKernel kernel = GaussianProcessKernel.SquaredExponential)
    {
        var model = new Model();
        model.ObserveGaussianProcess("y", inputs ?? s_inputs, values ?? s_values,
            model.Parameter("length", new HalfNormal(1)),
            model.Parameter("variance", new HalfNormal(1)), model.Parameter("noise", new HalfNormal(noise)), kernel: kernel);
        return model;
    }

    private static Model Curve(double[]? inputs = null, GaussianProcessKernel kernel = GaussianProcessKernel.SquaredExponential)
    {
        var model = new Model();
        var curve = model.GaussianProcess("curve", inputs ?? s_inputs, model.Parameter("length", new HalfNormal(1)),
            1, kernel, jitter: 1e-6);
        model.Observe("y", new Normal(curve.Values, 0.5), s_values);
        return model;
    }

    private static Posterior Fit(Model model) =>
        model.Sample(new NutsOptions(7) { Chains = 2, Warmup = 30, Draws = 20 }, cancellationToken: Token);

    private static void AssertMismatch(string part, Action predict)
    {
        var message = Assert.Throws<ArgumentException>(predict).Message;
        Assert.StartsWith("The draws come from a file and do not match this model. ", message, StringComparison.Ordinal);
        Assert.Contains(part, message, StringComparison.Ordinal);
    }
}
