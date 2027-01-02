// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Formulas;
using static Axiotypic.Statistics.Bayesian.SavedPosteriorFiles;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

namespace Axiotypic.Statistics.Bayesian;

public sealed class GroupCoordinatesTests
{
    private static readonly string[] s_paths = ["school.intercept", "school.slope1", "school.slope2"];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // Six rows from three schools. School D has no rows. The population columns have another order than the varying columns.
    private static Schools Declare(int columns, bool correlated, GroupCoordinates? coordinates, bool population = true)
    {
        var age = Series.Create([-1d, -1, 0, 1, 1, 0], name: "age");
        var study = Series.Create([-1d, 1, 1, 1, -1, -1], name: "study");
        var school = Series.Create(["B", "A", "C", "B", "C", "A"], name: "school",
            categories: new CategorySet<string>(["A", "B", "C", "D"]));
        var line = columns == 1 ? Intercept : columns == 2 ? Intercept + age : Intercept + age + study;
        var spec = Binomial(Series.Create([3, 4, 5, 7, 8, 5], name: "y"), 10)
            .On((population ? Intercept + study + age : Intercept + study)
                + Varying(line, school, correlated ? Covariance.Unstructured : Covariance.Diagonal));
        var scales = Enumerable.Range(0, columns).Select(i => new HalfNormal(i == 0 ? 1 : 0.5)).ToArray();
        var prior = correlated && columns > 1
            ? GaussianGroupPrior.Correlated(scales, CorrelationPrior.Lkj(2)) : GaussianGroupPrior.Diagonal(scales);
        var model = new Model();
        var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
        var effects = coordinates is { } choice
            ? model.GroupEffects("school", spec.Varying[0], prior, beta, choice)
            : model.GroupEffects("school", spec.Varying[0], prior);
        model.Observe("y", spec, beta, varying: [effects]);
        return new Schools(model, beta, effects, spec);
    }

    private sealed record Schools(Model Model, CoefficientExpr Beta, GroupEffect Effects, RegressionSpec Spec);

    [Theory]
    [InlineData(1, false, true)]
    [InlineData(2, false, true)]
    [InlineData(2, true, true)]
    [InlineData(3, true, true)]
    [InlineData(2, false, false)]
    [InlineData(2, true, false)]
    public void BothFormsHaveTheSameDensityAfterTheChangeOfVariables(int columns, bool correlated, bool population)
    {
        var standard = Declare(columns, correlated, GroupCoordinates.StandardNormal, population).Model.Compile();
        var means = Declare(columns, correlated, GroupCoordinates.GroupMeans, population).Model.Compile();
        double[] beta = population ? [0.25, -0.4, 0.5] : [0.25, -0.4];

        // The population value of each varying column. Age comes last in the population.
        double[] center = [0.25, population ? 0.5 : 0, -0.4];
        double[] scale = [0.5, 0.25, 0.4];
        double[][] z = [[1, -1, 0, 0.5], [-1, 0, 1, -0.5], [0.5, -1, 1, 2]];

        // Factors of the correlations 0.6, -0.8 and -0.192, by hand. The coordinate of a correlation is a log odds.
        double[][] factor = correlated ? [[1], [0.6, 0.8], [-0.8, 0.36, 0.48]] : [[1], [0, 1], [0, 0, 1]];
        double[] logits = [Math.Log(4), -Math.Log(9), Math.Log(4)];
        var values = new Dictionary<string, double[]>
        {
            ["beta"] = beta,
            ["school.correlation.logits"] = logits[..(columns * (columns - 1) / 2)],
        };
        var effects = new double[columns][];
        var logDeterminant = 0.0;
        for (var i = 0; i < columns; i++)
        {
            var path = Path(i, columns);
            effects[i] = [.. Enumerable.Range(0, 4)
                .Select(g => scale[i] * Enumerable.Range(0, i + 1).Sum(j => factor[i][j] * z[j][g]))];
            values[$"{path}.scale"] = [Math.Log(scale[i])];
            values[$"{path}.z"] = z[i];
            values[$"{path}.mean"] = [.. effects[i].Select(u => center[i] + u)];
            logDeterminant += 4 * Math.Log(scale[i] * factor[i][i]);
        }

        var first = Position(standard);
        var second = Position(means);
        var gradient = new double[first.Length];
        Assert.Equal(standard.Evaluate(first, gradient) - logDeterminant, means.Evaluate(second, gradient), 1e-10);
        GraphTests.CheckGradient(means, second);
        var before = At(standard, first);
        var after = At(means, second);
        for (var i = 0; i < columns; i++)
        {
            for (var g = 0; g < 4; g++)
            {
                Assert.Equal(effects[i][g], before[$"{Path(i, columns)}.effect"][g], 1e-12);
                Assert.Equal(effects[i][g], after[$"{Path(i, columns)}.effect"][g], 1e-12);
            }
        }

        double[] Position(CompiledModel model)
        {
            double[] position = [.. model.Parameters.SelectMany(p => values[p.Name])];
            Assert.Equal(model.CoordinateCount, position.Length);
            return position;
        }
    }

    private static string Path(int column, int columns) => columns == 2 && column == 1 ? "school.slope" : s_paths[column];

    private static Dictionary<string, double[]> At(CompiledModel model, double[] position)
    {
        var variables = model.Outputs.Select(o =>
            new VariableDraws(1, 1, o.Name, o.Expression.Length, o.Dimension, null, true)).ToArray();
        model.EvaluateOutputs(position, new double[model.OutputWorkspaceLength], variables, 0, 0, 0);
        return variables.ToDictionary(v => v.Name, v => Enumerable.Range(0, v.Length).Select(i => v.Draws(i)[0]).ToArray());
    }

    [Fact]
    public void OnlyTheSampledValuesHaveOtherNames()
    {
        string[] shared = ["beta", "school.intercept.scale", "school.slope.scale", "school.correlation.logits"];
        Assert.Equal([.. shared, "school.intercept.z", "school.slope.z"], Names(GroupCoordinates.StandardNormal));
        Assert.Equal([.. shared, "school.intercept.mean", "school.slope.mean"], Names(GroupCoordinates.GroupMeans));
        var fit = Fit(Declare(2, true, GroupCoordinates.GroupMeans).Model);
        Assert.Equal("school.intercept.mean[A]", fit["school.intercept.mean"].Summary(0, 0.95, Token).Name);
        for (var draw = 0; draw < fit.Draws; draw++)
        {
            var values = fit.GetDraw(0, draw);
            Assert.Equal(values["school.intercept.mean", 1], values["beta", 0] + values["school.intercept.effect", 1], 12);
            Assert.Equal(values["school.slope.mean", 1], values["beta", 2] + values["school.slope.effect", 1], 12);
        }

        static IEnumerable<string> Names(GroupCoordinates coordinates) =>
            Declare(2, true, coordinates).Model.Compile().Parameters.Select(p => p.Name);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheDefaultFormIsTheStandardNormalForm(bool correlated)
    {
        var expected = Fit(Declare(2, correlated, null).Model);
        var actual = Fit(Declare(2, correlated, GroupCoordinates.StandardNormal).Model);
        Assert.Equal(expected.Variables.Select(v => v.Name), actual.Variables.Select(v => v.Name));
        Assert.All(expected.Quantities, quantity =>
            Assert.Equal(quantity.Draws(), actual.GetQuantity(quantity.Variable.Name, quantity.Element).Draws()));
    }

    [Fact]
    public void APredictorNamedInterceptIsNotTheIntercept()
    {
        var design = new DesignMatrixBuilder().Continuous<double>("Intercept", [-1, 0, 1]).Build();
        var local = new DesignMatrixBuilder(3).Intercept().Build();
        var groups = GroupIndex.Create(Series.Create(["A", "B", "A"], name: "school"), ["A", "B"]);
        var spec = new RegressionSpec(design, Response.Gaussian([0d, 1, 2]), Link.Identity).WithVarying(groups, local);
        var model = new Model();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
        _ = model.GroupEffects("school", spec.Varying[0], GaussianGroupPrior.Diagonal(new HalfNormal(1)), beta,
            GroupCoordinates.GroupMeans);
        var draws = model.SamplePrior(5, 3, Token);
        Assert.All([0, 1], group =>
            Assert.Equal(draws["school.intercept.mean"].Draws(group), draws["school.intercept.effect"].Draws(group)));
    }

    // With the scales and the correlation of its own draw, each pair of effects gives back two standard normal values.
    [Fact]
    public void PriorDrawsHaveTheStatedScalesAndCorrelation()
    {
        const int Draws = 20_000;
        var draws = Declare(2, true, GroupCoordinates.GroupMeans).Model.SamplePrior(Draws, 67, Token);
        double[] sums = new double[5];
        for (var i = 0; i < Draws; i++)
        {
            var draw = draws.GetDraw(0, i);
            var rho = draw["school.correlation"];
            var first = draw["school.intercept.effect", 3] / draw["school.intercept.scale"];
            var second = ((draw["school.slope.effect", 3] / draw["school.slope.scale"]) - (rho * first)) / Math.Sqrt(1 - (rho * rho));
            double[] terms = [first, second, first * first, second * second, first * second];
            for (var j = 0; j < terms.Length; j++)
            {
                sums[j] += terms[j] / Draws;
            }
        }

        // The variance of one term is 1 for a value or a product and 2 for a square. Allow five standard errors.
        var limit = 5 / Math.Sqrt(Draws);
        Assert.InRange(sums[0], -limit, limit);
        Assert.InRange(sums[1], -limit, limit);
        Assert.InRange(sums[2] - 1, -limit * Math.Sqrt(2), limit * Math.Sqrt(2));
        Assert.InRange(sums[3] - 1, -limit * Math.Sqrt(2), limit * Math.Sqrt(2));
        Assert.InRange(sums[4], -limit, limit);
    }

    [Fact]
    public void FittedAndNewSchoolsUseTheEffectsOfTheirDraw()
    {
        var fitted = Extend(Declare(2, true, GroupCoordinates.GroupMeans));
        var fit = Fit(fitted);
        var means = fitted.PredictExpectedResponseWithNewGroups(fit, 9, Token);
        for (var d = 0; d < fit.Draws; d++)
        {
            var draw = fit.GetDraw(1, d);
            var row = means.GetDraw(1, d);

            // School A at study 1 and age 2. Its coefficients are the sampled means themselves.
            var a = draw["school.intercept.mean", 0] + draw["beta", 1] + (2 * draw["school.slope.mean", 0]);
            Assert.Equal(10 / (1 + Math.Exp(-a)), row["same", 0], 11);
            Assert.Equal(row["same", 0], row["mixed", 1], 11);

            // School E is new. Its effects come from the scales and the correlation of the draw.
            var rng = new Philox(((UInt128)8 << 96) | 9, (uint)(fit.Draws + d));
            var (z0, z1) = (NormalDistribution.Standard.Sample(rng), NormalDistribution.Standard.Sample(rng));
            var rho = draw["school.correlation"];
            var slope = draw["school.slope.scale"] * ((rho * z0) + (Math.Sqrt(1 - (rho * rho)) * z1));
            var e = draw["beta", 0] + (draw["school.intercept.scale"] * z0) + draw["beta", 1] + (2 * (draw["beta", 2] + slope));
            Assert.Equal(10 / (1 + Math.Exp(-e)), row["mixed", 0], 11);
        }

        // A file has the same draws, and a model declared again gives the same predictions.
        var again = Extend(Declare(2, true, GroupCoordinates.GroupMeans)).PredictExpectedResponseWithNewGroups(Reload(fit), 9, Token);
        Assert.All(means.Quantities, quantity =>
            Assert.Equal(quantity.Draws(), again.GetQuantity(quantity.Variable.Name, quantity.Element).Draws()));

        static Model Extend(Schools schools)
        {
            var (model, beta, effects, spec) = schools;
            ReadOnlyDataFrame one = [ReadOnlySeries.Create([1.0], name: "study"), ReadOnlySeries.Create([2.0], name: "age")];
            ReadOnlyDataFrame two = [ReadOnlySeries.Create([1.0, 1], name: "study"), ReadOnlySeries.Create([2.0, 2], name: "age")];
            var local = effects.Block.Design.Schema;
            var mapped = effects.ForRows(local.Transform(one), ((GroupIndex<string>)effects.Block.Groups).Map(["A"]));
            model.Outcome("same", spec, spec.Design.Schema.Transform(one), beta, varying: [mapped], trials: [10]);
            model.OutcomeWithNewGroups("mixed", spec, spec.Design.Schema.Transform(two), beta,
                [effects.ForPrediction<string>(local.Transform(two), ["E", "A"])], trials: [10, 10]);
            return model;
        }
    }

    // The effects of the groups can make up for any scale, so the observations settle no scale in either form.
    [Theory]
    [InlineData(1, false, GroupCoordinates.StandardNormal)]
    [InlineData(1, false, GroupCoordinates.GroupMeans)]
    [InlineData(2, true, GroupCoordinates.StandardNormal)]
    [InlineData(2, true, GroupCoordinates.GroupMeans)]
    public void NeitherFormHasASingleBestFit(int columns, bool correlated, GroupCoordinates coordinates)
    {
        var result = Declare(columns, correlated, coordinates).Model.FitMaximumLikelihood(new BestFitOptions(1), cancellationToken: Token);
        Assert.IsType<FlatLikelihood>(result.Value);
    }

    [Theory]
    [InlineData(GroupCoordinates.StandardNormal, GroupCoordinates.GroupMeans, "'school.intercept.mean' where the file has 'school.intercept.z'")]
    [InlineData(GroupCoordinates.GroupMeans, GroupCoordinates.StandardNormal, "'school.intercept.z' where the file has 'school.intercept.mean'")]
    public void ASavedPosteriorNeedsTheFormOfItsFit(GroupCoordinates saved, GroupCoordinates declared, string part)
    {
        var loaded = Reload(Fit(Declare(1, false, saved).Model));
        var other = Declare(1, false, declared).Model;
        var error = Assert.Throws<ArgumentException>(() => other.PredictExpectedResponse(loaded, Token));
        Assert.Contains(part, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnInvalidCallLeavesTheModelUnchanged()
    {
        var (model, beta, _, spec) = Declare(1, false, GroupCoordinates.GroupMeans);
        var block = spec.Varying[0];
        var prior = GaussianGroupPrior.Diagonal(new HalfNormal(1));
        var count = model.Compile().Parameters.Count;
        var other = new Model().Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
        Assert.Throws<ArgumentNullException>("coefficients",
            () => model.GroupEffects("other", block, prior, null!, GroupCoordinates.GroupMeans));
        Assert.Throws<ArgumentException>("coefficients",
            () => model.GroupEffects("other", block, prior, other, GroupCoordinates.StandardNormal));
        Assert.Throws<ArgumentOutOfRangeException>("coordinates",
            () => model.GroupEffects("other", block, prior, beta, (GroupCoordinates)2));
        Assert.Throws<ArgumentException>(() => model.GroupEffects("school", block, prior, beta, GroupCoordinates.GroupMeans));
        Assert.Equal(count, model.Compile().Parameters.Count);

        // The names of the form in use are checked before anything is declared.
        _ = model.Parameter("new.intercept.mean", new Normal(0, 1));
        Assert.Throws<ArgumentException>(() => model.GroupEffects("new", block, prior, beta, GroupCoordinates.GroupMeans));
        Assert.Equal(count + 1, model.Compile().Parameters.Count);
        _ = model.GroupEffects("new", block, prior, beta, GroupCoordinates.StandardNormal);
    }

    [Fact]
    public void AScopeAddsItsNameToTheGroupMeans()
    {
        var spec = Declare(1, false, null).Spec;
        var model = new Model();
        var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
        var effects = model.Scope("study").GroupEffects("school", spec.Varying[0],
            GaussianGroupPrior.Diagonal(new HalfNormal(1)), beta, GroupCoordinates.GroupMeans);
        model.Observe("y", spec, beta, varying: [effects]);
        Assert.Equal(["beta", "study.school.intercept.scale", "study.school.intercept.mean"],
            model.Compile().Parameters.Select(p => p.Name));
    }

    // Both forms have the same posterior, so the difference between two means is only Monte Carlo error. The correlated case
    // passed the sampling checks on each of 20 datasets like this one in both forms.
    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(2, true)]
    public void BothFormsGiveTheSamePosterior(int columns, bool correlated)
    {
        var (y, x, id) = Simulate(groups: 20, rows: 12, columns, seed: 1545);
        var fits = new[] { GroupCoordinates.StandardNormal, GroupCoordinates.GroupMeans }.Select((coordinates, i) =>
        {
            var model = Regression(y, x, id, 20, columns, correlated, coordinates);
            var fit = model.Sample(new NutsOptions((ulong)(67 + i)) { Warmup = 1000, Draws = 4000, TargetAcceptance = 0.95 },
                cancellationToken: Token);
            var check = fit.CheckSampling();
            Assert.True(check.Passed, $"{coordinates}. {check}");
            return fit;
        }).ToArray();
        foreach (var variable in fits[0].Variables.Where(v => !v.Name.EndsWith(".z", StringComparison.Ordinal)))
        {
            for (var i = 0; i < variable.Length; i++)
            {
                var left = variable.Summary(i, 0.95, Token);
                var right = fits[1][variable.Name].Summary(i, 0.95, Token);
                var error = Math.Sqrt(Math.Pow(left.MonteCarloStandardError, 2) + Math.Pow(right.MonteCarloStandardError, 2));
                Assert.True(Math.Abs(left.Mean - right.Mean) <= 5 * error, $"{left} {right}");
            }
        }
    }

    // One dataset can fail on one platform and pass on another, so the limit is for the total.
    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(1, 20, 2)]
    [InlineData(2, 10, 1)]
    public void GroupMeansPassTheChecksWithManyRowsPerGroup(int columns, int datasets, int most)
    {
        var failed = new string?[datasets];
        Parallel.For(0, datasets, new ParallelOptions { CancellationToken = Token }, i =>
        {
            var (y, x, id) = Simulate(groups: 30, rows: 64, columns, seed: (ulong)i);
            var model = Regression(y, x, id, 30, columns, columns > 1, GroupCoordinates.GroupMeans);
            var check = model.Sample(new NutsOptions((ulong)i) { MaxDegreeOfParallelism = 1 }, cancellationToken: Token).CheckSampling();
            failed[i] = check.Passed ? null : $"Dataset {i}. {check}";
        });
        Assert.True(failed.Count(f => f is not null) <= most, string.Join(Environment.NewLine, failed.Where(f => f is not null)));
    }

    private static (double[] Y, double[] X, int[] Group) Simulate(int groups, int rows, int columns, ulong seed)
    {
        var rng = new Philox((2_026UL << 32) | seed);
        double Draw() => NormalDistribution.Standard.Sample(rng);
        var intercepts = Enumerable.Range(0, groups).Select(_ => 2 + Draw()).ToArray();
        var slopes = Enumerable.Range(0, groups).Select(_ => columns > 1 ? 1 + Draw() : 0).ToArray();
        int[] group = [.. Enumerable.Range(0, groups * rows).Select(i => i % groups)];
        double[] x = [.. group.Select(_ => Draw())];
        return ([.. group.Select((g, i) => intercepts[g] + (slopes[g] * x[i]) + Draw())], x, group);
    }

    private static Model Regression(double[] y, double[] x, int[] group, int groups, int columns, bool correlated,
        GroupCoordinates coordinates)
    {
        string[] names = [.. Enumerable.Range(0, groups).Select(i => FormattableString.Invariant($"g{i:D2}"))];
        var school = Series.Create(group.Select(i => names[i]).ToArray(), name: "school",
            categories: new CategorySet<string>(names, ordered: false));
        var line = columns == 1 ? Intercept : Intercept + Series.Create(x, name: "x");
        var spec = Gaussian(Series.Create(y, name: "y"))
            .On(line + Varying(line, school, correlated ? Covariance.Unstructured : Covariance.Diagonal));
        var scales = Enumerable.Range(0, columns).Select(_ => new HalfNormal(2)).ToArray();
        var prior = correlated
            ? GaussianGroupPrior.Correlated(scales, CorrelationPrior.Lkj(2)) : GaussianGroupPrior.Diagonal(scales);
        var model = new Model();
        var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 5));
        var effects = model.GroupEffects("school", spec.Varying[0], prior, beta, coordinates);
        model.Observe("y", spec, beta, varying: [effects], standardDeviation: 1);
        return model;
    }
}
