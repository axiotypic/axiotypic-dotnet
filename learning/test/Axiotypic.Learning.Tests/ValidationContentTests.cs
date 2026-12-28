// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.Content;

namespace Axiotypic.Learning;

public sealed class ValidationContentTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static readonly Tensor<double> s_features = Tensor.Create<double>([1, 2, 3, 4, 5, 6], [6, 1]);
    private static readonly double[] s_targets = [1, 2, 3, 4, 9, 0];

    [Fact]
    public void AnUnnamedMetricKeepsTheMeanSeparateFromThePooledScore()
    {
        var result = Validation.CrossValidate(Regressors.Mean(), s_features, s_targets,
            Splits.FromAssignments([0, 0, 1, 1, 1, 1]), Metrics.RootMeanSquaredError, cancellationToken: Token);
        var table = Table(result, new ContentOptions { MaxDigits = null });
        Assert.Equal(["Fold", "Score"], table.Columns.Select(c => c.Text.ToString()));
        Assert.NotEqual(result.MeanFoldScore, result.PooledScore);
        CheckColumn(table, 1, result.FoldScores, result.MeanFoldScore, result.PooledScore);
        Assert.Contains("not independent", result.ToString(), StringComparison.Ordinal);
        Assert.Contains("standard error", result.ToString(), StringComparison.Ordinal);
        Assert.Equal(TextContentWriter.Render(result), result.ToString());
    }

    [Fact]
    public void EachNamedMeasureUsesItsOwnScoresInRequestOrder()
    {
        var scores = new ValidationScores(ValidationScore.RootMeanSquaredError, ValidationScore.MeanAbsoluteError);
        var result = Validation.CrossValidate(scores, Regressors.Mean(), s_features, s_targets,
            Splits.KFold(3, shuffle: false), cancellationToken: Token);
        var table = Table(result, new ContentOptions { MaxDigits = null });
        Assert.Equal(["Fold", "RootMeanSquaredError", "MeanAbsoluteError"], table.Columns.Select(c => c.Text.ToString()));
        CheckMetrics(table, result, 1);

        var limited = Table(result, new ContentOptions { MaxRows = 2, MaxDigits = 3 });
        Assert.Equal(["0", "2", "Mean", "Pooled"], limited.Rows.Select(row => row[0].ToString()));
        Assert.Equal(new OmittedRows(1, 1), limited.Omitted);
        Assert.Equal(3, limited.RoundedDigits);
        Assert.Equal(result.Metrics[0].PooledScore.Value.ToString("G3", CultureInfo.InvariantCulture),
            limited.Rows[^1][1].ToString());
    }

    [Fact]
    public void NestedReportsShowTheChoiceBesideEachOuterScore()
    {
        IRegressor<RidgeRegressionModel>[] plans = [Regressors.Ridge(1), Regressors.Ridge(10)];
        var split = Splits.FromAssignments([0, 1, 2, 0, 1, 2]);
        var scores = new ValidationScores(ValidationScore.RootMeanSquaredError, ValidationScore.MeanAbsoluteError);
        var named = Validation.EvaluateSelection(scores, plans, s_features, s_targets, split,
            _ => Splits.KFold(2, shuffle: false), cancellationToken: Token);
        var single = Validation.EvaluateSelection(plans, s_features, s_targets, split,
            _ => Splits.KFold(2, shuffle: false), Metrics.RootMeanSquaredError, BestScore.Smallest,
            cancellationToken: Token);

        var table = CheckChoices(named, named.Selections);
        CheckMetrics(table, named.Outer, 2);
        var plain = CheckChoices(single, single.Selections);
        CheckColumn(plain, 2, single.Outer.FoldScores, single.Outer.MeanFoldScore, single.Outer.PooledScore);

        static TableBlock CheckChoices(IContentSource result, IReadOnlyList<FoldSelection> selections)
        {
            var table = Table(result, new ContentOptions { MaxDigits = null });
            Assert.Equal("Plan", table.Columns[1].Text.ToString());
            Assert.Equal(selections.Select(s => s.BestIndex.ToString(CultureInfo.InvariantCulture)),
                table.Rows.Take(selections.Count).Select(row => row[1].ToString()));
            Assert.Empty(table.Rows[^2][1].ToString());
            Assert.Empty(table.Rows[^1][1].ToString());
            Assert.Equal(TextContentWriter.Render(result), result.ToString());
            return table;
        }
    }

    [Fact]
    public void TheWriterEscapesTheMetricNameAndExplainsUndefinedScores()
    {
        var score = new ValidationScore("Test | <error>", Metrics.MeanAbsoluteError, BestScore.Smallest);
        var result = Validation.CrossValidate(new ValidationScores(score, ValidationScore.RSquared), Regressors.Mean(),
            s_features, s_targets, Splits.KFold(6), cancellationToken: Token);
        var table = Table(result, ContentOptions.Default);
        Assert.Equal(score.Name, table.Columns[1].Text.ToString());
        Assert.Equal("NaN", table.Rows[0][2].ToString());
        Assert.Contains("R² needs variation", result.ToString(), StringComparison.Ordinal);
        Assert.Contains("Test | &lt;error&gt;", HtmlContentWriter.Render(result), StringComparison.Ordinal);
        Assert.Contains(@"Test \|", MarkdownContentWriter.Render(result), StringComparison.Ordinal);
    }

    private static TableBlock Table(IContentSource source, ContentOptions options) =>
        Assert.IsType<TableBlock>(Assert.Single(source.ToContent(options).Blocks));

    private static void CheckMetrics(TableBlock table, CrossValidationResult result, int first)
    {
        foreach (var metric in result.Metrics)
        {
            Assert.Equal(metric.Score.Name, table.Columns[first].Text.ToString());
            CheckColumn(table, first++, metric.FoldScores.Select(score => score.Value),
                metric.MeanFoldScore, metric.PooledScore.Value);
        }
    }

    private static void CheckColumn(TableBlock table, int column, IEnumerable<double> folds, double mean, double pooled)
    {
        Assert.Equal(folds.Append(mean).Append(pooled).Select(value => value.ToString(CultureInfo.InvariantCulture)),
            table.Rows.Select(row => row[column].ToString()));
    }
}
