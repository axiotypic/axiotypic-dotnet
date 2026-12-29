// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

public sealed class CurveTests
{
    private static readonly FitOptions s_options = new() { Seed = 42, MaxDegreeOfParallelism = 3 };
    private static readonly ValidationScores s_scores = new(ValidationScore.MeanAbsoluteError);
    private static readonly double[] s_y = [1, 2, 3, 4, 5, 6, 7, 8];
    private static readonly double[] s_sizes = [0.25, 0.5, 1];
    private static readonly double[] s_penalties = [1, 2, 6];
    private static readonly SplitSequence s_split = Splits.Repeat(Splits.KFold(2, shuffle: false), 1);
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static Tensor<double> Column(double[] values) => Tensor.Create(values, [values.Length, 1]);

    [Theory]
    [InlineData(1, false)]
    [InlineData(3, true)]
    public void BothSidesOfEveryPointMatchSeparatePipelineFits(int workers, bool timings)
    {
        double[] x = [1, 4, 1, 2, 3, 8, 3, 9];
        var split = Splits.Repeat(Splits.KFold(3), 2);
        var options = s_options with { MaxDegreeOfParallelism = workers };
        var progress = new ValidationProgress();
        var scores = new ValidationScores(ValidationScore.MeanAbsoluteError, ValidationScore.RootMeanSquaredError)
        {
            IncludeTimings = timings,
            KeepModels = true,
            Progress = progress,
        };
        static RegressionPipeline<RidgeRegressionModel> Plan(double p) =>
            Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(p));
        var curve = Validation.ValidationCurve(scores, SearchSpace.Grid(s_penalties), Plan, Column(x), s_y,
            split, options, Token);

        Assert.Equal(42UL, curve.Seed);
        Assert.Equal(s_penalties, curve.Points.Select(point => point.Setting));
        Assert.Equal(18, progress.Read().FoldCount);
        Assert.Equal(18, progress.Read().CompletedFolds);
        Assert.False(Assert.Single(progress.Read().Searches).RefitStarted);
        for (var r = 0; r < 2; r++)
        {
            var rows = split.Draw(s_y.Length, curve.Seed, r);
            foreach (var point in curve.Points)
            {
                var draw = point.Repetitions[r];
                var run = options with { Seed = split.SeedFor(curve.Seed, r) };
                Assert.Equal(run.Seed, draw.Seed);
                Assert.Equal(timings ? 3 : 0, draw.Timings.Count);
                for (var i = 0; i < 3; i++)
                {
                    var train = rows[i].TrainingRows;
                    var test = rows[i].TestRows;
                    Assert.Equal(train, draw.Splits[i].TrainingRows);
                    Assert.Equal(test, draw.Splits[i].TestRows);
                    var model = Plan(point.Setting).Fit(X(train), Y(train), run, Token);
                    Assert.Equal(model.Standardizer.Means, draw.FoldModels[i].Standardizer.Means);
                    Check(train, draw.Metrics[0].TrainingScores[i], draw.Metrics[1].TrainingScores[i]);
                    Check(test, draw.Metrics[0].FoldScores[i], draw.Metrics[1].FoldScores[i]);

                    void Check(IReadOnlyList<int> side, ScoreValue absolute, ScoreValue root)
                    {
                        var predictions = model.Predict(X(side));
                        Assert.Equal(side.Count, absolute.SampleCount);
                        Assert.Equal(Metrics.MeanAbsoluteError(Y(side), predictions), absolute.Value, 12);
                        Assert.Equal(Metrics.RootMeanSquaredError(Y(side), predictions), root.Value, 12);
                    }
                }
            }
        }

        Tensor<double> X(IReadOnlyList<int> rows) => Column([.. rows.Select(i => x[i])]);
        static double[] Y(IReadOnlyList<int> rows) => [.. rows.Select(i => s_y[i])];
    }

    [Fact]
    public void PenaltiesAndTrainingFractionsMatchTheFSharpExample()
    {
        var x = Column(new double[8]);
        var grid = Validation.ValidationCurve(s_scores, SearchSpace.Grid(s_penalties),
            p => Regressors.Ridge(p, penalizeIntercept: true), x, s_y, s_split, s_options, Token);
        Assert.Equal(s_penalties, grid.Points.Select(point => point.Setting));
        foreach (var point in grid.Points)
        {
            // All features are zero, so the intercept is the training sum divided by 4 + p.
            var scores = Assert.Single(point.Repetitions).Metrics[0];
            for (var fold = 0; fold < 2; fold++)
            {
                var intercept = (fold == 0 ? 26 : 10) / (4 + point.Setting);
                var first = s_y[..4].Average(y => Math.Abs(y - intercept));
                var last = s_y[4..].Average(y => Math.Abs(y - intercept));
                Assert.Equal(fold == 0 ? last : first, scores.TrainingScores[fold].Value, 12);
                Assert.Equal(fold == 0 ? first : last, scores.FoldScores[fold].Value, 12);
            }
        }

        var curve = Validation.LearningCurve(s_scores, s_sizes, Regressors.Mean(), x, s_y, s_split, s_options, Token);
        Assert.Equal(s_sizes, curve.Points.Select(point => point.Setting));
        // The first fold starts with 7, then 6 and 7. The second starts with 4, then 3 and 4.
        Assert.Equal([0, 0, 0.5, 0.5, 1, 1],
            curve.Points.SelectMany(p => p.Repetitions[0].Metrics[0].TrainingScores.Select(s => s.Value)));
        Assert.Equal([4.5, 2.5, 4, 3, 4, 4],
            curve.Points.SelectMany(p => p.Repetitions[0].Metrics[0].FoldScores.Select(s => s.Value)));
    }

    [Fact]
    public void LargerSubsetsKeepTheirRowsAndTheFullSizeMatchesOrdinaryValidation()
    {
        var split = Splits.Repeat(Splits.KFold(3), 2);
        var x = Column(s_y);
        var plan = Regressors.Ridge(2);
        var scores = s_scores.WithWeights(s_y);
        var curve = Validation.LearningCurve(scores, s_sizes, plan, x, s_y, split, cancellationToken: Token);
        var options = s_options with { Seed = curve.Seed };
        var replay = Validation.LearningCurve(new ValidationScores(ValidationScore.MeanAbsoluteError)
        {
            IncludeTimings = true,
        }.WithWeights(s_y), s_sizes, plan, x, s_y, split, options, Token);
        for (var r = 0; r < 2; r++)
        {
            var rows = split.Draw(s_y.Length, curve.Seed, r);
            var ordinary = Validation.CrossValidate(scores, plan, x, s_y, Splits.KFold(3),
                options with { Seed = split.SeedFor(curve.Seed, r) }, Token);
            for (var i = 0; i < 3; i++)
            {
                IReadOnlyList<int> previous = [];
                foreach (var point in curve.Points)
                {
                    var draw = point.Repetitions[r];
                    var subset = draw.Splits[i];
                    Assert.Equal(rows[i].TestRows, subset.TestRows);
                    Assert.Empty(subset.TrainingRows.Intersect(subset.TestRows));
                    Assert.Empty(previous.Except(subset.TrainingRows));
                    Assert.True(subset.TrainingRows.Count > previous.Count);
                    previous = subset.TrainingRows;
                    var again = replay.Points.Single(p => p.Setting == point.Setting).Repetitions[r];
                    Assert.Equal(previous, again.Splits[i].TrainingRows);
                    Assert.Empty(draw.Timings);
                    Assert.Equal(3, again.Timings.Count);
                    Assert.Equal(draw.Metrics[0].FoldScores[i].Value, again.Metrics[0].FoldScores[i].Value);
                    Assert.Equal(draw.Metrics[0].TrainingScores[i].Value, again.Metrics[0].TrainingScores[i].Value);
                }

                Assert.Equal(rows[i].TrainingRows, previous);
                Assert.Equal(ordinary.FoldScores[i], curve.Points[^1].Repetitions[r].Metrics[0].FoldScores[i].Value);
            }
        }
    }

    [Fact]
    public void GroupCountsIncludeEveryRowOrNoneOfEachGroup()
    {
        int[] groups = [7, 8, 7, 9, 10, 9, 11, 12];
        int[] labels = [1, 0, 0, 0, 1, 1, 1, 0];
        ValidationSplit[] rules =
        [
            Splits.GroupKFold(2, groups), Splits.GroupHoldout(0.3, groups),
            Splits.StratifiedGroupKFold(2, groups, labels), Splits.StratifiedGroupHoldout(0.3, groups, labels),
        ];
        foreach (var rule in rules)
        {
            var sequence = Splits.Repeat(rule, 1);
            var full = sequence.Draw(groups.Length, 42);
            foreach (var split in new[] { sequence, Splits.FromRows(full) })
            {
                var curve = Validation.LearningCurve(s_scores, s_sizes, Regressors.Mean(), Column(s_y), s_y,
                    split, s_options, Token);
                for (var i = 0; i < full.Count; i++)
                {
                    IReadOnlyList<int> previous = [];
                    foreach (var point in curve.Points)
                    {
                        var draw = point.Repetitions[0];
                        var rows = draw.Splits[i];
                        var selected = rows.TrainingRows.Select(j => groups[j]).Distinct().ToArray();
                        Assert.Equal(selected.Length, rows.TrainingGroupCount);
                        Assert.Equal((int)Math.Ceiling(full[i].TrainingGroupCount * point.Setting), selected.Length);
                        Assert.Equal(full[i].TestRows, rows.TestRows);
                        Assert.Equal(6 - full[i].TrainingGroupCount, rows.TestGroupCount);
                        Assert.Empty(previous.Except(rows.TrainingRows));
                        Assert.Equal(Enumerable.Range(0, groups.Length).Where(j => selected.Contains(groups[j])),
                            rows.TrainingRows);
                        Assert.Equal(rows.TrainingRows.Count, draw.Metrics[0].TrainingScores[i].SampleCount);
                        previous = rows.TrainingRows;
                    }
                }
            }
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ForwardSubsetsUseRecentWholeTimesAndExcludeTheGapFromTheScaler(bool growing)
    {
        int[] times = [0, 1, 1, 2, 3, 3, 4, 5, 5, 6, 7, 8];
        double[] x = [1e9, 1, 2, 3, 4, 5, -1e9, 7, 8, 9, 10, 11];
        var y = Array.ConvertAll(times, i => (double)i);
        var sequence = Splits.Forward(times, 4, 1, 1, gap: 1, growing: growing);
        var full = sequence.Draw(x.Length, 42);
        var scores = new ValidationScores(ValidationScore.MeanAbsoluteError) { KeepModels = true };
        var plan = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(1));
        foreach (var split in new[] { sequence, Splits.FromRows(full) })
        {
            var curve = Validation.LearningCurve(scores, s_sizes, plan, Column(x), y, split, s_options, Token);
            var half = curve.Points[1].Repetitions[0];
            Assert.Equal([3, 4, 5], half.Splits[0].TrainingRows);
            Assert.Equal([7, 8], half.Splits[0].TestRows);
            Assert.Equal(4, half.FoldModels[0].Standardizer.Means[0], 12);
            Assert.Equal(Math.Sqrt(2.0 / 3), half.FoldModels[0].Standardizer.Scales[0], 12);
            for (var i = 0; i < full.Count; i++)
            {
                foreach (var point in curve.Points)
                {
                    var rows = point.Repetitions[0].Splits[i];
                    var count = (int)Math.Ceiling((growing ? 4 + i : 4) * point.Setting);
                    Assert.Equal(count, rows.TrainingGroupCount);
                    Assert.Equal(1, rows.TestGroupCount);
                    Assert.Equal(full[i].TestRows, rows.TestRows);
                    Assert.Equal(Enumerable.Range(0, x.Length).Where(j => times[j] >= i + 4 - count && times[j] < i + 4),
                        rows.TrainingRows);
                }
            }
        }
    }

    [Fact]
    public void ExplicitRowsKeepTheirOrderAndNeverRecoverAnOmittedRow()
    {
        var split = Splits.FromRows([new RowSplit(8, [5, 0, 4, 1], [7, 2])]);
        var curve = Validation.LearningCurve(s_scores, s_sizes, Regressors.Mean(), Column(s_y), s_y, split,
            s_options, Token);
        Assert.Equal([0, 4], curve.Points[1].Repetitions[0].Splits[0].TrainingRows);
        Assert.Equal([5, 0, 4, 1], curve.Points[2].Repetitions[0].Splits[0].TrainingRows);
        Assert.All(curve.Points, p => Assert.Equal([7, 2], p.Repetitions[0].Splits[0].TestRows));
    }

    [Fact]
    public void MissingClassesOrPositiveWeightsStopTheCurveWithoutRedrawing()
    {
        double[] y = [0, 1, 0, 0, 1, 0, 1, 0];
        var split = Splits.Forward(s_y, 4, 2, 2);
        var error = Assert.Throws<ArgumentException>("fractions", () =>
            Validation.LearningCurve(s_scores, s_sizes, Classifiers.PositiveShare(), Column(s_y), y, split,
                s_options, Token));
        Assert.Contains("repetition 0, split 0", error.Message, StringComparison.Ordinal);
        Assert.Contains("class 1", error.Message, StringComparison.Ordinal);
        var weighted = s_scores.WithWeights([1, 1, 0, 0, 1, 1, 1, 1]);
        Assert.Throws<ArgumentException>("weights", () =>
            Validation.LearningCurve(weighted, s_sizes, Regressors.Ridge(1), Column(s_y), y, split, s_options, Token));
    }

    [Fact]
    public void UndefinedScoresStayInTheReportAndSampledSettingsReplay()
    {
        var space = SearchSpace.Grid(s_penalties).Sample(2);
        var scores = new ValidationScores(ValidationScore.RSquared);
        var curve = Validation.ValidationCurve(scores, space, p => Regressors.Ridge(p), Column(s_y),
            new double[8], s_split, cancellationToken: Token);
        Assert.Equal(space.Draw(curve.Seed, Token), curve.Points.Select(p => p.Setting));
        foreach (var point in curve.Points)
        {
            var draw = point.Repetitions[0];
            Assert.Empty(draw.FoldModels);
            Assert.True(double.IsNaN(draw.PooledScore));
            Assert.NotNull(draw.Metrics[0].TrainingScores[0].UndefinedReason);
            Assert.NotNull(draw.Metrics[0].FoldScores[0].UndefinedReason);
        }
    }

    [Fact]
    public void SizesRoundUpWithinEachSplitAndKeepEqualRoundedSizes()
    {
        var y = new double[101];
        var split = Splits.FromRows([new RowSplit(101, [.. Enumerable.Range(0, 100)], [100])]);
        var curve = Validation.LearningCurve(s_scores, [double.Epsilon, 0.01, 0.14, 0.141, 1],
            Regressors.Mean(), Column(y), y, split, s_options, Token);
        Assert.Equal([1, 1, 14, 15, 100], curve.Points.Select(p => p.Repetitions[0].Splits[0].TrainingRows.Count));
    }

    [Fact]
    public void InvalidFractionsExcessiveCountsAndCancellationFailBeforeFitting()
    {
        var x = Column(s_y);
        var plan = Regressors.Mean();
        double[][] invalid = [[], [0], [double.NaN], [1.01], [0.7, 0.5], [0.5, 0.5]];
        foreach (var sizes in invalid)
        {
            Assert.Throws<ArgumentException>("fractions", () =>
                Validation.LearningCurve(s_scores, sizes, plan, x, s_y, s_split, s_options, Token));
        }

        var huge = SearchSpace.Sample(Array.MaxLength, _ => 1);
        Assert.Throws<ArgumentException>("space", () => Validation.ValidationCurve(s_scores, huge,
            _ => plan, x, s_y, s_split, s_options, Token));
        using var canceled = CancellationTokenSource.CreateLinkedTokenSource(Token);
        canceled.Cancel();
        Assert.Throws<OperationCanceledException>(() => Validation.LearningCurve(s_scores, s_sizes, plan, x, s_y,
            s_split, s_options, canceled.Token));
    }
}
