// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.Content;

namespace Axiotypic.MachineLearning;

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
        Assert.Equal(new OmittedRows(1, 1), limited.OmittedRows);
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

    [Fact]
    public void ATunedThresholdIsBesideThePlanOfEachFold()
    {
        IBinaryClassifier<LogisticClassificationModel>[] plans = [Classifiers.Logistic(1), Classifiers.Logistic(10)];
        double[] x = [.. Enumerable.Range(0, 60).Select(row => row * 37 % 60 / 7d)];
        double[] labels = [.. Enumerable.Range(0, 60).Select(row => (row * 37 % 60) + (row % 3 * 12) > 40 ? 1d : 0)];
        var result = Validation.EvaluateThreshold(plans, Tensor.Create(x, [60, 1]), labels, Splits.KFold(4),
            _ => Splits.KFold(3), new ThresholdSearch(ValidationScore.Accuracy(new LabelRule())), new FitOptions { Seed = 42 }, Token);

        var table = Table(result, new ContentOptions { MaxDigits = null });

        Assert.Equal(["Fold", "Plan", "Threshold", "Score"], table.Columns.Select(c => c.Text.ToString()));
        Assert.Empty(result.Outer.Metrics);
        Assert.Equal(
            [.. result.Selections.Select(s => s.LabelRule!.Threshold.ToString(CultureInfo.InvariantCulture)), "", ""],
            table.Rows.Select(row => row[2].ToString()));
    }

    [Fact]
    public void TenFoldsWithEightMeasuresFit80Columns()
    {
        double[] x = [.. Enumerable.Range(0, 60).Select(row => row * 37 % 60 / 7d)];
        double[] labels = [.. Enumerable.Range(0, 60).Select(row => (row * 37 % 60) + (row % 3 * 12) > 40 ? 1d : 0)];
        var scores = new ValidationScores(ValidationScore.LogLoss, ValidationScore.BrierScore, ValidationScore.AreaUnderRocCurve,
            ValidationScore.AveragePrecision, ValidationScore.MeanAbsoluteError, ValidationScore.RootMeanSquaredError,
            ValidationScore.RSquared, ValidationScore.MedianAbsoluteError);
        var result = Validation.CrossValidate(scores, Classifiers.Logistic(1), Tensor.Create(x, [60, 1]), labels,
            Splits.KFold(10), new FitOptions { Seed = 42 }, Token);
        using var output = new StringWriter();
        using (var page = new ConsoleContentWriter(output) { Terminal = new() { Width = 80 } })
        {
            page.Write(result);
        }

        var lines = output.ToString().ReplaceLineEndings("\n").Split('\n');
        Assert.All(lines, line => Assert.True(line.Length <= 80, line));
        Assert.Contains(lines, line => line.Contains("columns do not fit", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.StartsWith("Fold", StringComparison.Ordinal) && line.Contains("LogLoss", StringComparison.Ordinal));
        Assert.Contains("MeanAbsoluteError", result.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void ANoteNamesTheFoldsOfAnUndefinedScore()
    {
        // Fold 0 has only negative rows, and fold 2 has only positive ones.
        var scores = new ValidationScores(ValidationScore.LogLoss, ValidationScore.AreaUnderRocCurve);
        var result = Validation.CrossValidate(scores, Classifiers.PositiveShare(), s_features, [0, 0, 0, 1, 1, 1],
            Splits.KFold(3, shuffle: false), cancellationToken: Token);

        var notes = Notes(result);
        Assert.Contains("AreaUnderRocCurve is undefined for folds 0, 2. The area under the ROC curve needs both positive and negative rows.", notes);
        Assert.Contains("If a fold is undefined, so is the mean.", notes);
        Assert.DoesNotContain(notes, note => note.StartsWith("LogLoss", StringComparison.Ordinal));
    }

    [Fact]
    public void AnUndefinedScoreWithoutAReasonStillHasANote()
    {
        double[] folds = [.. Enumerable.Repeat(double.NaN, 12), 1];
        var many = new CrossValidationResult(1, [.. Enumerable.Range(0, 13)], new double[13], folds, double.NaN);
        var pooled = new CrossValidationResult(1, [0, 1], [0, 0], [1, 2], double.NaN);

        Assert.Contains("Score is undefined for folds 0, 1, 2, 3, 4, 5, 6, 7, 8, 9 and 2 more and for the pooled score.", Notes(many));
        Assert.Contains("Score is undefined for the pooled score.", Notes(pooled));
        Assert.DoesNotContain("If a fold is undefined, so is the mean.", Notes(pooled));
    }

    [Fact]
    public void OnlySeveralFoldsNeedTheCautionAboutTheirSpread()
    {
        const string Caution = "Fold scores are not independent. Their spread is not a standard error.";
        Assert.DoesNotContain(Caution, Notes(new CrossValidationResult(1, [-1, 0], [double.NaN, 0], [2], 2)));
        Assert.Contains(Caution, Notes(new CrossValidationResult(1, [0, 1], [0, 0], [2, 3], 2)));
    }

    private static string[] Notes(IContentSource source) =>
        [.. Table(source, ContentOptions.Default).Notes.Select(note => note.ToString())];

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
