// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.MachineLearning.Modeling;

public sealed class FrameClassificationValidationTests
{
    private static readonly ColumnRef<double> Hours = Col.Named<double>("hours");
    private static readonly ColumnRef<string> Site = Col.Named<string>("site");
    private static readonly ColumnRef<int> Person = Col.Named<int>("person");
    private static readonly ColumnRef<double> Outcome = Col.Named<double>("outcome");
    private static readonly int[] s_people = [1, 2, 3, 4, 5, 6, 1, 2, 3, 4, 5, 6];
    private static readonly double[] s_labels = [0, 1, 1, 0, 1, 0, 1, 0, 0, 1, 0, 1];
    private static readonly FitOptions s_options = new() { Seed = 1729, MaxDegreeOfParallelism = 3 };
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static ReadOnlyDataFrame Visits =>
    [
        ReadOnlySeries.Create([0d, 2, double.NaN, 2, 6, -3, 2, 1, 3, double.NaN, 0, 2], "hours"),
        ReadOnlySeries.Create(["A", "A", "A", "A", "A", "A", "B", "B", "B", "B", "B", "B"], "site"),
        ReadOnlySeries.Create(s_people, "person"),
        ReadOnlySeries.Create(s_labels, "outcome"),
    ];

    private static FrameLogisticPlan Plan(string? unknownLevel = null, LabelRule? rule = null) =>
        Features.Combine(Hours.ImputeMean().Standardize(), Site.Trim().Treatment("A", unknownLevel: unknownLevel))
            .Then(Classifiers.Logistic(1, rule));

    [Fact]
    public void GroupedAndRepeatedPredictionsMatchSeparateFitsOnTheSameRows()
    {
        var data = Visits;
        var plan = Plan(rule: new LabelRule(positiveLabel: 0, negativeLabel: 1, threshold: 0.4, tieIsPositive: false));
        var split = Splits.GroupKFold(3, s_people);
        var sequence = Splits.Repeat(split, 3);
        var scores = new ValidationScores(ValidationScore.BrierScore, ValidationScore.Accuracy(plan.LabelRule))
        {
            KeepModels = true,
            IncludeTrainingScores = true,
            IncludeTimings = true,
        };
        var single = FrameValidation.CrossValidate(scores, plan, data, Outcome, split, s_options, Person, Token);
        var progress = new ValidationProgress();
        var monitored = new ValidationScores(ValidationScore.BrierScore) { Progress = progress };
        var repeated = FrameValidation.CrossValidateRepeated(monitored, plan, data, Outcome, sequence, s_options,
            Person, Token);
        var serial = FrameValidation.CrossValidateRepeated(scores, plan, data, Outcome, sequence,
            s_options with { MaxDegreeOfParallelism = 1 }, Person, Token);

        Assert.Equal((0, 1), (single.PositiveLabel, single.NegativeLabel));
        Assert.Equal((0, 1), (repeated.PositiveLabel, repeated.NegativeLabel));
        Assert.Empty(repeated.Repetitions[0].FoldModels);
        Assert.Equal(9, progress.Read().CompletedFolds);
        Assert.All(repeated.TestCounts, count => Assert.Equal(3, count));
        Assert.Equal(serial.Predictions, repeated.Predictions);
        Assert.Equal(serial.MeanPooledScore, repeated.MeanPooledScore);
        var expected = new List<TestPrediction>();
        var actual = s_labels.Select(label => 1 - label).ToArray();
        var pooled = new double[sequence.Repetitions];
        for (var r = 0; r < sequence.Repetitions; r++)
        {
            var run = serial.Repetitions[r];
            var rows = sequence.Draw(data.RowCount, serial.Seed, r);
            Assert.Equal(sequence.SeedFor(serial.Seed, r), run.Seed);
            Assert.Equal(rows.Count, run.Timings.Count);
            var probabilities = new double[data.RowCount];
            var correct = 0;
            for (var fold = 0; fold < rows.Count; fold++)
            {
                var train = rows[fold].TrainingRows.ToArray();
                var test = rows[fold].TestRows.ToArray();
                Assert.Equal(train, run.Splits[fold].TrainingRows);
                Assert.Equal(test, run.Splits[fold].TestRows);
                Assert.Empty(train.Select(i => s_people[i]).Intersect(test.Select(i => s_people[i])));

                var training = data.TakeRows(train);
                var query = data.TakeRows(test).SelectColumns(Site, Hours);
                var manual = plan.Fit(training, Outcome, splitKey: Person, cancellationToken: Token);
                var predicted = manual.PredictProbabilities(query);
                var decisions = manual.PredictLabels(query);
                var trainingScore = Metrics.BrierScore(train.Select(i => actual[i]).ToArray(),
                    manual.PredictProbabilities(training));
                Assert.Equal(trainingScore, run.Metrics[0].TrainingScores[fold].Value);
                Assert.Equal(decisions, run.FoldModels[fold].PredictLabels(query));
                Assert.Equal(Metrics.BrierScore(test.Select(i => actual[i]).ToArray(), predicted),
                    run.Metrics[0].FoldScores[fold].Value);
                if (r == 0)
                {
                    Assert.Equal(decisions, single.FoldModels[fold].PredictLabels(query));
                }

                for (var i = 0; i < test.Length; i++)
                {
                    var row = test[i];
                    expected.Add(new TestPrediction(r, fold, row, predicted[i]));
                    probabilities[row] = predicted[i];
                    Assert.Equal(predicted[i] > 0.4 ? 0 : 1, decisions[i]);
                    if (decisions[i] == s_labels[row])
                    {
                        correct++;
                    }

                    if (r == 0)
                    {
                        Assert.Equal(fold, single.FoldAssignments[row]);
                        Assert.Equal(predicted[i], single.Predictions[row]);
                    }
                }
            }

            pooled[r] = Metrics.BrierScore(actual, probabilities);
            Assert.Equal(pooled[r], run.PooledScore);
            Assert.Equal((double)correct / data.RowCount, run.Metrics[1].PooledScore.Value, 1e-14);
        }

        Assert.Equal(expected, repeated.Predictions);
        Assert.Equal(pooled[0], single.PooledScore);
        Assert.Equal(pooled.Average(), repeated.MeanPooledScore, 1e-14);
    }

    [Fact]
    public void TestOnlySitesAndExtremeValuesCannotChangeTheFittedState()
    {
        static ReadOnlyDataFrame Data(string site, double hours) =>
        [
            ReadOnlySeries.Create([0d, 2, double.NaN, 2, hours, double.NaN], "hours"),
            ReadOnlySeries.Create(["A", "B", "A", "B", site, site], "site"),
            ReadOnlySeries.Create([0d, 1, 1, 0, 0, 1], "outcome"),
        ];
        var split = Splits.FromAssignments([-1, -1, -1, -1, 0, 0]);
        var first = Data("C", 1000);
        var scores = new ValidationScores(ValidationScore.LogLoss) { KeepModels = true };
        var error = Assert.Throws<InvalidOperationException>(() => FrameValidation.CrossValidate(
            scores, Plan(), first, Outcome, split, cancellationToken: Token));
        Assert.Contains("Fold 0", error.Message, StringComparison.Ordinal);
        Assert.Contains("site", error.Message, StringComparison.Ordinal);
        Assert.Contains("row 4", error.Message, StringComparison.Ordinal);
        var repeated = Assert.Throws<InvalidOperationException>(() => FrameValidation.CrossValidateRepeated(
            scores, Plan(), first, Outcome, Splits.Repeat(split, 2), s_options, cancellationToken: Token));
        Assert.Contains("repetition 0, split 0", repeated.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("predicting", repeated.Message, StringComparison.Ordinal);
        Assert.Contains("row 4", repeated.InnerException!.Message, StringComparison.Ordinal);

        FittedFrameLogistic Check(ReadOnlyDataFrame frame)
        {
            var report = FrameValidation.CrossValidate(scores, Plan("Other"), frame, Outcome, split,
                cancellationToken: Token);
            Assert.All(report.Predictions.Take(4), value => Assert.True(double.IsNaN(value)));
            Assert.Equal(0.516550, report.Predictions[5], 1e-6);
            var model = Assert.Single(report.FoldModels);
            var hours = Assert.IsType<FittedNumericFeature>(model.Encoder.Features[0]);
            Assert.Equal(4d / 3, hours.FillValue, 1e-14);
            Assert.NotNull(hours.Standardizer);
            Assert.Equal(4d / 3, hours.Standardizer.Means[0], 1e-14);
            Assert.Equal(Math.Sqrt(2d / 3), hours.Standardizer.Scales[0], 1e-14);
            Assert.Equal(["A", "B", "Other"], Assert.IsType<FittedTreatmentFeature>(model.Encoder.Features[1]).Levels.Keys);
            return model;
        }

        var high = Check(first);
        var low = Check(Data("D", -1000));
        Assert.Equal(high.Model.Intercept, low.Model.Intercept);
        Assert.Equal(high.Model.Slopes, low.Model.Slopes);
    }

    [Fact]
    public void ScoreOnlyWeightsChangeScoresWithoutChangingProbabilitiesOrTraining()
    {
        var plan = Plan(rule: new LabelRule(0, 1));
        var data = Visits;
        var split = Splits.GroupKFold(3, s_people);
        var scores = new ValidationScores(ValidationScore.BrierScore, ValidationScore.LogLoss)
        {
            KeepModels = true,
            IncludeTrainingScores = true,
        };
        var actual = s_labels.Select(value => 1 - value).ToArray();
        // Only the first person counts in the scores. A fold can have zero scoring weight.
        double[] weights = [2, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0];
        var weighted = scores.WithWeights(weights, WeightUse.ScoreOnly);
        var original = FrameValidation.CrossValidate(scores, plan, data, Outcome, split, s_options, Person, Token);
        var report = FrameValidation.CrossValidate(weighted, plan, data, Outcome, split, s_options, Person, Token);
        Assert.Equal(original.FoldAssignments, report.FoldAssignments);
        Assert.Equal(original.Predictions, report.Predictions);
        Assert.Equal(Metrics.BrierScore(actual, report.Predictions.ToArray(), weights), report.PooledScore);
        Assert.Equal(Metrics.LogLoss(actual, report.Predictions.ToArray(), weights), report.Metrics[1].PooledScore.Value);
        Assert.NotEqual(original.PooledScore, report.PooledScore);
        var heldOut = report.FoldAssignments[0];
        Assert.True(double.IsNaN(report.Metrics[0].TrainingScores[heldOut].Value));
        for (var fold = 0; fold < split.Folds; fold++)
        {
            Assert.Equal(original.FoldModels[fold].Model.Slopes, report.FoldModels[fold].Model.Slopes);
            Assert.Equal(fold != heldOut, double.IsNaN(report.FoldScores[fold]));
        }

        var sequence = Splits.Repeat(split, 2);
        var repeated = FrameValidation.CrossValidateRepeated(weighted, plan, data, Outcome, sequence, s_options,
            Person, Token);
        var unweighted = FrameValidation.CrossValidateRepeated(scores, plan, data, Outcome, sequence, s_options,
            Person, Token);
        Assert.Equal(unweighted.Predictions, repeated.Predictions);
        Assert.Equal(report.PooledScore, repeated.Repetitions[0].PooledScore);
    }

    [Fact]
    public void ExplicitSplitsKeepSourceOrderAndPoolEachTestedRowOnce()
    {
        var data = Visits;
        var plan = Plan();
        RowSplit[] rows =
        [
            new(12, [6, 0, 8, 3], [11, 2]),
            new(12, [1, 7, 4, 10], [2, 9]),
        ];
        var scores = new ValidationScores(ValidationScore.BrierScore);
        var result = FrameValidation.CrossValidateRepeated(scores, plan, data, Outcome, Splits.FromRows(rows),
            s_options, cancellationToken: Token);
        var run = Assert.Single(result.Repetitions);
        Assert.Empty(run.FoldModels);
        Assert.Equal([11, 2, 2, 9], result.Predictions.Select(p => p.Row));
        Assert.Equal([0, 0, 2, 0, 0, 0, 0, 0, 0, 1, 0, 1], result.TestCounts);
        var manual = rows.SelectMany(split => plan.Fit(data.TakeRows(split.TrainingRows.ToArray()), Outcome,
                cancellationToken: Token).PredictProbabilities(data.TakeRows(split.TestRows.ToArray())))
            .ToArray();
        Assert.Equal(manual, result.Predictions.Select(p => p.Value));
        double[] pooled = [(manual[1] + manual[2]) / 2, manual[3], manual[0]];
        Assert.Equal(Metrics.BrierScore([s_labels[2], s_labels[9], s_labels[11]], pooled), run.PooledScore, 1e-14);
        Assert.Equal(3, run.Metrics[0].PooledScore.SampleCount);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void AFailedFitIdentifiesTheRepetitionAndSplit(int workers)
    {
        // Only the second draw holds out all four observed values together.
        var hours = Enumerable.Repeat(double.NaN, 8).Concat([1d, 2, 3, 4]).ToArray();
        ReadOnlyDataFrame data =
        [
            ReadOnlySeries.Create(hours, "hours"),
            ReadOnlySeries.Create([0d, 1, 0, 1, 0, 1, 0, 1, 0, 1, 0, 1], "outcome"),
        ];
        var plan = Features.Combine(Hours.ImputeMean()).Then(Classifiers.Logistic(1));
        var split = Splits.GroupKFold(3, [0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5]);
        var scores = new ValidationScores(ValidationScore.BrierScore);
        var options = s_options with { MaxDegreeOfParallelism = workers };
        var error = Assert.Throws<InvalidOperationException>(() => FrameValidation.CrossValidateRepeated(
            scores, plan, data, Outcome, Splits.Repeat(split, 2), options, cancellationToken: Token));
        Assert.Contains("repetition 1, split 1", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("training", error.Message, StringComparison.Ordinal);
        Assert.Contains("hours", error.InnerException!.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(7, 9)]
    [InlineData(9, 7)]
    public void AClassMissingFromTheWholeFrameIsReportedAtTheFirstTrainingFold(double present, double missing)
    {
        ReadOnlyDataFrame data =
        [
            ReadOnlySeries.Create([0d, 1, 2, 3], "hours"),
            ReadOnlySeries.Create([present, present, present, present], "outcome"),
        ];
        var plan = Features.Combine(Hours.ImputeMean()).Then(Classifiers.Logistic(1, new LabelRule(9, 7)));
        var progress = new ValidationProgress();
        var scores = new ValidationScores(ValidationScore.BrierScore) { Progress = progress };
        var split = Splits.FromAssignments([0, 0, 1, 1]);
        var single = Assert.Throws<ArgumentException>("split", () => FrameValidation.CrossValidate(
            scores, plan, data, Outcome, split, s_options, cancellationToken: Token));
        var repeated = Assert.Throws<ArgumentException>("split", () => FrameValidation.CrossValidateRepeated(
            scores, plan, data, Outcome, Splits.Repeat(split, 2), s_options, cancellationToken: Token));
        Assert.Contains("fold 0", single.Message, StringComparison.Ordinal);
        Assert.Contains($"class {missing}", single.Message, StringComparison.Ordinal);
        Assert.Contains("repetition 0, fold 0", repeated.Message, StringComparison.Ordinal);
        Assert.Contains($"class {missing}", repeated.Message, StringComparison.Ordinal);
        Assert.Equal(0, progress.Read().FoldCount);
    }

    [Fact]
    public void AnUnknownLabelIdentifiesTheFrameAndSourceRow()
    {
        ReadOnlyDataFrame data =
        [
            ReadOnlySeries.Create([0d, 1, 2, 3], "hours"),
            ReadOnlySeries.Create([7d, 9, 8, 9], "outcome"),
        ];
        var plan = Features.Combine(Hours.ImputeMean()).Then(Classifiers.Logistic(1, new LabelRule(9, 7)));
        var scores = new ValidationScores(ValidationScore.BrierScore);
        var split = Splits.FromAssignments([0, 0, 1, 1]);
        var single = Assert.Throws<ArgumentException>("data", () => FrameValidation.CrossValidate(
            scores, plan, data, Outcome, split, s_options, cancellationToken: Token));
        var repeated = Assert.Throws<ArgumentException>("data", () => FrameValidation.CrossValidateRepeated(
            scores, plan, data, Outcome, Splits.Repeat(split, 2), s_options, cancellationToken: Token));
        Assert.Contains("row 2", single.Message, StringComparison.Ordinal);
        Assert.Contains("row 2", repeated.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AClassWithZeroFittingWeightIsReportedBeforeTheFirstFit()
    {
        // Fold 0 can train on rows 2 and 3. Fold 1 has no effective example of label 9.
        // The missing hours would fail if the first encoder were fitted.
        ReadOnlyDataFrame data =
        [
            ReadOnlySeries.Create([double.NaN, double.NaN, double.NaN, double.NaN], "hours"),
            ReadOnlySeries.Create([7d, 9, 7, 9], "outcome"),
        ];
        var plan = Features.Combine(Hours.ImputeMean()).Then(Classifiers.Logistic(1, new LabelRule(9, 7)));
        var progress = new ValidationProgress();
        var requested = new ValidationScores(ValidationScore.BrierScore) { Progress = progress };
        var scores = requested.WithWeights([1, 0, 1, 1], WeightUse.FitAndScore);
        var split = Splits.FromAssignments([0, 0, 1, 1]);
        var single = Assert.Throws<ArgumentException>("weights", () => FrameValidation.CrossValidate(
            scores, plan, data, Outcome, split, s_options, cancellationToken: Token));
        Assert.Contains("fold 1", single.Message, StringComparison.Ordinal);
        Assert.Contains("class 9", single.Message, StringComparison.Ordinal);
        RowSplit[] rows = [new(4, [2, 3], [0, 1]), new(4, [0, 1], [2, 3])];
        var repeated = Assert.Throws<ArgumentException>("weights", () => FrameValidation.CrossValidateRepeated(
            scores, plan, data, Outcome, Splits.FromRows(rows), s_options, cancellationToken: Token));
        Assert.Contains("repetition 0, split 1", repeated.Message, StringComparison.Ordinal);
        Assert.Contains("class 9", repeated.Message, StringComparison.Ordinal);
        Assert.Equal(0, progress.Read().FoldCount);
    }

    [Fact]
    public void EveryRepetitionIsCheckedBeforeLearningAnyFeatures()
    {
        var sequence = Splits.Repeat(Splits.KFold(2), 2);
        var seed = s_options.Seed!.Value;
        var second = sequence.Draw(12, seed, 1);
        var labels = new double[12];
        foreach (var i in second[0].TestRows)
        {
            labels[i] = 1;
        }

        Assert.All(sequence.Draw(12, seed), fold =>
            Assert.Equal(2, fold.TrainingRows.Select(row => labels[row]).Distinct().Count()));
        ReadOnlyDataFrame data =
        [
            ReadOnlySeries.Create(Enumerable.Repeat(double.NaN, 12).ToArray(), "hours"),
            ReadOnlySeries.Create(labels, "outcome"),
        ];
        var plan = Features.Combine(Hours.ImputeMean()).Then(Classifiers.Logistic(1));
        var scores = new ValidationScores(ValidationScore.BrierScore);
        var error = Assert.Throws<ArgumentException>("split", () => FrameValidation.CrossValidateRepeated(scores,
            plan, data, Outcome, sequence, s_options, cancellationToken: Token));
        Assert.Contains("repetition 1", error.Message, StringComparison.Ordinal);
        Assert.Contains("fold 0", error.Message, StringComparison.Ordinal);
        Assert.Contains("class 1", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(WeightUse.FitOnly)]
    [InlineData(WeightUse.FitAndScore)]
    public void TheEncoderCannotFitWithWeights(WeightUse use)
    {
        var scores = new ValidationScores(ValidationScore.BrierScore).WithWeights(Enumerable.Repeat(1d, 12).ToArray(), use);
        var split = Splits.GroupKFold(3, s_people);
        Assert.Throws<NotSupportedException>(() => FrameValidation.CrossValidate(scores, Plan(), Visits, Outcome,
            split, cancellationToken: Token));
        Assert.Throws<NotSupportedException>(() => FrameValidation.CrossValidateRepeated(scores, Plan(), Visits,
            Outcome, Splits.Repeat(split, 2), cancellationToken: Token));
    }

    [Fact]
    public void ACustomScoreReceivesEncodedLabelsAndCanCancelBeforeTheNextFold()
    {
        var plan = Plan(rule: new LabelRule(0, 1));
        var split = Splits.GroupKFold(3, s_people);
        var options = s_options with { MaxDegreeOfParallelism = 1 };
        var encoded = s_labels.Select(label => 1 - label).ToArray();
        var measure = new ValidationScore("Brier", Metrics.BrierScore, BestScore.Smallest);
        var report = FrameValidation.CrossValidate(new ValidationScores(measure), plan, Visits, Outcome, split,
            options, Person, Token);
        Assert.Equal(Metrics.BrierScore(encoded, report.Predictions.ToArray()), report.PooledScore);

        using var source = new CancellationTokenSource();
        var calls = 0;
        var cancel = new ValidationScore("Cancel", (actual, predicted) =>
        {
            calls++;
            source.Cancel();
            return Metrics.BrierScore(actual, predicted);
        }, BestScore.Smallest);
        var canceled = Assert.Throws<OperationCanceledException>(() => FrameValidation.CrossValidate(
            new ValidationScores(cancel), plan, Visits, Outcome, split, options, Person, source.Token));
        Assert.Equal(source.Token, canceled.CancellationToken);
        Assert.Equal(1, calls);
    }

    [Fact]
    public void MismatchedScoresInvalidRolesAndCancellationFailBeforeFitting()
    {
        var plan = Plan();
        var split = Splits.GroupKFold(3, s_people);
        var wrong = new ValidationScores(ValidationScore.Accuracy(new LabelRule(0, 1)));
        Assert.Throws<ArgumentException>("scores", () => FrameValidation.CrossValidate(wrong, plan, Visits, Outcome,
            split, cancellationToken: Token));
        var scores = new ValidationScores(ValidationScore.LogLoss);
        var shortWeights = scores.WithWeights([1, 2], WeightUse.ScoreOnly);
        Assert.Throws<ArgumentException>(() => FrameValidation.CrossValidateRepeated(shortWeights, plan, Visits,
            Outcome, Splits.Repeat(split, 1), cancellationToken: Token));
        Assert.Throws<ArgumentException>(() => FrameValidation.CrossValidate(scores, plan, Visits, Hours, split,
            cancellationToken: Token));
        Assert.Throws<ArgumentException>(() => FrameValidation.CrossValidate(scores, plan, Visits, Outcome, split,
            splitKey: Site, cancellationToken: Token));
        using var source = new CancellationTokenSource();
        source.Cancel();
        var canceled = Assert.Throws<OperationCanceledException>(() => FrameValidation.CrossValidateRepeated(
            scores, plan, Visits, Outcome, Splits.Repeat(split, 1), cancellationToken: source.Token));
        Assert.Equal(source.Token, canceled.CancellationToken);
    }
}
