// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.Content;

namespace Axiotypic.MachineLearning;

public sealed class SelectionContentTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static readonly Tensor<double> s_features = Tensor.Create<double>([1, 2, 3, 4, 5, 6], [6, 1]);
    private static readonly double[] s_targets = [1, 2, 3, 4, 9, 0];
    private static readonly IRegressor<RidgeRegressionModel>[] s_plans = [Regressors.Ridge(1), Regressors.Ridge(10)];
    private static readonly FitOptions s_fit = new() { Seed = 42 };

    [Fact]
    public void AnUnnamedScoreShowsTheWinnerAndTheSelectionCaution()
    {
        var result = Validation.SelectBest(s_plans, s_features, s_targets, Splits.KFold(3), Metrics.RootMeanSquaredError,
            BestScore.Smallest, options: s_fit, cancellationToken: Token);
        Assert.Contains("The best score is optimistic", result.ToString(), StringComparison.Ordinal);
        var table = Selection(result, result.BestIndex);
        Assert.Equal(["Plan", "Score"], Headings(table));
        Assert.Equal(result.Scores.Select(score => Number(score.PooledScore)), Column(table, 1));
        var byFold = Validation.SelectBest(s_plans, s_features, s_targets, Splits.KFold(3), Metrics.RootMeanSquaredError,
            BestScore.Smallest, ComparedScore.MeanOfFolds, s_fit, Token);
        Assert.Equal(byFold.Scores.Select(score => Number(score.MeanFoldScore)), Column(Selection(byFold, byFold.BestIndex), 2));
    }

    [Fact]
    public void TheWinnerSurvivesEvenAOneRowLimit()
    {
        var other = new CrossValidationResult(42, [0, 1], [0, 0], [3, 3], 3);
        var best = new CrossValidationResult(42, [0, 1], [1, 1], [2, 2], 2);
        var scores = Enumerable.Repeat(new PlanScores(other), 500).ToArray();
        scores[271] = new PlanScores(best);
        var result = new PlanSelection<int>(0, 271, best, scores, ComparedScore.Pooled, null);
        var table = Table(result, 1);
        Assert.Equal(new OmittedRows(1, 499), table.OmittedRows);
        Assert.Equal(["271 (best)", "2"], Assert.Single(table.Rows).Select(cell => cell.ToString()));
        Assert.Contains("271 (best)", result.ToString(), StringComparison.Ordinal);
        Assert.Contains("480", result.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void ThresholdsAccompanyThePooledDecisionScores()
    {
        IBinaryClassifier<LogisticClassificationModel>[] plans = [Classifiers.Logistic(1), Classifiers.Logistic(10)];
        var score = ValidationScore.Accuracy(new LabelRule());
        var result = Validation.SelectThreshold(plans, s_features, [0, 1, 1, 0, 0, 1],
            Splits.KFold(3, shuffle: false), new ThresholdSearch(score), s_fit, Token);
        var table = Selection(result, result.BestIndex);
        Assert.Equal(["Plan", "Threshold", "Ties", score.Name], Headings(table));
        Assert.Equal(result.Scores.Select(plan => Number(plan.Thresholds!.LabelRule.Threshold)), Column(table, 1));
        Assert.Equal(result.Scores.Select(plan => plan.Thresholds!.LabelRule.TieIsPositive ? "Positive" : "Negative"), Column(table, 2));
        Assert.Equal(result.Scores.Select(plan => Number(plan.PooledScore)), Column(table, 3));
        var limited = Assert.IsType<TableBlock>(Assert.Single(result.ToContent(new ContentOptions { MaxDigits = 1 }).Blocks));
        Assert.Equal(Column(table, 1), Column(limited, 1));

        var strict = Validation.SelectThreshold(Classifiers.PositiveShare(), s_features, [0, 1, 1, 0, 0, 1],
            Splits.KFold(3, shuffle: false), new ThresholdSearch(score), s_fit, Token);
        Assert.Equal("Negative", Assert.Single(Table(strict).Rows)[2].ToString());
    }

    [Fact]
    public void EachWriterEscapesTheMeasureNameOnce()
    {
        var score = new ValidationScore("error|\n\u202E", Metrics.MeanAbsoluteError, BestScore.Smallest);
        var result = Validation.SelectBest(new ValidationScores(score, ValidationScore.RootMeanSquaredError), s_plans,
            s_features, s_targets, Splits.KFold(3), s_fit, Token);
        var table = Selection(result, result.BestIndex);
        Assert.Equal(["Plan", score.Name, "RootMeanSquaredError"], Headings(table));
        Assert.Equal(result.Scores.Select(plan => Number(plan.PooledScore)), Column(table, 1));
        Assert.Equal(result.Scores.Select(plan => Number(plan.Metrics[1].PooledScore.Value)), Column(table, 2));
        Assert.Contains(@"error|\n\u202E", result.ToString(), StringComparison.Ordinal);
        Assert.Contains(@"error\|\\n\\u202E", MarkdownContentWriter.Render(result), StringComparison.Ordinal);
        Assert.Contains(@"error|\n\u202E", HtmlContentWriter.Render(result), StringComparison.Ordinal);
    }

    [Fact]
    public void RepeatedSelectionReportsEachMeanAndNamesTheComparison()
    {
        var score = new ValidationScore("error", Metrics.MeanAbsoluteError, BestScore.Smallest, ComparedScore.MeanOfFolds);
        var scores = new ValidationScores(score, ValidationScore.RootMeanSquaredError);
        var result = Validation.SelectBestRepeated(s_plans, s_features, s_targets, Splits.Repeat(Splits.KFold(3), 2),
            scores, s_fit, Token);
        var table = Selection(result, result.BestIndex);
        Assert.Equal(["Plan", "error", "RootMeanSquaredError", "Fold mean"], Headings(table));
        Assert.Equal(result.Scores.Select(plan => Number(plan.MeanPooledScore)), Column(table, 1));
        Assert.Equal(result.Scores.Select(plan => Number(plan.Repetitions.Average(run => run.Metrics[1].PooledScore.Value))),
            Column(table, 2));
        Assert.Equal(result.Scores.Select(plan => Number(plan.ComparedValue)), Column(table, 3));
        Assert.Contains("The choice used the fold mean of error.", result.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void EachRepetitionShowsItsChoicesAndTheMeanStillIncludesHiddenRows()
    {
        var scores = new ValidationScores(ValidationScore.RootMeanSquaredError, ValidationScore.MeanAbsoluteError);
        var outer = Splits.Repeat(Splits.KFold(3), 2);
        var nested = Validation.EvaluateSelectionRepeated(s_plans, s_features, s_targets, outer,
            _ => Splits.Repeat(Splits.KFold(2), 2), scores, s_fit, Token);
        var result = nested.Outer;
        var table = Table(nested);
        Assert.Equal(["Repetition", "Plans", "RootMeanSquaredError pooled", "RootMeanSquaredError fold mean",
            "MeanAbsoluteError pooled", "MeanAbsoluteError fold mean"], Headings(table));
        Assert.Equal(["0", "1", "Mean"], Column(table, 0));
        var choices = nested.Selections.GroupBy(choice => choice.Repetition)
            .Select(group => string.Join(", ", group.Select(choice => choice.BestIndex.ToString(CultureInfo.InvariantCulture))));
        Assert.Equal(choices.Append(""), Column(table, 1));
        Assert.Equal(result.Repetitions.Select(run => run.PooledScore).Append(result.MeanPooledScore).Select(Number), Column(table, 2));
        Assert.Equal(result.Repetitions.Select(run => run.MeanFoldScore).Append(result.MeanFoldScore).Select(Number), Column(table, 3));
        var pooled = result.Repetitions.Select(run => run.Metrics[1].PooledScore.Value).ToArray();
        var folds = result.Repetitions.Select(run => run.Metrics[1].MeanFoldScore).ToArray();
        Assert.Equal(pooled.Append(pooled.Average()).Select(Number), Column(table, 4));
        Assert.Equal(folds.Append(folds.Average()).Select(Number), Column(table, 5));
        var limited = Table(result, 1);
        Assert.Equal(new OmittedRows(1, 1), limited.OmittedRows);
        Assert.Equal(["0", "Mean"], Column(limited, 0));
        Assert.Equal(table.Rows[^1].Skip(2).Select(cell => cell.ToString()),
            limited.Rows[^1].Skip(1).Select(cell => cell.ToString()));
        Assert.Contains("not independent observations", result.ToString(), StringComparison.Ordinal);
        Assert.Contains("not independent observations", nested.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void HiddenUndefinedScoresAreCountedAndNamed()
    {
        var scores = new ValidationScores(ValidationScore.MeanAbsoluteError, ValidationScore.RSquared);
        double[] targets = [1, 1, 1, 1, 1, 1];
        var selected = Validation.SelectBest(scores, s_plans, s_features, targets, Splits.KFold(2), s_fit, Token);
        Assert.Contains("RSquared is undefined for plans 0, 1.", selected.ToString(), StringComparison.Ordinal);
        var repeated = Validation.CrossValidateRepeated(s_plans[0], s_features, targets, Splits.Repeat(Splits.KFold(2), 13),
            scores, s_fit, Token);
        var table = Table(repeated, 1);
        Assert.Contains(table.Notes, note => note.ToString().Contains(
            "RSquared pooled is undefined for repetitions 0, 1, 2, 3, 4, 5, 6, 7, 8, 9 and 3 more.", StringComparison.Ordinal));
        Assert.Contains("The mean of RSquared fold mean is undefined.", repeated.ToString(), StringComparison.Ordinal);
        Assert.Equal(["NaN", "NaN"], Column(table, 3));
    }

    private static TableBlock Selection(IContentSource source, int best)
    {
        var table = Table(source);
        Assert.Contains("The best score is optimistic", source.ToString(), StringComparison.Ordinal);
        Assert.Equal(Enumerable.Range(0, table.Rows.Length).Select(index =>
            index.ToString(CultureInfo.InvariantCulture) + (index == best ? " (best)" : "")), Column(table, 0));
        return table;
    }

    private static TableBlock Table(IContentSource source, int? rows = null)
    {
        Assert.Equal(TextContentWriter.Render(source), source.ToString());
        var options = new ContentOptions { MaxDigits = null, MaxRows = rows };
        return Assert.IsType<TableBlock>(Assert.Single(source.ToContent(options).Blocks));
    }

    private static string Number(double value) => value.ToString(CultureInfo.InvariantCulture);

    private static IEnumerable<string> Column(TableBlock table, int index) => table.Rows.Select(row => row[index].ToString());

    private static IEnumerable<string> Headings(TableBlock table) => table.Columns.Select(column => column.Text.ToString());
}
