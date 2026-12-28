// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.Content;

namespace Axiotypic.Learning;

public sealed class ValidationContentTests
{
    // Half of the last of six significant digits, relative to the smallest number that has them.
    private const double SixDigits = 5e-6;

    private static readonly FitOptions s_options = new() { Seed = 42 };
    private static readonly ContentOptions s_allDigits = new() { MaxDigits = null, MaxRows = null };
    private static readonly double[] s_x = [.. Enumerable.Range(0, 60).Select(row => row * 37 % 60 / 7d)];
    private static readonly double[] s_labels = [.. Enumerable.Range(0, 60).Select(row => row * 37 % 60 + (row % 3 * 12) > 40 ? 1d : 0)];
    private static readonly ValidationScores s_scores = new(ValidationScore.LogLoss, ValidationScore.BrierScore,
        ValidationScore.AreaUnderRocCurve, ValidationScore.AveragePrecision);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Tensor<double> X => Tensor.Create(s_x, [60, 1]);

    [Fact]
    public void EachCellIsTheScoreThatThePropertyHolds()
    {
        var result = Validation.CrossValidate(s_scores, Classifiers.Logistic(1), X, s_labels, Splits.KFold(10), s_options, Token);

        foreach (var options in (ContentOptions[])[s_allDigits, ContentOptions.Default])
        {
            var table = Table(result, options);
            Assert.Equal(["Fold", "LogLoss", "BrierScore", "AreaUnderRocCurve", "AveragePrecision"], Headings(table));
            Assert.Equal([.. Enumerable.Range(0, 10).Select(fold => $"{fold}"), "Mean", "Pooled"], Column(table, 0));
            Assert.Equal(options.MaxDigits, table.RoundedDigits);
            for (var i = 0; i < 4; i++)
            {
                var metric = result.Metrics[i];
                double[] expected = [.. metric.FoldScores.Select(score => score.Value), metric.MeanFoldScore, metric.PooledScore.Value];
                CheckNumbers(expected, Column(table, i + 1), options);
            }
        }
    }

    [Fact]
    public void AMetricWithoutANameHasOneColumn()
    {
        var result = Validation.CrossValidate(Regressors.Mean(), X, s_x, Splits.KFold(5), Metrics.MeanAbsoluteError, s_options, Token);

        var table = Table(result, s_allDigits);

        Assert.Equal(["Fold", "Score"], Headings(table));
        CheckNumbers([.. result.FoldScores, result.MeanFoldScore, result.PooledScore], Column(table, 1), s_allDigits);
        Assert.Contains("The result does not hold the name of the metric.", Notes(table));
        Assert.Contains("60 rows, 5 folds, seed 42.", Notes(table));
    }

    [Fact]
    public void AnUndefinedScoreShowsAsNaNWithItsReason()
    {
        // Fold 0 has only negative rows, and fold 2 has only positive ones.
        double[] labels = [0, 0, 0, 1, 1, 1];
        var x = Tensor.Create<double>([1, 2, 3, 4, 5, 6], [6, 1]);
        var constant = new ValidationScore("Never", (_, _) => double.NaN, BestScore.Smallest);
        var request = new ValidationScores(ValidationScore.LogLoss, ValidationScore.AreaUnderRocCurve, ValidationScore.AveragePrecision, constant);
        var result = Validation.CrossValidate(request, Classifiers.PositiveShare(), x, labels, Splits.KFold(3, shuffle: false), s_options, Token);

        var table = Table(result, ContentOptions.Default);

        Assert.DoesNotContain("NaN", Column(table, 1));
        Assert.Equal(["NaN", "0.5", "NaN", "NaN"], Column(table, 2)[..4]);
        Assert.NotEqual("NaN", Column(table, 2)[4]);
        Assert.Equal(["NaN", "NaN", "NaN", "NaN", "NaN"], Column(table, 4));
        Assert.All(table.Columns.Skip(1), column => Assert.Equal(CellAlignment.End, column.Alignment));
        Assert.Equal(
            [
                "AreaUnderRocCurve is NaN in folds 0 and 2. The area under the ROC curve needs both positive and negative rows.",
                "AveragePrecision is NaN in fold 0. Average precision needs a positive row.",
                "Never is NaN in every fold and in the pooled score. The metric returned NaN.",
                "If a fold is NaN, the mean of the folds is NaN too.",
            ],
            Notes(table)[^4..]);
    }

    [Fact]
    public void MeasuresThatShareAReasonShareANote()
    {
        // Every row of fold 1 has weight 0.
        double[] weights = [1, 1, 0, 0, 1, 1];
        double[] y = [1, 3, 2, 5, 4, 7];
        var request = new ValidationScores(ValidationScore.RootMeanSquaredError, ValidationScore.MeanAbsoluteError)
            .WithWeights(weights, WeightUse.ScoreOnly);
        var result = Validation.CrossValidate(request, Regressors.Mean(), Tensor.Create(y, [6, 1]), y,
            Splits.KFold(3, shuffle: false), s_options, Token);

        Assert.Contains("RootMeanSquaredError and MeanAbsoluteError are NaN in fold 1. Every row being scored has weight 0.",
            Notes(Table(result, ContentOptions.Default)));
    }

    [Fact]
    public void AMeanOfOppositeInfinitiesIsExplained()
    {
        var result = new CrossValidationResult(1, [0, 1], [0, 0], [double.PositiveInfinity, double.NegativeInfinity], 2);

        var table = Table(result, ContentOptions.Default);

        Assert.Equal(["Infinity", "-Infinity", "NaN", "2"], Column(table, 1));
        Assert.Equal("The mean of the folds is NaN for Score, because its scores include infinities of opposite signs.", Notes(table)[^1]);
    }

    [Fact]
    public void AMetricWithoutAReasonSaysSo()
    {
        var result = new CrossValidationResult(1, [0, 1], [0, 0], [double.NaN, 1], double.NaN);

        Assert.Contains("Score is NaN in fold 0 and in the pooled score. The result does not hold the reason.",
            Notes(Table(result, ContentOptions.Default)));
    }

    [Theory]
    [InlineData(null, 30, 0)]
    [InlineData(30, 30, 0)]
    [InlineData(5, 5, 3)]
    [InlineData(1, 1, 1)]
    public void ManyFoldsShowTheFirstAndLastAndAlwaysTheMeanAndPooledScore(int? maxRows, int shown, int index)
    {
        double[] scores = [.. Enumerable.Range(0, 30).Select(fold => (double)fold)];
        scores[17] = double.NaN;
        var result = new CrossValidationResult(1, [.. Enumerable.Range(0, 30)], new double[30], scores, 8);

        var table = Table(result, new ContentOptions { MaxRows = maxRows });

        Assert.Equal(shown + 2, table.Rows.Length);
        Assert.Equal(shown is 30 ? null : new OmittedRows(index, 30 - shown), table.Omitted);
        Assert.Equal(["Mean", "Pooled"], Column(table, 0)[^2..]);
        Assert.Equal(["NaN", "8"], Column(table, 1)[^2..]);
        Assert.Equal("0", Column(table, 0)[0]);
        if (shown > 1)
        {
            Assert.Equal("29", Column(table, 0)[^3]);
        }

        // The note also covers a fold that the table leaves out.
        Assert.Contains("Score is NaN in fold 17. The result does not hold the reason.", Notes(table));
    }

    [Fact]
    public void ANoteNamesTenFoldsAtMost()
    {
        double[] scores = [.. Enumerable.Repeat(double.NaN, 12), 1];
        var result = new CrossValidationResult(1, [.. Enumerable.Range(0, 13)], new double[13], scores, 1);

        Assert.Contains("Score is NaN in folds 0, 1, 2, 3, 4, 5, 6, 7, 8, 9 and others. The result does not hold the reason.",
            Notes(Table(result, ContentOptions.Default)));
    }

    [Fact]
    public void TheCautionAboutTheSpreadNeedsTwoFolds()
    {
        var one = new CrossValidationResult(1, [-1, 0], [double.NaN, 0], [2], 2);
        var two = new CrossValidationResult(1, [0, 1], [0, 0], [2, 3], 2);

        Assert.Single(one.ToContent(ContentOptions.Default).Blocks);
        Assert.Contains("Some rows were only used for training, so no score counts them.", Notes(Table(one, ContentOptions.Default)));
        var caution = Assert.IsType<CalloutBlock>(two.ToContent(ContentOptions.Default).Blocks[1]);
        Assert.Contains("not independent", Text(caution.Text), StringComparison.Ordinal);
        Assert.Contains("standard error", Text(caution.Text), StringComparison.Ordinal);
    }

    [Fact]
    public void NestedValidationAddsThePlanThatEachFoldChose()
    {
        // Two visits of each of three children. The folds disagree about the penalty.
        int[] child = [0, 1, 2, 0, 1, 2];
        var x = Tensor.Create<double>([1, 2, 3, 4, 5, 6], [6, 1]);
        double[] y = [1, 2, 3, 4, 9, 0];
        var plans = new[] { 1d, 10 }.Select(penalty => Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(penalty))).ToArray();
        var split = Splits.GroupKFold(3, child, shuffle: false);
        var request = new ValidationScores(ValidationScore.RootMeanSquaredError, ValidationScore.MeanAbsoluteError);
        var named = Validation.EvaluateSelection(request, plans, x, y, split, Inner, s_options, Token);
        var unnamed = Validation.EvaluateSelection(plans, x, y, split, Inner, Metrics.RootMeanSquaredError,
            BestScore.Smallest, options: s_options, cancellationToken: Token);
        Assert.Equal([1, 1, 0], named.Selections.Select(selection => selection.BestIndex));

        foreach (var (content, outer, selections) in new[]
        {
            (named.ToContent(s_allDigits), named.Outer, named.Selections),
            (unnamed.ToContent(s_allDigits), unnamed.Outer, unnamed.Selections),
        })
        {
            var table = Assert.IsType<TableBlock>(content.Blocks[0]);
            var scores = Table(outer, s_allDigits);
            Assert.Equal([.. Headings(scores), "Plan"], Headings(table));
            for (var column = 0; column < scores.Columns.Length; column++)
            {
                Assert.Equal(Column(scores, column), Column(table, column));
            }

            Assert.Equal([.. selections.Select(selection => $"{selection.BestIndex}"), "", ""], Column(table, table.Columns.Length - 1));
            Assert.IsType<CalloutBlock>(content.Blocks[1]);
        }

        Assert.Equal(TextContentWriter.Render(named), named.ToString());
        Assert.Equal(TextContentWriter.Render(unnamed), unnamed.ToString());

        ValidationSplit Inner(IReadOnlyList<int> rows) => Splits.GroupKFold(2, [.. rows.Select(row => child[row])], shuffle: false);
    }

    [Fact]
    public void ATunedThresholdIsPartOfTheChoice()
    {
        var plans = new[] { Classifiers.Logistic(1), Classifiers.Logistic(10) };
        var search = new ThresholdSearch(ValidationScore.Accuracy(new LabelRule()));
        var result = Validation.EvaluateThreshold(plans, X, s_labels, Splits.KFold(4),
            _ => Splits.KFold(3), search, s_options, Token);

        var table = Assert.IsType<TableBlock>(result.ToContent(s_allDigits).Blocks[0]);

        Assert.Equal(["Fold", "Score", "Plan", "Threshold"], Headings(table));
        CheckNumbers([.. result.Selections.Select(selection => selection.LabelRule!.Threshold)], Column(table, 3)[..4], s_allDigits);
        Assert.Equal(["", ""], Column(table, 3)[4..]);
    }

    [Fact]
    public void TenFoldsFitATerminalOf80Columns()
    {
        var result = Validation.CrossValidate(new ValidationScores(s_scores.Primary, [.. s_scores.All.Skip(1),
            ValidationScore.MeanAbsoluteError, ValidationScore.RootMeanSquaredError, ValidationScore.RSquared, ValidationScore.MedianAbsoluteError]),
            Classifiers.Logistic(1), X, s_labels, Splits.KFold(10), s_options, Token);

        Assert.All(Lines(result), line => Assert.True(line.Length <= 80, line));
        Assert.Contains(Lines(result), line => line.Contains("columns do not fit and are not shown", StringComparison.Ordinal));

        // Three measures need no column to go.
        var three = Validation.CrossValidate(new ValidationScores(ValidationScore.LogLoss, ValidationScore.BrierScore, ValidationScore.AreaUnderRocCurve),
            Classifiers.Logistic(1), X, s_labels, Splits.KFold(10), s_options, Token);
        Assert.All(Lines(three), line => Assert.True(line.Length <= 80, line));
        Assert.DoesNotContain(Lines(three), line => line.Contains("not shown", StringComparison.Ordinal));

        static string[] Lines(CrossValidationResult result)
        {
            using var output = new StringWriter();
            using (var page = new ConsoleContentWriter(output) { Terminal = new() { Width = 80 } })
            {
                page.Write(result);
            }

            return output.ToString().ReplaceLineEndings("\n").Split('\n');
        }
    }

    [Fact]
    public void ToStringWritesTheSameTextInEveryCulture()
    {
        var result = new CrossValidationResult(7, [0, 1], [0, 0], [1.5, 2.25], 1.75);
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            Assert.Equal(
                """
                Validation scores

                Fold    Score
                ------  -----
                0         1.5
                1        2.25
                Mean    1.875
                Pooled   1.75

                2 rows, 2 folds, seed 7.
                Folds are numbered from 0.
                The pooled score is computed once, from the predictions for the test rows of all folds together.
                The result does not hold the name of the metric.

                Note: The scores of the folds are not independent, because the rows that one fold tests help to train the models of the others. Do not use the spread of the scores as a standard error.

                """.ReplaceLineEndings("\n"),
                result.ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }

        Assert.Contains("2,25", TextContentWriter.Render(result, new ContentOptions { FormatProvider = CultureInfo.GetCultureInfo("de-DE") }),
            StringComparison.Ordinal);
    }

    private static TableBlock Table(CrossValidationResult result, ContentOptions options) =>
        Assert.IsType<TableBlock>(result.ToContent(options).Blocks[0]);

    private static string Text(RichText text) => string.Concat(text.Runs.Select(run => run.Text));

    private static string[] Headings(TableBlock table) => [.. table.Columns.Select(column => Text(column.Text))];

    private static string[] Column(TableBlock table, int column) => [.. table.Rows.Select(row => Text(row[column]))];

    private static string[] Notes(TableBlock table) => [.. table.Notes.Select(Text)];

    private static void CheckNumbers(double[] expected, string[] cells, ContentOptions options)
    {
        Assert.Equal(expected.Length, cells.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            var actual = double.Parse(cells[i], CultureInfo.InvariantCulture);
            Assert.Equal(expected[i], actual, options.MaxDigits is null ? 0 : SixDigits * Math.Abs(expected[i]));
        }
    }
}
