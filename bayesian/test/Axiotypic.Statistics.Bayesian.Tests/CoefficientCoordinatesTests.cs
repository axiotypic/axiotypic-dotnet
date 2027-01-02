// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.SavedPosteriorFiles;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

namespace Axiotypic.Statistics.Bayesian;

public sealed class CoefficientCoordinatesTests
{
    private const ParameterCoordinates Values = ParameterCoordinates.Values;
    private const ParameterCoordinates Standardized = ParameterCoordinates.Standardized;

    private static readonly double[] s_dose = [-1, 0, 2, 4];
    private static readonly double[] s_age = [0.5, -1, 1, 0];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static DesignMatrix Design(double[] dose, string name = "dose", Center center = default) =>
        new DesignMatrixBuilder().Intercept().Continuous<double>(name, dose, center).Continuous<double>("age", s_age).Build();

    // The intercept has a fixed scale, and the slopes share one that the model estimates.
    private static Model Declare(ParameterCoordinates? coordinates, bool studentT = false, DesignMatrix? other = null)
    {
        var design = other ?? Design(s_dose);
        var model = new Model();
        var mean = model.Parameter("mean", new Normal(0, 1));
        var spread = model.Parameter("spread", new HalfNormal(1));
        var location = Functions.Concat(0, mean, mean);
        var scale = Functions.Concat(5, spread, spread);
        RealDistribution prior = studentT ? new StudentT(model.Parameter("freedom", new Gamma(6, 1)), location, scale)
            : new Normal(location, scale);
        var beta = coordinates is { } choice ? model.Coefficients("beta", design.Schema, prior, choice)
            : model.Coefficients("beta", design.Schema, prior);
        model.Observe("y", new RegressionSpec(design, Response.Gaussian([0.1, 0.9, 3.2, 5.1]), Link.Identity), beta, 1);
        model.Deterministic("difference", Contrast.Difference(design, 3, 0).Evaluate(beta));
        return model;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BothFormsHaveTheSameDensityAfterTheChangeOfVariables(bool studentT)
    {
        double[] shared = [0.4, Math.Log(0.6), .. studentT ? (double[])[Math.Log(3.5)] : []];
        double[] z = [0.8, -1.4, 2.1];
        double[] beta = [5 * 0.8, 0.4 + (0.6 * -1.4), 0.4 + (0.6 * 2.1)];
        var standardized = Declare(Standardized, studentT).Compile();
        var gradient = new double[shared.Length + 3];
        Assert.Equal(Declare(Values, studentT).Compile().Evaluate([.. shared, .. beta], gradient) + Math.Log(5 * 0.6 * 0.6),
            standardized.Evaluate([.. shared, .. z], gradient), 1e-10);
        GraphTests.CheckGradient(standardized, [.. shared, .. z]);
    }

    [Fact]
    public void ValuesIsTheFormOfTheOtherMethod()
    {
        var (expected, actual) = (Fit(Declare(null)), Fit(Declare(Values)));
        Assert.Equal(expected.Variables.Select(v => v.Name), actual.Variables.Select(v => v.Name));
        Assert.All(expected.Variables, variable => Assert.All(Enumerable.Range(0, variable.Length),
            i => Assert.Equal(variable.Draws(i), actual[variable.Name].Draws(i))));

        // A prior without a standardized form works here.
        var model = new Model();
        var schema = Design(s_dose).Schema;
        Assert.Same(schema, model.Coefficients("beta", schema, new Gamma(2, 1), Values).Schema);
        Assert.Equal(["beta"], model.Compile().Parameters.Select(p => p.Name));
    }

    // The standardized values are not coefficients. A prediction from them would be wrong, so they have no design.
    [Fact]
    public void StandardizedCoefficientsKeepTheirDesignAndTheSampledValuesOnlyItsNames()
    {
        var schema = Design(s_dose).Schema;
        var model = new Model();
        var spread = model.Parameter("spread", new HalfNormal(1));
        var beta = model.Scope("study").Coefficients("beta", schema, new StudentT(4, 1, spread), Standardized);
        Assert.Same(schema, beta.Schema);
        Assert.Equal(["spread", "study.beta.z"], model.Compile().Parameters.Select(p => p.Name));
        foreach (var draws in new DrawSet[] { model.SamplePrior(20, 1, Token), model.PredictExpectedResponse(model.SamplePrior(20, 1, Token), Token) })
        {
            Assert.Same(schema, draws["study.beta"].Schema);
            Assert.True(draws["study.beta"].IsDeterministic);
            Assert.Equal("study.beta[dose]", draws["study.beta"].Summary(1, 0.9, Token).Name);
        }

        var prior = model.SamplePrior(20, 1, Token);
        Assert.Null(prior["study.beta.z"].Schema);
        Assert.Equal("study.beta.z[dose]", prior["study.beta.z"].Summary(1, 0.9, Token).Name);
        var batch = prior.BeginUpdate();
        Assert.Same(schema, batch.FittedCoefficients("study.beta").Schema);
        Assert.Throws<ArgumentException>("name", () => batch.FittedCoefficients("study.beta.z"));
        for (var i = 0; i < prior.Draws; i++)
        {
            var draw = prior.GetDraw(0, i);
            Assert.Equal(1 + (draw["spread"] * draw["study.beta.z", 2]), draw["study.beta", 2], 12);
        }
    }

    // A dimension refuses a repeated name, but two columns of a design can have one.
    [Fact]
    public void TwoColumnsCanHaveTheSameName()
    {
        var group = Series.Create(["a", "b", "a", "b"], name: "g", categories: new CategorySet<string>(["a", "b"], ordered: false));
        var schema = Gaussian(Series.Create([1.0, 2, 3, 4], name: "y")).On(Intercept + group + Series.Create(s_dose, name: "g[b]")).Design.Schema;
        Assert.Equal(["Intercept", "g[b]", "g[b]"], schema.Columns.Select(column => column.DisplayName));
        var model = new Model();
        model.Coefficients("beta", schema, new Normal(0, 1), Standardized);
        var draws = model.SamplePrior(5, 1, Token);
        Assert.Equal("beta.z[1]", draws["beta.z"].Summary(1, 0.9, Token).Name);
        Assert.Equal("beta[g[b]]", draws["beta"].Summary(1, 0.9, Token).Name);
    }

    [Fact]
    public void PredictionsFromStandardizedCoefficientsUseTheDesign()
    {
        var model = Declare(Standardized);
        var fit = Fit(model);
        var loaded = Reload(fit);
        ReadOnlyDataFrame rows = [ReadOnlySeries.Create([1.0, 3], name: "dose"), ReadOnlySeries.Create([0.5, -2], name: "age")];
        double[][] encoded = [[1, 1, 0.5], [1, 3, -2]];
        var exported = model.Compile().ToPredictor(fit, "y", new PredictorOptions { UseDoublePrecision = true }, Token).Predict(rows);
        foreach (var draws in new[] { fit, loaded })
        {
            var batch = draws.BeginUpdate();
            var beta = batch.FittedCoefficients("beta");
            batch.Outcome("next", new Normal(Functions.Dot(beta.Schema.Transform(rows), beta), 1), 2);
            var predicted = batch.PredictExpectedResponse(draws, Token)["next"];
            for (var row = 0; row < 2; row++)
            {
                double[] expected = [.. Enumerable.Range(0, fit.Chains).SelectMany(chain => Enumerable.Range(0, fit.Draws).Select(i =>
                    encoded[row].Select((value, column) => value * fit.GetDraw(chain, i)["beta", column]).Sum()))];
                Assert.All(predicted.Draws(row).ToArray(), (value, i) => Assert.Equal(expected[i], value, 1e-12));
                Assert.Equal(expected.Average(), exported[row], 1e-12);
            }
        }

        // The contrast of the last row with the first adds 5 doses and takes half a unit of age away.
        Assert.All(fit["difference"].Draws().ToArray(), (value, i) =>
            Assert.Equal((5 * fit["beta"].Draws(1)[i]) - (0.5 * fit["beta"].Draws(2)[i]), value, 1e-12));
    }

    // The group means take their center from the population coefficient, which is a calculation here.
    [Theory]
    [InlineData(GroupCoordinates.GroupMeans)]
    [InlineData(GroupCoordinates.StandardNormal)]
    public void GroupEffectsAcceptStandardizedCoefficients(GroupCoordinates groups)
    {
        var school = Series.Create(["A", "B", "A", "B"], name: "school", categories: new CategorySet<string>(["A", "B"], ordered: false));
        var spec = Gaussian(Series.Create([1.0, 2, 3, 5], name: "y")).On(Intercept + (Intercept | school));
        double Density(ParameterCoordinates coordinates, double sampled)
        {
            var model = new Model();
            var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(1, 2), coordinates);
            var effects = model.GroupEffects("school", spec.Varying[0], GaussianGroupPrior.Diagonal(new HalfNormal(1)), beta, groups);
            model.Observe("y", spec, beta, 1, varying: [effects]);
            return model.Compile().Evaluate([sampled, Math.Log(0.7), 0.3, -0.8], new double[4]);
        }

        Assert.Equal(Density(Values, 1 + (2 * 0.6)) + Math.Log(2), Density(Standardized, 0.6), 1e-12);
    }

    [Fact]
    public void ASavedPosteriorNeedsTheSameDesignAndForm()
    {
        static Model Create(ParameterCoordinates coordinates, double lastDose = 4, string name = "dose") =>
            Declare(coordinates, other: Design([-1, 0, 2, lastDose], name, Center.Mean));

        var fit = Fit(Create(Standardized));
        var loaded = Reload(fit);
        Assert.Equal(fit["difference"].Draws(), loaded["difference"].Draws());
        var expected = Create(Standardized).PredictExpectedResponse(loaded, Token)["difference"].Draws();
        Assert.Equal(fit["difference"].Draws(), expected);
        AssertMismatch("The elements of 'beta.z'", () => Create(Standardized, name: "other").PredictExpectedResponse(loaded, Token));

        // The names of the columns agree here, and only the design of beta has the mean that the doses lose.
        AssertMismatch("The design of 'beta'", () => Create(Standardized, lastDose: 5).PredictExpectedResponse(loaded, Token));
        AssertMismatch("omit 'beta'", () => Create(Standardized).PredictExpectedResponse(loaded.Keep("mean", "spread", "beta.z"), Token));
        var kept = Reload(fit.Keep("mean", "spread", "beta.z", "beta"));
        Assert.Equal(expected, Create(Standardized).PredictExpectedResponse(kept, Token)["difference"].Draws());
        AssertMismatch("'beta' where the file has 'beta.z'", () => Create(Values).PredictExpectedResponse(loaded, Token));
        var values = Reload(Fit(Declare(Values)));
        AssertMismatch("'beta.z' where the file has 'beta'", () => Declare(Standardized).PredictExpectedResponse(values, Token));

        static void AssertMismatch(string expected, Action action) =>
            Assert.Contains(expected, Assert.Throws<ArgumentException>(action).Message, StringComparison.Ordinal);
    }

    // The location is the logarithm of x and the scale is x + 1, so the prior of the slopes is undefined for some x.
    [Theory]
    [InlineData(false, Values)]
    [InlineData(false, Standardized)]
    [InlineData(true, Values)]
    [InlineData(true, Standardized)]
    public void TheLocationAndTheScaleMustBeValid(bool inScale, ParameterCoordinates coordinates)
    {
        var design = Design(s_dose);
        var (model, _, beta) = Create();
        var invalid = inScale ? -2 : -0.5;
        CheckRejection(model.Compile());
        model.Outcome("next", new Normal(Functions.Dot(design, beta), 1), 4);
        CheckRejection(model.Compile());
        Assert.Throws<ArithmeticException>(() => model.SamplePrior(200, 1, Token));
        Assert.Equal(1, Assert.IsType<BestFit>(FindBestFit(1).Value)["x"].Value, 1e-6);

        // No case has a highest likelihood. It rises toward the edge of the valid values of x.
        var result = FindBestFit(invalid).Value;
        if (coordinates == Standardized && !inScale)
        {
            // The standardized values can offset any logarithm of x. This leaves a narrow ridge, where a search from some
            // starting points reports a fit just above the edge. A fit must never have an x without a logarithm.
            Assert.True(result is not BestFit fit || fit["x"].Value > 0);
        }
        else
        {
            Assert.IsNotType<BestFit>(result);
        }

        BestFitResult FindBestFit(double observed)
        {
            var (fitted, x, slopes) = Create();
            fitted.Observe("measured", new Normal(x, 1), [observed]);
            fitted.Observe("y", new RegressionSpec(design, Response.Gaussian([0.1, 0.9, 3.2, 5.1]), Link.Identity), slopes, 1);
            return fitted.FitMaximumLikelihood(new BestFitOptions(1) { Searches = 1 }, [[0.5, 0, 0, 0]], Token);
        }

        (Model Model, Expr X, CoefficientExpr Beta) Create()
        {
            var created = new Model();
            var x = created.Parameter("x", new Normal(0, 1));
            var prior = inScale ? new Normal(0, Functions.Concat(5, x + 1, x + 1)) : new Normal(Functions.Log(x), 1);
            return (created, x, created.Coefficients("beta", design.Schema, prior, coordinates));
        }

        void CheckRejection(CompiledModel compiled)
        {
            GraphTests.CheckGradient(compiled, [0.25, 0.5, -1, 2]);
            Assert.Equal(double.NegativeInfinity, compiled.Evaluate([invalid, 0.5, -1, 2], new double[4]));
        }
    }

    // Inputs pair with the columns by position. Coefficients have a design, and no groups or element names.
    [Theory]
    [InlineData(Values)]
    [InlineData(Standardized)]
    public void TheNamesOfTheInputsDoNotMatter(ParameterCoordinates coordinates)
    {
        var schema = Design(s_dose).Schema;
        var groups = GroupIndex.Create(Series.Create(["a", "b", "c"], name: "group"), ["a", "b", "c"]);
        Dimension[] dimensions = [new("column", ["Intercept", "dose", "age"]), new("column", ["age", "dose", "Intercept"]),
            Dimension.ForGroups(groups)];
        foreach (var inputs in dimensions)
        {
            var model = new Model();
            var prior = new StudentT(model.Parameter("freedom", new Gamma(6, 1), inputs),
                model.Parameter("location", new Normal(0, 1), inputs), model.Parameter("scale", new HalfNormal(1), inputs));
            var beta = model.Coefficients("beta", schema, prior, coordinates).Values;
            Assert.Throws<ArgumentException>("groups", () => beta[groups]);
            for (var i = 0; i < dimensions.Length; i++)
            {
                model.Parameter($"next{i}", new Normal(beta, 1), dimensions[i]);
            }
        }
    }

    [Fact]
    public void AnInvalidCallLeavesTheModelUnchanged()
    {
        var model = new Model();
        var schema = Design(s_dose).Schema;
        var pair = model.Parameter("pair", new HalfNormal(1), new Dimension("pair", 2));
        model.Parameter("taken.z", new Normal(0, 1));
        var normal = new Normal(0, 1);
        Assert.Throws<ArgumentNullException>("name", () => model.Coefficients(null!, schema, normal, Standardized));
        Assert.Throws<ArgumentException>("name", () => model.Coefficients("pair", schema, normal, Standardized));
        Assert.Throws<ArgumentException>("name", () => model.Coefficients("taken", schema, normal, Standardized));
        Assert.Throws<ArgumentNullException>("schema", () => model.Coefficients("beta", null!, normal, Standardized));
        Assert.Throws<ArgumentNullException>("prior", () => model.Coefficients("beta", schema, null!, Standardized));
        Assert.Throws<ArgumentException>("prior", () => model.Coefficients("beta", schema, new Normal(0, pair), Standardized));
        Assert.Throws<ArgumentException>("prior", () => model.Coefficients("beta", schema, new Gamma(2, 1), Standardized));
        Assert.Throws<ArgumentOutOfRangeException>("coordinates", () => model.Coefficients("beta", schema, normal, (ParameterCoordinates)2));
        Assert.Equal(["pair", "taken.z"], model.Compile().Parameters.Select(p => p.Name));
        model.Coefficients("beta", schema, normal, Standardized);
        Assert.Equal(["pair", "taken.z", "beta.z"], model.Compile().Parameters.Select(p => p.Name));
    }

    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(false)]
    [InlineData(true)]
    public void BothFormsGiveTheSamePosterior(bool studentT)
    {
        var fits = new[] { Values, Standardized }.Select((coordinates, i) =>
        {
            var fit = Slopes(rows: 100, seed: 2351, coordinates, studentT).Sample(
                new NutsOptions((ulong)(35 + i)) { Warmup = 1000, Draws = 4000, TargetAcceptance = 0.95 }, cancellationToken: Token);
            var check = fit.CheckSampling();
            Assert.True(check.Passed, $"{coordinates}. {check}");
            return fit;
        }).ToArray();
        foreach (var name in new[] { "spread", "beta" })
        {
            for (var i = 0; i < fits[0][name].Length; i++)
            {
                var left = fits[0][name].Summary(i, 0.95, Token);
                var right = fits[1][name].Summary(i, 0.95, Token);
                var error = double.Hypot(left.MonteCarloStandardError, right.MonteCarloStandardError);
                Assert.True(Math.Abs(left.Mean - right.Mean) <= 5 * error, $"{left} {right}");
            }
        }
    }

    // One dataset can pass on one platform and fail on another, so the limits are for the totals. In 40 other fits of each
    // kind the better form passed 39 and 40, and the other form 10 and 5.
    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(6, Standardized)]
    [InlineData(2000, Values)]
    public void TheBetterFormDependsOnTheNumberOfRows(int rows, ParameterCoordinates better)
    {
        var passed = new bool[20];
        Parallel.For(0, passed.Length, new ParallelOptions { CancellationToken = Token }, i =>
        {
            var coordinates = i % 2 == 0 ? better : 1 - better;
            passed[i] = Slopes(rows, (ulong)(i / 2), coordinates).Sample(new NutsOptions((ulong)i) { MaxDegreeOfParallelism = 1 },
                cancellationToken: Token).CheckSampling().Passed;
        });
        Assert.InRange(passed.Where((_, i) => i % 2 == 0).Count(p => p), 9, 10);
        Assert.InRange(passed.Where((_, i) => i % 2 == 1).Count(p => p), 0, 6);
    }

    // Ten slopes with a common scale, and readings with a standard deviation of 3.
    private static Model Slopes(int rows, ulong seed, ParameterCoordinates coordinates, bool studentT = false)
    {
        const int Count = 10;
        var rng = new Philox((2_352UL << 32) | seed);
        var truth = Draw(Count);
        var builder = new DesignMatrixBuilder().Intercept();
        var y = Draw(rows).Select(e => 3 * e).ToArray();
        for (var k = 0; k < Count; k++)
        {
            var x = Draw(rows);
            builder = builder.Continuous<double>($"x{k}", x);
            y = [.. y.Zip(x, (value, v) => value + (truth[k] * v))];
        }

        var design = builder.Build();
        var model = new Model();
        var spread = model.Parameter("spread", new HalfNormal(2));
        var scale = Functions.Concat([5, .. Enumerable.Repeat(spread, Count)]);
        RealDistribution prior = studentT ? new StudentT(4, 0, scale) : new Normal(0, scale);
        var beta = model.Coefficients("beta", design.Schema, prior, coordinates);
        model.Observe("y", new RegressionSpec(design, Response.Gaussian(y), Link.Identity), beta, 3);
        return model;

        double[] Draw(int n) => [.. Enumerable.Range(0, n).Select(_ => NormalDistribution.Standard.Sample(rng))];
    }
}
