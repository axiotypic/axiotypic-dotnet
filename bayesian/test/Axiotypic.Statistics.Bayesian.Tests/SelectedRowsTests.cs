// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.GaussianProcesses;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

public sealed class SelectedRowsTests
{
    private const int Rows = 4;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // Values that the terms can read. The first has one element per row.
    private sealed record Values(Model Model, Expr Row, Expr Shared, Expr Loadings)
    {
        internal Expr PositiveRow => Functions.Exp(Row);
        internal Expr PositiveShared => Functions.Exp(Shared);

        internal static Values Declare()
        {
            var model = new Model();
            return new(model, model.Parameter("row", new Normal(0, 1), new Dimension("row", Rows)),
                model.Parameter("shared", new Normal(0, 1)),
                model.Parameter("loadings", new Normal(0, 1), new Dimension("column", 3)));
        }
    }

    private static readonly double[] s_continuous = [0.3, -1.2, 2.5, 0.7];
    private static readonly double[] s_positive = [0.3, 1.2, 2.5, 0.7];
    private static readonly double[] s_fractions = [0.3, 0.12, 0.85, 0.7];
    private static readonly BinomialResponse s_successes = Response.Binomial([1, 0, 5, 3], [2, 4, 5, 9]);
    private static readonly PoissonResponse s_counts = Response.Poisson([1, 0, 5, 3]);
    private static readonly CountRange[] s_ranges = [new(1, 4), new(0, 2), new(5), new(3, 7)];

    private static readonly ValueRange[] s_reports =
        [ValueRange.Exactly(0.3), ValueRange.Above(1.2), new(1, 2.5), ValueRange.Below(0.7)];
    private static readonly double[] s_lower = [0.1, 0.5, 0.8, 0];
    private static readonly double[] s_upper = [2, 3, 4, 5];

    // One row lacks a measurement and another lacks both.
    private static readonly double[] s_vectors = [0.3, 1, double.NaN, -2, 0.5, 0.25, double.NaN, double.NaN];

    private static readonly Dictionary<string, Func<Values, Expr>> s_terms = new()
    {
        ["arithmetic"] = v => ((v.Row + v.Shared) * s_continuous / v.PositiveShared) - (-v.Row * 2),
        ["functions"] = v => Functions.Log(1 + v.PositiveRow) + Functions.Logistic(v.Row) + Functions.LogLogistic(v.Row)
            + Functions.Sqrt(v.PositiveRow) + Functions.Expm1(v.Row) + Functions.Log1mExp(-v.PositiveRow)
            + Functions.LogGamma(v.PositiveRow) + Functions.Phi(v.Row) + Functions.LogPhi(v.Row),
        ["pairs"] = v => Functions.Max(v.Row, v.Shared) + Functions.Min(v.Shared, v.Row)
            + Functions.LogAddExp(v.Row, s_continuous * v.Shared),
        ["bounded parameter"] = v => v.Model.Parameter("bounded", new Uniform(-1, 2), new Dimension("row", Rows)),
        ["custom log probabilities"] = v => new Expr(Operation.LogProbability, Rows, Functions.LogLogistic(v.Row * s_continuous))
        {
            Check = new LogProbabilityCheck("y"),
        },
        ["correlations"] = v => new Expr(Operation.PartialCorrelation, Rows, v.Row)
            + new Expr(Operation.LogSechSquaredHalf, Rows, v.Row),
        ["lookup"] = v => v.Loadings[[2, 0, 2, 1]] * v.Row[[3, 2, 1, 0]][[1, 1, 3, 0]],
        // The second row has no coefficient other than zero, and only the third row uses the first column.
        ["matrix"] = v => Functions.Dot(Matrix(3, 0, 2, 1, 0, 0, 0, 3, 0, -1, 0, 1, 0),
            v.Loadings * [1.0, 2, 3]),
        ["join"] = v => Functions.Concat(v.Shared, v.Loadings * [1.0, 2, 3]),
        ["join of long parts"] = v => Functions.Concat(v.Row[[0, 1]] * 2, v.Row[[3, 2]] * 3),
        ["totals"] = v => (Functions.Sum(v.Row * s_continuous) + Functions.LogSumExp(v.Row)) * s_continuous,
        ["running total"] = v => Functions.CumulativeSum(v.Row * s_continuous),
        ["shared by rows and a total"] = v => v.PositiveRow - Functions.LogSumExp(v.PositiveRow),
        ["curve"] = v => v.Model.GaussianProcess("curve", [0, 1, 1, 3], 1, v.PositiveShared,
            GaussianProcessKernel.Matern32).Values,
        ["approximate curve"] = v => v.Model.ApproximateGaussianProcess("curve", [0, 1, 1, 3], new HilbertSpaceBasis(1.5, 4, 5),
            1, v.PositiveShared).Values,
        ["normal"] = v => new Normal(v.Row, v.PositiveRow).LogDensities(s_continuous),
        ["normal with a common scale"] = v => new Expr(Operation.NormalData, Rows, v.Row, v.PositiveShared, s_continuous),
        ["normal prior"] = v => new Expr(Operation.NormalPrior, Rows, v.Row, data: [1, 2, Math.Log(2)]),
        ["beta"] = v => new Beta(v.PositiveRow, v.PositiveShared).LogDensities(s_fractions),
        ["beta from log odds"] = v => new Expr(Operation.BetaLogit, Rows, v.Row,
            Expr.Join(new Expr(Operation.BetaShapeFromLogit, Rows, v.Row, v.PositiveShared), v.PositiveShared)),
        ["beta from a normal quantile"] = v => new Expr(Operation.BetaProbit, Rows, v.Row,
            Expr.Join(Expr.Constant(s_positive), Expr.Constant([2, 0.5, 1, 3]))),
        ["beta prior from a complementary log-log"] = v => new Expr(Operation.BetaCloglog, Rows, v.Row,
            Expr.Join(Expr.Constant(s_positive), Expr.Constant([2, 0.5, 1, 3]))),
        ["beta-binomial"] = v => new BetaBinomial(v.PositiveRow, v.PositiveShared).LogProbabilities(s_successes),
        ["binomial"] = v => new Binomial(v.PositiveRow / (1 + v.PositiveRow)).LogProbabilities(s_successes),
        ["binomial from a log"] = v => new Binomial(Functions.Exp(-v.PositiveRow)).LogProbabilities(s_successes),
        ["binomial from log odds"] = v => new Binomial(Functions.Logistic(v.Row)).LogProbabilities(s_successes),
        ["binomial from a normal quantile"] = v => new Binomial(Functions.Phi(v.Row)).LogProbabilities(s_successes),
        ["complementary log-log"] = v => Functions.InverseCloglog(v.Row) + Functions.LogInverseCloglog(v.Row)
            + new Expr(Operation.CloglogSurvival, Rows, v.Row) + Functions.Log(1 - Functions.InverseCloglog(v.Row)),
        ["binomial from a complementary log-log"] = v =>
            new Binomial(Functions.InverseCloglog(v.Row)).LogProbabilities(s_successes),
        ["binomial from the complement of a complementary log-log"] = v =>
            new Binomial(1 - Functions.InverseCloglog(v.Row)).LogProbabilities(s_successes),
        ["beta from a complementary log-log"] = v =>
            Beta.FromMeanAndConcentration(Functions.InverseCloglog(v.Row), v.PositiveRow).LogDensities(s_fractions),
        ["Poisson"] = v => new Poisson(1 + v.PositiveRow).LogProbabilities(s_counts),
        ["Poisson from a log"] = v => new Poisson(v.PositiveRow).LogProbabilities(s_counts),
        ["Poisson ranges"] = v => new Poisson(v.PositiveRow).LogProbabilities(s_ranges),
        ["negative binomial"] = v => new NegativeBinomial(1 + v.PositiveRow, v.PositiveRow).LogProbabilities(s_counts),
        ["negative binomial from a log"] = v => new NegativeBinomial(v.PositiveRow, v.PositiveShared)
            .LogProbabilities(s_counts),
        ["negative binomial ranges"] = v => new NegativeBinomial(v.PositiveRow, v.PositiveShared).LogProbabilities(s_ranges),
        ["gamma"] = v => new Gamma(v.PositiveShared, v.PositiveRow).LogDensities(s_positive),
        ["inverse gamma"] = v => new InverseGamma(v.PositiveShared, v.PositiveRow).LogDensities(s_positive),
        ["gamma from logs"] = v => new Expr(Operation.GammaLog, Rows, v.Row, Expr.Join(v.PositiveRow, v.PositiveShared)),
        ["gamma from a scale"] = v => Gamma.FromShapeAndScale(v.PositiveShared, v.PositiveRow).LogDensities(s_positive),
        ["gamma from logs and a scale"] = v =>
            new Expr(Operation.GammaScaleLog, Rows, v.Row, Expr.Join(v.PositiveRow, v.PositiveShared)),
        ["Student t"] = v => new StudentT(1 + v.PositiveRow, v.Row, v.PositiveShared).LogDensities(s_continuous),
        ["half Student t from logs"] = v => new Expr(Operation.HalfStudentTLog, Rows, v.Row,
            Expr.Join(1 + v.PositiveShared, Expr.Join(Expr.Constant(0), v.PositiveRow))),
        ["ordered answers"] = v => Answers(v, v.Row, ["low", "middle", "high"]),
        ["ordered answers with one predictor"] = v => Answers(v, v.Shared, ["low", "middle", "high", "top"]),
        ["unordered answers"] = v => new Categorical(v.Row, v.Shared).LogProbabilities(
            new UnorderedAnswers(["home", "school", "clinic"], ["school", "clinic", "home", "school"])),
        ["grouped unordered answers"] = v => new Categorical(v.Row, v.Shared)
            .LogProbabilities(Response.Multinomial([[1, 2, 0], [0, 0, 0], [5, 1, 2], [0, 3, 4]])),
        // Only the second row reads the thresholds of the second group.
        ["ordered answers of groups"] = v => Answers(v, v.Row, ["low", "middle", "high"], "a", "b", "c", "a"),
        // There are as many thresholds as rows, in another order.
        ["two answers of groups"] = v => Answers(v, v.Row, ["no", "yes"], "d", "b", "a", "c"),
        ["censored values"] = v => new Normal(v.Row, v.PositiveShared).LogLikelihoods(s_reports)
            + new Weibull(v.PositiveShared, v.PositiveRow).LogLikelihoods(s_reports)
            + new Exponential(v.PositiveRow).LogLikelihoods(s_reports),
        ["values above a limit"] = v => new Truncated(new Normal(v.Shared, v.PositiveShared), lower: 0.1).LogDensities(s_positive),
        ["values between limits of each row"] = v => Truncated.ByRow(new Normal(v.Shared, v.PositiveRow), s_lower, s_upper)
            .LogLikelihoods(s_reports) + Truncated.ByRow(new Exponential(v.PositiveShared), s_lower, s_upper).LogDensities(s_positive),
        ["proportions"] = v => Proportions(v)[[2, 0, 1, 2]] * v.Row,
        // The second row has no trials.
        ["multinomial"] = v => new Multinomial(Functions.Concat(0.9 * Functions.Logistic(v.Shared),
            1 - (0.9 * Functions.Logistic(v.Shared)))).LogProbabilities(Response.Multinomial([[1, 2], [0, 0], [5, 1], [0, 3]])),
        ["multinomial from proportions"] = v => new Multinomial(Proportions(v))
            .LogProbabilities(Response.Multinomial([[1, 2, 0], [0, 0, 0], [5, 1, 2], [0, 3, 4]])),
        // Only the second row uses the shares of the second group, and no row uses the ones of the fourth.
        ["proportions of groups"] = v => GroupedProportions(v, out var groups)[1][groups] * v.Row,
        ["multinomial from proportions of groups"] = v => new Multinomial(GroupedProportions(v, out var groups), groups)
            .LogProbabilities(Response.Multinomial([[1, 2, 0], [0, 4, 0], [5, 1, 2], [0, 3, 4]])),
        // No row has the third group or the cell in the first row and the third column.
        ["effects that add up to zero"] = v => v.Model.ZeroSumEffects("effects", v.PositiveShared, new Dimension("group", 4))
            [[3, 0, 1, 0]] * v.Row,
        ["a table that adds up to zero"] = v => v.Model.ZeroSumTable("table", v.PositiveShared, new Dimension("row", 2),
            new Dimension("column", 3)).Values[[4, 0, 1, 5]] * v.Row,
        ["effects on their own scale that add up to zero"] = v => v.Model.ZeroSumEffects("effects", v.PositiveShared,
            new Dimension("group", 4), ZeroSumCoordinates.EffectScale)[[3, 0, 1, 0]] * v.Row,
        ["a table on its own scale that adds up to zero"] = v => v.Model.ZeroSumTable("table", v.PositiveShared,
            new Dimension("row", 2), new Dimension("column", 3), ZeroSumCoordinates.EffectScale).Values[[4, 0, 1, 5]] * v.Row,
        // The first input looks up two rows of a product, so its copy needs only those.
        ["custom function"] = v => Functions.Custom("scaled squares", [(v.Row * 2)[[3, 1]], v.Shared], Rows,
            (inputs, result, _) =>
            {
                for (var i = 0; i < Rows; i++)
                {
                    result[i] = s_continuous[i] * inputs[0][i % 2] * inputs[0][i % 2] * inputs[1][0];
                }
            },
            (inputs, _, slopes, derivatives, _) =>
            {
                for (var i = 0; i < Rows; i++)
                {
                    var value = inputs[0][i % 2];
                    derivatives[0][i % 2] += slopes[i] * s_continuous[i] * 2 * value * inputs[1][0];
                    derivatives[1][0] += slopes[i] * s_continuous[i] * value * value;
                }
            }) * v.Row,
        ["vectors"] = v => MultivariateNormal.FromFactors(Functions.Concat(v.Row, 2 * v.Row), [[v.Shared], [v.Loadings[1]]],
            Expr.Constant([1.0, 2])).LogDensities(Matrix(2, s_vectors)),
        ["vectors with one mean per column"] = v => MultivariateNormal.FromFactors(v.Loadings[[2, 0]], [[v.Shared], [0.5]],
            v.PositiveShared).LogDensities(Matrix(2, s_vectors)),
    };

    private static Expr Answers(Values values, Expr predictor, string[] labels, params string[] groups)
    {
        var index = groups.Length == 0 ? null
            : GroupIndex.Create(Series.Create(groups, name: "group"), levels: [.. groups.Distinct().Order(StringComparer.Ordinal)]);
        var cuts = values.Model.Thresholds("cuts", labels, new Normal(0, 1), labels.Length > 2 ? new HalfNormal(1) : null, index);
        return new OrderedLogistic(predictor, index is null ? cuts : cuts[index]).LogProbabilities(
            new OrderedAnswers(labels, [labels[1], labels[^1], labels[0], labels[1]]));
    }

    private static GroupedProportions GroupedProportions(Values values, out GroupIndex groups)
    {
        groups = GroupIndex.Create(Series.Create(["a", "b", "c", "a"], name: "group"), levels: ["a", "b", "c", "d"]);
        return values.Model.ProportionsBy("grouped", new Dirichlet(2, 1, 3), groups);
    }

    private static Expr Proportions(Values values) => values.Model.Proportions("shares", new Dirichlet(2, 1, 3));

    private static ReadOnlyTensorSpan<double> Matrix(int columns, params double[] entries) =>
        new(entries, [entries.Length / columns, columns]);

    public static TheoryData<string, int[]> Selections
    {
        get
        {
            var data = new TheoryData<string, int[]>();
            foreach (var name in s_terms.Keys)
            {
                data.Add(name, [0, 2]);
                data.Add(name, [1]);
                data.Add(name, [1, 2, 3]);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Selections))]
    public void ASelectionHasTheValuesOfItsRows(string name, int[] rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var values = Values.Declare();
        var terms = s_terms[name](values);
        values.Model.Deterministic("all rows", terms);
        values.Model.Deterministic("some rows", SelectedRows.Take(terms, rows));
        var draws = values.Model.SamplePrior(3, 41, Token);
        var results = values.Model.PredictExpectedResponse(draws, Token);
        for (var i = 0; i < rows.Length; i++)
        {
            foreach (var (expected, actual) in results["all rows"].Draws(rows[i]).Zip(results["some rows"].Draws(i)))
            {
                Assert.Equal(expected, actual, 1e-12 * Math.Max(1, Math.Abs(expected)));
            }
        }
    }

    [Theory]
    [MemberData(nameof(Selections))]
    public void ASelectionHasTheGradientOfItsRows(string name, int[] rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var (expected, expectedGradient) = Evaluate(terms => terms[rows]);
        var (actual, gradient) = Evaluate(terms => SelectedRows.Take(terms, rows));
        Assert.Equal(expected, actual, 1e-12 * Math.Max(1, Math.Abs(expected)));
        Assert.Equal(expectedGradient.Length, gradient.Length);
        for (var i = 0; i < gradient.Length; i++)
        {
            Assert.Equal(expectedGradient[i], gradient[i], 1e-11 * Math.Max(1, Math.Abs(expectedGradient[i])));
        }

        // Each row has a weight of its own, so rows in the wrong order change the total.
        (double, double[]) Evaluate(Func<Expr, Expr> select)
        {
            var values = Values.Declare();
            var selected = select(s_terms[name](values));
            values.Model.AddLogDensity(Functions.Sum(selected * ((double[])[0.7, -1.3, 0.4])[..rows.Length]));
            var model = values.Model.Compile();
            var position = Enumerable.Range(0, model.CoordinateCount).Select(i => Math.Sin(1 + (2.3 * i))).ToArray();
            var gradient = new double[position.Length];
            return (model.Evaluate(position, gradient), gradient);
        }
    }

    [Fact]
    public void TheCasesCoverEveryOperation()
    {
        var covered = new HashSet<Operation>();
        foreach (var build in s_terms.Values)
        {
            covered.UnionWith(CompiledModel.Order([build(Values.Declare()).Unnamed]).Select(node => node.Operation));
        }

        // The next test has the first two, which stay whole like a parameter. The means only predict.
        Operation[] others = [Operation.Fitted, Operation.PredictiveNormal, Operation.StudentTMean, Operation.HalfStudentTMean];
        Assert.Empty(Enum.GetValues<Operation>().Except(covered).Except(others));
        foreach (var operation in others[2..])
        {
            var values = Values.Declare();
            var mean = SelectedRows.Take(new Expr(operation, Rows, 1 + values.PositiveRow, values.Shared), [1, 3]);
            Assert.Equal((operation, 2, values.Shared), (mean.Operation, mean.Length, mean.Right));
        }
    }

    [Theory]
    [InlineData(new[] { 0, 2 })]
    [InlineData(new[] { 1 })]
    public void AMeanBetweenLimitsUsesTheLimitsOfItsRows(int[] rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var values = Values.Declare();
        var mean = Truncated.ByRow(new Normal(values.Row, values.PositiveShared), s_lower, s_upper).Mean!;
        values.Model.Deterministic("all rows", mean);
        values.Model.Deterministic("some rows", SelectedRows.Take(mean, rows));
        var results = values.Model.PredictExpectedResponse(values.Model.SamplePrior(3, 41, Token), Token);
        for (var i = 0; i < rows.Length; i++)
        {
            Assert.Equal(results["all rows"].Draws(rows[i]), results["some rows"].Draws(i));
        }
    }

    [Theory]
    [InlineData((int)Operation.Parameter)]
    [InlineData((int)Operation.Fitted)]
    [InlineData((int)Operation.PredictiveNormal)]
    public void ABlockOfSampledValuesStaysWhole(int operation)
    {
        var block = new Expr((Operation)operation, Rows, indices: [0, 1, 2, 3]);
        var selected = SelectedRows.Take(block, [1, 3]);
        Assert.Equal(Operation.Gather, selected.Operation);
        Assert.Equal([1, 3], selected.Indices!);
        Assert.Same(block, selected.Left);
    }

    [Fact]
    public void RepeatedCountsKeepTheirTableForTheRowsThatStay()
    {
        var counts = Enumerable.Range(0, 80).Select(i => i % 5).ToArray();
        int[] rows = [.. Enumerable.Range(0, 80).Where(i => i % 7 != 0)];
        var model = new Model();
        var mean = Functions.Exp(model.Parameter("mean", new Normal(0, 1), new Dimension("row", 80)));
        var law = new NegativeBinomial(mean, 3);
        var selected = SelectedRows.Take(law.LogProbabilities(Response.Poisson(counts)), rows);
        Assert.NotNull(selected.Repeated);
        Assert.Equal([0, 1, 2, 3, 4], selected.Repeated.Values);
        var expected = new Model();
        var other = Functions.Exp(expected.Parameter("mean", new Normal(0, 1), new Dimension("row", 80)));
        expected.AddLogDensity(Functions.Sum(new NegativeBinomial(other[rows], 3)
            .LogProbabilities(Response.Poisson(Array.ConvertAll(rows, row => counts[row])))));
        model.AddLogDensity(Functions.Sum(selected));
        var position = Enumerable.Range(0, 80).Select(i => Math.Sin(i)).ToArray();
        var (first, second) = (new double[80], new double[80]);
        Assert.Equal(expected.Compile().Evaluate(position, first), model.Compile().Evaluate(position, second), 1e-10);
        for (var i = 0; i < first.Length; i++)
        {
            Assert.Equal(first[i], second[i], 1e-12);
        }
    }

    // The root of zero has an infinite derivative. For x < 0, Max passes it to the constant, so the gradient is finite.
    [Fact]
    public void ACustomFunctionInASelectionStillRejectsADerivativeThatIsNotFinite()
    {
        var model = new Model();
        var x = model.FreeParameter("x");
        var roots = Functions.Custom("roots", [(Functions.Max(x, 0) * Expr.Constant([1, 4]))[[1]]], 2,
            (inputs, result, _) => result.Fill(Math.Sqrt(inputs[0][0])),
            (_, result, slopes, derivatives, _) => derivatives[0][0] += (slopes[0] + slopes[1]) / (2 * result[0]));
        model.AddLogDensity(SelectedRows.Take(roots, [1]) - (x * x));
        var target = model.Compile();
        var gradient = new double[1];
        Assert.Equal(-12, target.Evaluate([4], gradient));
        Assert.Equal(-7.5, gradient[0]);
        Assert.Equal(double.NegativeInfinity, target.Evaluate([-1], gradient));
        Assert.True(double.IsNaN(gradient[0]));
    }

    [Fact]
    public void NothingOfTheOtherRowsRemains()
    {
        var values = Values.Declare();
        var mean = Functions.Dot(Matrix(3, 1, 2, 3, 77, 77, 77, 4, 5, 6, 7, 8, 9), values.Loadings) + (values.Shared * [1, 77, 2, 3]);
        var terms = new StudentT(4, mean, Expr.Constant([1.0, 77, 2, 1])).LogDensities([0.5, 77, 1, -1]);
        var nodes = CompiledModel.Order([SelectedRows.Take(terms, [0, 2, 3])]);
        Assert.DoesNotContain(77.0, nodes.SelectMany(node => node.Data ?? []));
        Assert.Contains(77.0, CompiledModel.Order([terms]).SelectMany(node => node.Data ?? []));
    }

    [Fact]
    public void OnlyTheSharesOfTheGroupsThatStayRemain()
    {
        var shares = GroupedProportions(Values.Declare(), out var groups)[1][groups];
        // The two rows belong to the first and the third of four groups, with three shares each.
        var node = CompiledModel.Order([SelectedRows.Take(shares, [0, 2])])
            .Single(node => node.Operation == Operation.LogProportions);
        Assert.Equal((6, 4), (node.Length, node.Left!.Length));
    }

    [Fact]
    public void ARunningTotalStopsAtTheLastRowThatStays()
    {
        // At -2 the last logarithm is undefined. The first two totals do not read it.
        var model = new Model();
        var totals = Functions.CumulativeSum(Functions.Log(model.FreeParameter("a") + Expr.Constant([10, 10, 1])));
        var selected = SelectedRows.Take(totals, [1]);
        model.AddLogDensity(selected);
        Assert.Equal(2 * Math.Log(8), model.Compile().Evaluate([-2], new double[1]), 1e-12);
    }

    [Fact]
    public void ALongChainOfAdditionsNeedsNoDeepStack()
    {
        var values = Values.Declare();
        var sum = values.Row;
        for (var i = 0; i < 100_000; i++)
        {
            sum += values.Shared;
        }

        Assert.Equal(2, SelectedRows.Take(sum, [0, 3]).Length);
    }
}
