// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using static Axiotypic.Statistics.Categorical.Tests.LogLinearTests;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class TableEstimateTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(SamplingKind.Poisson, 0.07601469265390545)]
    [InlineData(SamplingKind.Multinomial, 0.07601469265390545)]
    [InlineData(SamplingKind.ProductMultinomial, 0.006967400077201109)]
    public void C09OnlyALogOddsRatioOfTheFixedFactorsDependsOnThePlan(SamplingKind kind, double variance)
    {
        // Rollover by severity, ejection by severity, and rollover by ejection for the other injuries.
        double[] weights = [1, -1, 0, 0, -1, 1, 0, 0, 1, -1, -1, 1, 0, 0, 0, 0, 1, 0, -1, 0, -1, 0, 1, 0];
        var ratios = Injuries(kind).Contrast([0, 1, 2, 3, 4, 5, 6, 7], weights);
        Near(Math.Log(2), ratios.Values[0]);
        Near(Math.Log(3), ratios.Values[1]);
        Near(Math.Log(44.0 * 26 / (36 * 34)), ratios.Values[2]);
        Near(27331.0 / 347392, ratios.Covariance[0, 0]);
        Near(0.08218189633996562, ratios.Covariance[1, 1]);
        Near(0.0047324060427413415, ratios.Covariance[0, 1]);
        Near(ratios.Covariance[0, 1], ratios.Covariance[1, 0]);
        Near(variance, ratios.Covariance[2, 2]);

        var first = ratios[0];
        Near(Math.Log(2), first.Estimate);
        Near(0.2804903049382154, first.StandardError);
        Near(2.471198356437408, first.Statistic);
        Near(0.013466110277406683, first.PValue);
        Assert.Null(first.DegreesOfFreedom);
        var (lower, upper) = first.GetConfidenceInterval();
        Near(Math.Log(2) - (1.959963984540054 * 0.2804903049382154), lower);
        Near(Math.Log(2) + (1.959963984540054 * 0.2804903049382154), upper);
    }

    [Theory]
    [InlineData(SamplingKind.Poisson, 0.00013623769423549737)]
    [InlineData(SamplingKind.Multinomial, 0.00013623769423549737)]
    [InlineData(SamplingKind.ProductMultinomial, 0.00010550305359509297)]
    public void C10DeltaGivesTheCovarianceOfProbabilities(SamplingKind kind, double shareVariance)
    {
        var inference = Injuries(kind);
        var means = inference.Fit.FittedCounts.ToArray();
        double[] probabilities = [1.0 / 5, 3.0 / 7, 1.0 / 3, 3.0 / 5];
        double[] variances = [5183.0 / 2714000, 23277.0 / 7447216, 1873.0 / 586224, 8079.0 / 2714000];
        int[] cells = [0, 1, 2, 3, 4, 5, 6, 7];
        var counts = new double[32];
        var logs = new double[32];
        for (var k = 0; k < 4; k++)
        {
            double other = means[2 * k], severe = means[(2 * k) + 1], total = other + severe;
            counts[(8 * k) + (2 * k)] = -severe / (total * total);
            counts[(8 * k) + (2 * k) + 1] = other / (total * total);
            logs[(8 * k) + (2 * k)] = -other * severe / (total * total);
            logs[(8 * k) + (2 * k) + 1] = other * severe / (total * total);
        }

        // The conditional probability of an outcome has the same variance for every plan and on both scales.
        foreach (var estimate in new[]
        {
            inference.Delta(cells, probabilities, counts),
            inference.Delta(cells, probabilities, logs, MeanScale.Log)
        })
        {
            Assert.Equal(probabilities, estimate.Values.ToArray());
            for (var k = 0; k < 4; k++)
                Near(variances[k], estimate.Covariance[k, k]);
            Near(663.0 / 759920, estimate.Covariance[0, 1]);
        }

        // The share of all the counts that is in the second cell is different, because it depends on the profile totals.
        var share = means[1] / 234;
        var derivatives = cells.Select(i => ((i == 1 ? 1 : 0) - share) / 234).ToArray();
        Near(shareVariance, inference.Delta(cells, [share], derivatives).Covariance[0, 0]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void C35ACoefficientAgreesWithItsContrastOfCells(bool sum)
    {
        foreach (var kind in Enum.GetValues<SamplingKind>())
        {
            var inference = Injuries(kind, sum ? CodingOptions.Sum : CodingOptions.Treatment);
            var schema = inference.Fit.Basis.ColumnRank.Schema;
            var design = inference.Fit.Basis.Design;
            var column = Enumerable.Range(0, 7).Single(j => design.Columns[j].Term.AxisIndices.SequenceEqual([0, 2]));
            var weights = new double[7];
            weights[column] = sum ? 4 : 1; // With sum coding the coefficient is a quarter of the log odds ratio.
            var coefficient = inference.Estimate(Contrast.Linear(schema, weights))[0];
            Near(Math.Log(2), coefficient.Estimate);
            Near(0.2804903049382154, coefficient.StandardError);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void C38OnlyEstimableFunctionsOfAliasedCoefficientsAreGiven(bool sum)
    {
        var source = TableBasisTests.StructuralTable();
        var axes = source.Table.Axes;
        var table = CountTable.Create(axes.ToArray(), [4, 7, 2, 0, 9, 3, 5, 0, 6, 8, 3, 5, 2, 7, 4, 6], source.Table.Support);
        var terms = GeneratorSet.Maximal(
            Generator.Of(axes[0], axes[1]), Generator.Of(axes[0], axes[2]), Generator.Of(axes[1], axes[2]));
        foreach (var plan in new[] { SamplingPlan.Poisson, SamplingPlan.FixedTotal, SamplingPlan.FixedBy(axes[0], axes[1]) })
        {
            var inference = Infer(table, terms, plan, sum ? CodingOptions.Sum : CodingOptions.Treatment);
            var basis = inference.Fit.Basis;
            var schema = basis.ColumnRank.Schema;
            Assert.Single(basis.ColumnRank.AliasedColumns);

            // The difference between two rows of the full design is estimable, and it is a difference of log means.
            var active = basis.Design.RowToCell.ToArray();
            var weights = new double[active.Length * active.Length];
            var rows = new Contrast[active.Length - 1];
            for (var i = 1; i < active.Length; i++)
            {
                rows[i - 1] = Contrast.Linear(schema, Enumerable.Range(0, schema.ColumnCount)
                    .Select(j => basis.Design.EvaluateCell(active[i], j) - basis.Design.EvaluateCell(active[0], j)).ToArray());
                weights[((i - 1) * active.Length) + i] = 1;
                weights[(i - 1) * active.Length] = -1;
            }

            var coefficients = inference.Estimate(Contrast.Stack(rows));
            var cells = inference.Contrast(active, weights.AsSpan(0, rows.Length * active.Length));
            for (var i = 0; i < rows.Length; i++)
            {
                Near(cells.Values[i], coefficients.Values[i]);
                for (var j = 0; j < rows.Length; j++)
                    Near(cells.Covariance[i, j], coefficients.Covariance[i, j]);
            }

            if (sum)
                continue;

            Contrast five = Contrast.ForColumn(schema.Columns[5]), nine = Contrast.ForColumn(schema.Columns[9]);
            Assert.Throws<ArgumentException>("contrast", () => inference.Estimate(five));
            var exception = Assert.Throws<ArgumentException>("contrast", () => inference.Estimate(Contrast.Stack(rows[0], nine)));
            Assert.StartsWith("The table cannot determine row 1 of the contrast.", exception.Message, StringComparison.Ordinal);
            var both = new double[schema.ColumnCount];
            both[5] = both[9] = 1;
            Assert.True(inference.Estimate(Contrast.Linear(schema, both))[0].StandardError > 0);
            Assert.Throws<ArgumentException>("contrast",
                () => inference.Estimate(Contrast.ForColumn(inference.Fit.Poisson.Schema.Columns[0])));
        }
    }

    [Fact]
    public void C35ASaturatedLogOddsRatioHasTheSumOfReciprocalsAsItsVariance()
    {
        var a = TableAxis.Create<int>("a", [0, 1]);
        var b = TableAxis.Create<int>("b", [0, 1, 2]);
        var table = CountTable.Create([a, b], [2, 4, 9, 7, 1, 12]);
        foreach (var plan in new[] { SamplingPlan.Poisson, SamplingPlan.FixedTotal, SamplingPlan.FixedBy(a) })
        {
            var ratio = Infer(table, GeneratorSet.Maximal(Generator.Of(a, b)), plan).Contrast([1, 2, 4, 5], [1, -1, -1, 1]);
            Near(Math.Log(4.0 * 12 / 9), ratio.Values[0]);
            Near((1.0 / 4) + (1.0 / 9) + 1 + (1.0 / 12), ratio.Covariance[0, 0]);
        }
    }

    [Fact]
    public void C38AnOffsetEntersALogMeanButNotACoefficient()
    {
        var a = TableAxis.Create<int>("a", [0, 1]);
        var table = CountTable.Create([a], [8, 30]);
        var spec = LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(a)), SamplingPlan.Poisson,
            Offset.LogExposure([2, 5]));
        var inference = SamplingInference.From(Regular(LogLinear.Fit(spec, new LogLinearOptions(), Token)), Token);
        var coefficient = inference.Estimate(Contrast.ForColumn(inference.Fit.Basis.ColumnRank.Schema.Columns[1]));
        Near(Math.Log(6.0 / 4), coefficient.Values[0]); // The ratio of the rates.
        Near((1.0 / 8) + (1.0 / 30), coefficient.Covariance[0, 0]);
        var counts = inference.Contrast([0, 1], [-1, 1]);
        Near(Math.Log(30.0 / 8), counts.Values[0]);
        Near(coefficient.Covariance[0, 0], counts.Covariance[0, 0]);
    }

    [Fact]
    public void RepeatedCellsCancelBeforeTheDeltaMethodMeasuresTheError()
    {
        var a = TableAxis.Create<int>("a", [0, 1]);
        var table = CountTable.Create([a], [8, 30]);
        var inference = Infer(table, GeneratorSet.Maximal(Generator.Of(a)), SamplingPlan.Poisson);

        // Both rows select just the second count. Its variance is 30 and that of its log is 1/30.
        int[] cells = [0, 1, 0, 1];
        double[] weights = [1e18, 1, -1e18, 0, 0, 0.25, 0, 0.75];
        var counts = inference.Delta(cells, [30, 30], weights);
        var logs = inference.Delta(cells, [Math.Log(30), Math.Log(30)], weights, MeanScale.Log);
        Near(30, counts.Covariance[0, 0]);
        Near(30, counts.Covariance[0, 1]);
        Near(1.0 / 30, logs.Covariance[0, 0]);
        Near(1.0 / 30, logs.Covariance[0, 1]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RepeatedCellsCancelBeforeAContrastIncludesTheOffset(bool scored)
    {
        var a = TableAxis.Create<int>("a", [0, 1]);
        var table = CountTable.Create([a], [8, 30]);
        var terms = scored ? GeneratorSet.Maximal() : GeneratorSet.Maximal(Generator.Of(a));
        var spec = LogLinearSpec.Create(table, terms, SamplingPlan.Poisson, Offset.LogExposure([5, 2]));
        var fit = scored ? LogLinear.FitScored(spec, [ScoreTerms.Polynomial(a, [0, 1], 1)], cancellationToken: Token)
            : LogLinear.Fit(spec, new LogLinearOptions(), Token);
        var inference = SamplingInference.From(Regular(fit), Token);

        // Either design fits both counts exactly. The first cell cancels, including its log exposure.
        var estimate = inference.Contrast([0, 1, 0], [double.MaxValue, 1, -double.MaxValue]);
        Near(Math.Log(30), estimate.Values[0]);
        Near(1.0 / 30, estimate.Covariance[0, 0]);
    }

    [Fact]
    public void AValueThatThePlanOrTheModelFixesHasNoErrorAndNoTest()
    {
        // Independence with fixed row totals fixes the ratio of the rows in every column.
        var a = TableAxis.Create<int>("a", [0, 1]);
        var b = TableAxis.Create<int>("b", [0, 1, 2]);
        var table = CountTable.Create([a, b], [2, 4, 9, 7, 1, 12]);
        var rows = Infer(table, GeneratorSet.Maximal(Generator.Of(b)), SamplingPlan.FixedBy(a));
        CheckFixed(Math.Log(20.0 / 15), rows.Contrast([0, 3], [-1, 1]));
        CheckFixed(Math.Log(20.0 / 15), rows.Estimate(Contrast.ForColumn(rows.Fit.Basis.ColumnRank.Schema.Columns[1])));
        CheckFixed(15, rows.Delta([0, 1, 2], [15], [1, 1, 1]));

        // With only the row terms, the plan fixes everything that the model can vary.
        var all = Infer(table, GeneratorSet.Maximal(Generator.Of(a)), SamplingPlan.FixedBy(a));
        CheckFixed(Math.Log(20.0 / 15), all.Contrast([0, 3], [-1, 1]));
        CheckFixed(Math.Log(20.0 / 15), all.Estimate(Contrast.ForColumn(all.Fit.Basis.ColumnRank.Schema.Columns[1])));
        CheckFixed(5, all.Delta([0], [5], [1]));

        // The model has no three-way interaction.
        CheckFixed(0, Injuries(SamplingKind.Poisson).Contrast([0, 1, 2, 3, 4, 5, 6, 7], [1, -1, -1, 1, -1, 1, 1, -1]));

        // A fixed value and one that varies are independent. In a large total, neither is mistaken for the other.
        var large = CountTable.Create([a], [1, 2_000_000_000]);
        var counts = Infer(large, GeneratorSet.Maximal(Generator.Of(a)), SamplingPlan.FixedTotal)
            .Delta([0, 1], [2_000_000_001, 2_000_000_000], [1, 1, 0, 1]);
        CheckFixed(2_000_000_001, counts);
        Assert.Equal(0, counts.Covariance[0, 1]);
        Near(2e9 / 2_000_000_001, counts.Covariance[1, 1]);

        static void CheckFixed(double value, TableEstimate estimate)
        {
            var result = estimate[0];
            Near(value, result.Estimate);
            Assert.Equal(0, result.StandardError);
            Assert.True(double.IsNaN(result.Statistic));
            Assert.True(double.IsNaN(result.PValue));
            Assert.Equal((result.Estimate, result.Estimate), result.GetConfidenceInterval());
        }
    }

    [Fact]
    public void ACellWithAFittedCountOfZeroHasNoEffectOnACountAndNoLog()
    {
        var a = TableAxis.Create<int>("a", [0, 1, 2]);
        var b = TableAxis.Create<int>("b", [0, 1]);
        var table = CountTable.Create([a, b], [3, 7, 0, 0, 8, 2]);
        var inference = Infer(table, GeneratorSet.Maximal(Generator.Of(b)), SamplingPlan.FixedBy(a));
        var with = inference.Delta([0, 2], [5.5], [1, 100]);
        Near(100 * (11.0 / 20) * (9.0 / 20) / 20, with.Covariance[0, 0]);
        Assert.Throws<ArgumentException>("cells", () => inference.Contrast([0, 2], [1, -1]));
        Assert.Throws<ArgumentException>("cells", () => inference.Delta([0, 2], [5.5], [1, 100], MeanScale.Log));
    }

    [Fact]
    public void InvalidRequestsAreArgumentErrors()
    {
        var inference = Injuries(SamplingKind.Multinomial);
        Assert.Throws<ArgumentNullException>("contrast", () => inference.Estimate(null!));
        Assert.Throws<ArgumentException>("cells", () => inference.Contrast([], []));
        Assert.Throws<ArgumentOutOfRangeException>("cells", () => inference.Contrast([8], [1]));
        Assert.Throws<ArgumentException>("weights", () => inference.Contrast([0, 1], []));
        Assert.Throws<ArgumentException>("weights", () => inference.Contrast([0, 1], [1, -1, 1]));
        Assert.Throws<ArgumentException>("weights", () => inference.Contrast([0, 1], [1, double.NaN]));
        Assert.Throws<ArgumentException>("cells", () => inference.Delta([], [1], []));
        Assert.Throws<ArgumentOutOfRangeException>("cells", () => inference.Delta([-1], [1], [1]));
        Assert.Throws<ArgumentException>("values", () => inference.Delta([0], [], []));
        Assert.Throws<ArgumentException>("values", () => inference.Delta([0], [double.PositiveInfinity], [1]));
        Assert.Throws<ArgumentException>("derivatives", () => inference.Delta([0, 1], [1], [1]));
        Assert.Throws<ArgumentException>("derivatives", () => inference.Delta([0], [1], [double.NaN]));
        Assert.Throws<ArgumentOutOfRangeException>("scale", () => inference.Delta([0], [1], [1], (MeanScale)2));
        Assert.Throws<OverflowException>(() => inference.Delta([0], [1], [1e200]));
        Assert.Throws<OverflowException>(() => inference.Contrast([0, 1], [double.MaxValue, 0]));

        var estimate = inference.Contrast([0, 1], [1, -1]);
        Assert.Throws<ArgumentOutOfRangeException>("index", () => estimate[-1]);
        Assert.Throws<ArgumentOutOfRangeException>("index", () => estimate[1]);
    }

    private static SamplingInference Injuries(SamplingKind kind, CodingOptions? coding = null)
    {
        var a = TableAxis.Create<int>("rollover", [0, 1]);
        var b = TableAxis.Create<int>("ejection", [0, 1]);
        var c = TableAxis.Create<string>("severity", ["other", "severe"]);
        var table = CountTable.Create([a, b, c], [46, 9, 34, 29, 32, 19, 28, 37]);
        var terms = GeneratorSet.Maximal(Generator.Of(a, b), Generator.Of(a, c), Generator.Of(b, c));
        var plan = kind switch
        {
            SamplingKind.Poisson => SamplingPlan.Poisson,
            SamplingKind.Multinomial => SamplingPlan.FixedTotal,
            _ => SamplingPlan.FixedBy(a, b)
        };
        return Infer(table, terms, plan, coding);
    }

    private static SamplingInference Infer(CountTable table, GeneratorSet terms, SamplingPlan plan,
        CodingOptions? coding = null)
    {
        var options = new LogLinearOptions { Coding = coding ?? CodingOptions.Treatment };
        return SamplingInference.From(Regular(LogLinear.Fit(LogLinearSpec.Create(table, terms, plan), options, Token)), Token);
    }
}
