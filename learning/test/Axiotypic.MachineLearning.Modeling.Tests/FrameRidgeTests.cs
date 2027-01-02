// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.DataFrames;

namespace Axiotypic.MachineLearning.Modeling;

public sealed class FrameRidgeTests
{
    private static readonly ColumnRef<double> Hours = Col.Named<double>("hours");
    private static readonly ColumnRef<double> Score = Col.Named<double>("score");
    private static readonly ColumnRef<string> Site = Col.Named<string>("site");
    private static readonly ColumnRef<string> Id = Col.Named<string>("id");

    private static FrameRidgePlan Numeric => Features.Combine(Hours.ImputeMean().Standardize())
        .Then(Regressors.Ridge(1));

    private static FrameRidgePlan Attendance(string[]? levels = null) => Features.Combine(
        Hours.ImputeMean().Standardize(),
        Site.Trim().Treatment("A", levels)).Then(Regressors.Ridge(1));

    private static ReadOnlyDataFrame Visits(double[] hours, double[] scores) =>
        [ReadOnlySeries.Create(hours, "hours"), ReadOnlySeries.Create(scores, "score")];

    private static ReadOnlyDataFrame Fixture =>
    [
        ReadOnlySeries.Create([0d, 2, 0, 2, double.NaN], "hours"),
        ReadOnlySeries.Create([" A ", " B ", "B", "A", "A"], "site"),
        ReadOnlySeries.Create([5d, 8, 6, 7, 6], "score"),
        ReadOnlySeries.Create(["001", "002", "003", "004", "005"], "id"),
    ];

    [Fact]
    public void Case005HasPredictionSixAndAQuarter()
    {
        var plan = Attendance(["A", "B"]);
        var visits = Fixture;
        var split = Splits.FromAssignments([-1, -1, -1, -1, 0]);
        var report = FrameValidation.CrossValidateWithModels(plan, visits, Score, split,
            Metrics.RootMeanSquaredError, splitKey: Id, cancellationToken: TestContext.Current.CancellationToken);
        var fitted = Assert.Single(report.FoldModels);
        Assert.Equal(6.25, fitted.Model.Intercept, 1e-12);
        Assert.Equal(0.8, fitted.Model.Slopes[0], 1e-12);
        Assert.Equal(0.5, fitted.Model.Slopes[1], 1e-12);
        Assert.Equal("site[B]", fitted.Encoder.Schema.Columns[1].DisplayName);
        Assert.Equal(6.25, report.Predictions[4], 1e-12);
        Assert.All(report.Predictions.Take(4), value => Assert.True(double.IsNaN(value)));
        Assert.Equal(0.25, report.PooledScore, 1e-12);
        Assert.Equal(report.PooledScore, Assert.Single(report.FoldScores));

        var direct = plan.Fit(visits.SliceRows(0, 4), Score, splitKey: Id,
            cancellationToken: TestContext.Current.CancellationToken);
        var expected = fitted.Predict(visits);
        var reordered = visits.SelectColumns(Site, Hours);
        Assert.Equal(expected, direct.Predict(reordered));
        var buffer = new double[5];
        direct.PredictInto(reordered, buffer);
        Assert.Equal(expected, buffer);
        Assert.Throws<ArgumentException>(() => direct.PredictInto(reordered, new double[4]));
        var error = Assert.Throws<ArgumentException>(() => direct.Predict(visits.SelectColumns(Site)));
        Assert.Contains("hours", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void HeldOutExtremesDoNotAffectTheFillScaleOrCoefficients()
    {
        var split = Splits.FromAssignments([-1, -1, 0]);
        FittedFrameRidge Fit(double extreme) => Assert.Single(FrameValidation.CrossValidateWithModels(
            Numeric, Visits([0, 2, extreme], [5, 7, extreme]), Score, split, Metrics.MeanAbsoluteError,
            cancellationToken: TestContext.Current.CancellationToken).FoldModels);

        var positive = Fit(1000);
        var negative = Fit(-1000);
        foreach (var fitted in new[] { positive, negative })
        {
            var branch = Assert.IsType<FittedNumericFeature>(Assert.Single(fitted.Encoder.Features));
            Assert.Equal(1, branch.FillValue);
            Assert.NotNull(branch.Standardizer);
            Assert.Equal(1, branch.Standardizer.Means[0]);
            Assert.Equal(1, branch.Standardizer.Scales[0]);
        }

        Assert.Equal(positive.Model.Intercept, negative.Model.Intercept);
        Assert.Equal(positive.Model.Slopes[0], negative.Model.Slopes[0]);
    }

    [Fact]
    public void MissingPredictionDoesNotDependOnOtherRowsOrMutableTrainingArrays()
    {
        double[] x = [0, 2, 0, 2];
        double[] y = [5, 8, 6, 7];
        string[] names = ["A", "B", "B", "A"];
        ReadOnlyDataFrame train =
        [
            Series.Create(x, "hours"), Series.Create(y, "score"), Series.Create(names, "site"),
        ];
        var fitted = Attendance().Fit(train, Score, cancellationToken: TestContext.Current.CancellationToken);
        Array.Fill(x, 1000);
        Array.Fill(y, -1);
        Array.Fill(names, "C");

        double Predict(params double[] values)
        {
            ReadOnlyDataFrame data =
            [
                ReadOnlySeries.Create(values, "hours"),
                ReadOnlySeries.Create(Enumerable.Repeat(" A ", values.Length).ToArray(), "site"),
            ];
            return fitted.Predict(data)[0];
        }

        var expected = Predict(1);
        Assert.Equal(6.25, expected, 1e-12);
        Assert.Equal(expected, Predict(double.NaN));
        Assert.Equal(expected, Predict(double.NaN, 1000));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void LearnedLevelsCannotSeeAHeldOutSiteAndOneFailedFoldFailsTheRun(int workers)
    {
        ReadOnlyDataFrame visits =
        [
            ReadOnlySeries.Create(["A", "B", " B ", "A", " C "], "site"),
            ReadOnlySeries.Create([0d, 2, 0, 2, 1], "hours"),
            ReadOnlySeries.Create([5d, 8, 6, 7, 6], "score"),
        ];
        var split = Splits.FromAssignments([0, 0, -1, -1, 1]);
        var options = new FitOptions { MaxDegreeOfParallelism = workers };
        var error = Assert.Throws<InvalidOperationException>(() => FrameValidation.CrossValidate(
            Attendance(), visits, Score, split, Metrics.MeanAbsoluteError, options,
            cancellationToken: TestContext.Current.CancellationToken));
        Assert.Contains("Fold 1", error.Message, StringComparison.Ordinal);
        Assert.Contains("predicting", error.Message, StringComparison.Ordinal);
        Assert.Contains("site", error.Message, StringComparison.Ordinal);
        Assert.Contains("row 4", error.Message, StringComparison.Ordinal);
        Assert.IsType<ArgumentException>(error.InnerException);

        var report = FrameValidation.CrossValidateWithModels(Attendance(["A", "B", "C"]), visits, Score,
            split, Metrics.MeanAbsoluteError, options, cancellationToken: TestContext.Current.CancellationToken);
        var last = report.FoldModels[1];
        Assert.Equal("site[C]", last.Encoder.Schema.Columns[2].DisplayName);
        Assert.Equal(0, last.Model.Slopes[2]);
        Assert.Equal(6.25, report.Predictions[4], 1e-12);
    }

    [Fact]
    public void TheSameSeedGivesTheTensorAssignmentsAndManualFoldPredictionsWithEitherWorkerLimit()
    {
        double[] x = [0, 1, 2, 1, 100, 7, 9, 2, 3, 4, 7];
        double[] y = [4, 5, 6, 7, 6, 7, 8, 4, 5, 8, 7];
        var frame = Visits(x, y);
        var split = Splits.KFold(4);
        var options = new FitOptions { Seed = 351 };
        var token = TestContext.Current.CancellationToken;
        var tensor = Validation.CrossValidate(Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(1)),
            Tensor.Create(x, [x.Length, 1]), y, split, Metrics.MeanAbsoluteError, options, cancellationToken: token);
        var manual = new double[x.Length];
        var rows = Enumerable.Range(0, x.Length).ToArray();
        for (var fold = 0; fold < split.Folds; fold++)
        {
            var train = rows.Where(i => tensor.FoldAssignments[i] != fold).ToArray();
            var test = rows.Where(i => tensor.FoldAssignments[i] == fold).ToArray();
            var model = Numeric.Fit(frame.TakeRows(train), Score, cancellationToken: token);
            var predictions = model.Predict(frame.TakeRows(test));
            for (var i = 0; i < test.Length; i++)
            {
                manual[test[i]] = predictions[i];
            }
        }

        foreach (var workers in new[] { 1, 3 })
        {
            var result = FrameValidation.CrossValidate(Numeric, frame, Score, split, Metrics.MeanAbsoluteError,
                options with { MaxDegreeOfParallelism = workers }, cancellationToken: token);
            Assert.Equal(tensor.Seed, result.Seed);
            Assert.Equal(tensor.FoldAssignments, result.FoldAssignments);
            Assert.Equal(tensor.Predictions, result.Predictions);
            Assert.Equal(manual, result.Predictions);
            Assert.Equal(tensor.FoldScores, result.FoldScores);
            Assert.Equal(Metrics.MeanAbsoluteError(y, manual), result.PooledScore);
        }
    }

    [Fact]
    public void ReapplyingAssignmentsByIdKeepsPredictionsAlignedAfterShuffling()
    {
        var source = Fixture;
        var assignments = new Dictionary<string, int>
        {
            ["001"] = 0,
            ["002"] = 1,
            ["003"] = 1,
            ["004"] = 0,
            ["005"] = 2,
        };
        var plan = Attendance(["A", "B"]);
        Dictionary<string, double> ById(ReadOnlyDataFrame frame)
        {
            var ids = frame.Column(Id).AsReadOnlySpan().ToArray();
            var split = Splits.FromAssignments(Array.ConvertAll(ids, id => assignments[id]));
            var result = FrameValidation.CrossValidate(plan, frame, Score, split, Metrics.RootMeanSquaredError,
                splitKey: Id, cancellationToken: TestContext.Current.CancellationToken);
            return ids.Zip(result.Predictions).ToDictionary(pair => pair.First, pair => pair.Second);
        }

        var original = ById(source);
        var shuffled = ById(source.TakeRows([2, 4, 0, 3, 1]));
        foreach (var (id, prediction) in original)
        {
            Assert.Equal(prediction, shuffled[id], 1e-12);
        }
    }

    [Fact]
    public void VisitsOfOneParticipantStayTogether()
    {
        string[] participants = ["P1", "P2", "P2", "P1", "P1"];
        var data = Fixture.WithColumn(ReadOnlySeries.Create(participants, "participant"));
        var split = Splits.GroupKFold(2, participants);
        var result = FrameValidation.CrossValidate(Numeric, data, Score, split, Metrics.RootMeanSquaredError,
            splitKey: Col.Named<string>("participant"), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(result.FoldAssignments[0], result.FoldAssignments[3]);
        Assert.Equal(result.FoldAssignments[0], result.FoldAssignments[4]);
        Assert.Equal(result.FoldAssignments[1], result.FoldAssignments[2]);
        Assert.NotEqual(result.FoldAssignments[0], result.FoldAssignments[1]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void ForwardFitsOnlyUseTheNamedHistoryAndLeaveAnyGapAlone(int gap)
    {
        var visits = Visits([0, 2, 1000, 3, 4], [1, 2, 3, 4, 5]);
        var sequence = Splits.FromRows([new RowSplit(5, [0, 1], [2 + gap]), new RowSplit(5, [0, 1, 2], [3 + gap])]);
        var scores = new ValidationScores(ValidationScore.RootMeanSquaredError, ValidationScore.MeanAbsoluteError)
        {
            KeepModels = true,
            IncludeTrainingScores = true,
            IncludeTimings = true,
            Progress = new ValidationProgress(),
        };
        var result = FrameValidation.CrossValidateRepeated(Numeric, visits, Score, sequence, scores,
            new FitOptions { MaxDegreeOfParallelism = 2 }, cancellationToken: TestContext.Current.CancellationToken);
        var run = Assert.Single(result.Repetitions);
        Assert.Equal([2 + gap, 3 + gap], result.Predictions.Select(p => p.Row));
        Assert.Equal(2, run.Timings.Count);
        Assert.Equal(2, run.Metrics[1].TrainingScores.Count);
        Assert.Equal(2, scores.Progress.Read().CompletedFolds);
        var first = Assert.IsType<FittedNumericFeature>(run.FoldModels[0].Encoder.Features[0]);
        var second = Assert.IsType<FittedNumericFeature>(run.FoldModels[1].Encoder.Features[0]);
        Assert.Equal(1, first.FillValue);
        Assert.Equal(334, second.FillValue);
        for (var i = 0; i < 2; i++)
        {
            var training = visits.TakeRows(run.Splits[i].TrainingRows.ToArray());
            var fitted = Numeric.Fit(training, Score, cancellationToken: TestContext.Current.CancellationToken);
            var row = visits.SliceRows(result.Predictions[i].Row, 1);
            Assert.Equal(fitted.Predict(row)[0], result.Predictions[i].Value);
            var expected = Metrics.MeanAbsoluteError(training.Column(Score).AsReadOnlySpan(), fitted.Predict(training));
            Assert.Equal(expected, run.Metrics[1].TrainingScores[i].Value);
        }
    }

    [Fact]
    public void RepetitionsMatchTheTensorSplitsIncludingSeedsAndSourcePositions()
    {
        double[] x = [1, 5, 3, 9, 4, 2];
        double[] y = [8, 3, 7, 5, 2, 9];
        var split = Splits.Repeat(Splits.KFold(3), 2);
        var options = new FitOptions { Seed = 1729, MaxDegreeOfParallelism = 2 };
        var token = TestContext.Current.CancellationToken;
        var reference = Validation.CrossValidateRepeated(
            Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(1)),
            Tensor.Create(x, [6, 1]), y, split, options: options, cancellationToken: token);
        var result = FrameValidation.CrossValidateRepeated(Numeric, Visits(x, y), Score, split,
            options: options, cancellationToken: token);
        Assert.Equal(reference.Repetitions.Select(r => r.Seed), result.Repetitions.Select(r => r.Seed));
        Assert.Equal(reference.Predictions, result.Predictions);
        Assert.Equal(reference.MeanPooledScore, result.MeanPooledScore);
        Assert.All(result.Repetitions, repetition => Assert.Empty(repetition.FoldModels));
    }

    [Fact]
    public void OneRepetitionNamesTheScoresOfAnOrdinaryRunAndKeepsTheSameModels()
    {
        // The package guide has this example in both languages.
        var split = Splits.FromAssignments([-1, -1, -1, -1, 0]);
        var token = TestContext.Current.CancellationToken;
        var plain = FrameValidation.CrossValidate(Attendance(), Fixture, Score, split, Metrics.RootMeanSquaredError,
            cancellationToken: token);
        var kept = FrameValidation.CrossValidateWithModels(Attendance(), Fixture, Score, split,
            Metrics.RootMeanSquaredError, cancellationToken: token);
        var measures = new ValidationScores(ValidationScore.RootMeanSquaredError, ValidationScore.MeanAbsoluteError)
        {
            KeepModels = true,
        };
        var run = Assert.Single(FrameValidation.CrossValidateRepeated(Attendance(), Fixture, Score,
            Splits.Repeat(split, 1), measures, cancellationToken: token).Repetitions);

        Assert.Empty(plain.Metrics);
        Assert.Equal(plain.FoldAssignments, kept.FoldAssignments);
        Assert.Equal(plain.Predictions, kept.Predictions);
        Assert.Equal(plain.FoldScores, kept.FoldScores);
        Assert.Equal(plain.PooledScore, kept.PooledScore);
        Assert.Equal([4], run.Splits[0].TestRows);
        Assert.Equal(plain.PooledScore, run.PooledScore);
        Assert.Equal(0.25, run.Metrics[1].PooledScore.Value, 1e-12);
        var model = kept.FoldModels[kept.FoldAssignments[4]];
        Assert.Equal(plain.Predictions[4], model.Predict(Fixture)[4]);
        Assert.Equal(6.25, model.Model.Intercept, 1e-12);
        Assert.Equal(model.Model.Intercept, run.FoldModels[0].Model.Intercept);
    }

    [Fact]
    public void OneRepetitionHasTheShuffledFoldsOfAnOrdinaryRunWithTheSameSeed()
    {
        var token = TestContext.Current.CancellationToken;
        var split = Splits.KFold(3);
        for (var seed = 1UL; seed <= 5; seed++)
        {
            var report = FrameValidation.CrossValidate(Attendance(["A", "B"]), Fixture, Score, split,
                Metrics.RootMeanSquaredError, new FitOptions { Seed = seed }, cancellationToken: token);
            var run = Assert.Single(FrameValidation.CrossValidateRepeated(Attendance(["A", "B"]), Fixture, Score,
                Splits.Repeat(split, 1), options: new FitOptions { Seed = report.Seed },
                cancellationToken: token).Repetitions);

            for (var fold = 0; fold < 3; fold++)
            {
                Assert.Equal(Enumerable.Range(0, 5).Where(row => report.FoldAssignments[row] == fold),
                    run.Splits[fold].TestRows);
            }

            Assert.Equal(report.PooledScore, run.PooledScore);
        }
    }

    [Fact]
    public void InvalidRolesAndNonfiniteTargetsFailBeforeSplittingEvenForOmittedRows()
    {
        var token = TestContext.Current.CancellationToken;
        Assert.Throws<ArgumentException>(() => Numeric.Fit(Fixture, Hours, cancellationToken: token));
        Assert.Throws<ArgumentException>(() => Numeric.Fit(Fixture, Score, splitKey: Score, cancellationToken: token));
        var split = Splits.KFold(2);
        Assert.Throws<ArgumentException>(() => FrameValidation.CrossValidate(Numeric, Fixture, Score,
            split, Metrics.MeanAbsoluteError, splitKey: Hours, cancellationToken: token));
        var sequence = Splits.FromRows([new RowSplit(3, [0], [2])]);
        foreach (var bad in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            var data = Visits([0, 1, 2], [0, bad, 2]);
            var error = Assert.Throws<ArgumentException>(() => FrameValidation.CrossValidateRepeated(
                Numeric, data, Score, sequence, cancellationToken: token));
            Assert.Contains("score", error.Message, StringComparison.Ordinal);
            Assert.Contains("row 1", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TrainingFailuresIdentifyTheFoldAndOriginalRow()
    {
        var data = Visits([1, 2, 3, double.PositiveInfinity], [4, 3, 2, 1]);
        var split = Splits.FromRows([new RowSplit(4, [3, 1], [0])]);
        var error = Assert.Throws<InvalidOperationException>(() => FrameValidation.CrossValidateRepeated(
            Numeric, data, Score, split, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Contains("Fold 0", error.Message, StringComparison.Ordinal);
        Assert.Contains("training", error.Message, StringComparison.Ordinal);
        Assert.Contains("hours", error.Message, StringComparison.Ordinal);
        Assert.Contains("row 3", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void WeightRequestsAreRejectedAndCancellationReachesTheCaller()
    {
        var sequence = Splits.Repeat(Splits.KFold(2), 1);
        foreach (var use in Enum.GetValues<WeightUse>())
        {
            var scores = new ValidationScores(ValidationScore.MeanAbsoluteError).WithWeights([1, 2, 1, 2, 1], use);
            Assert.Throws<NotSupportedException>(() => FrameValidation.CrossValidateRepeated(
                Numeric, Fixture, Score, sequence, scores, cancellationToken: TestContext.Current.CancellationToken));
        }

        using var source = new CancellationTokenSource();
        source.Cancel();
        Assert.Throws<OperationCanceledException>(() => Numeric.Fit(Fixture, Score, cancellationToken: source.Token));
        Assert.Throws<OperationCanceledException>(() => FrameValidation.CrossValidate(
            Numeric, Fixture, Score, Splits.KFold(2), Metrics.RootMeanSquaredError, cancellationToken: source.Token));
        Assert.Throws<OperationCanceledException>(() => FrameValidation.CrossValidateRepeated(
            Numeric, Fixture, Score, sequence, cancellationToken: source.Token));
    }

    [Fact]
    public void ValidationReadsTheSourceColumnListOnceAcrossAllFolds()
    {
        var data = new CountingFrame(Fixture);
        var result = FrameValidation.CrossValidate(Attendance(), data, Score, Splits.KFold(5),
            Metrics.RootMeanSquaredError, splitKey: Id, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(data.Count, data.Reads);
        Assert.Equal(6.25, result.Predictions[4], 1e-12);
    }

    [Fact]
    public void PredictionChecksShapeBeforeReadingValues()
    {
        var fitted = Numeric.Fit(Fixture, Score, cancellationToken: TestContext.Current.CancellationToken);
        var invalid = Visits([1, double.PositiveInfinity], [0, 0]);
        double[] output = [77];
        Assert.Throws<ArgumentException>("destination", () => fitted.PredictInto(invalid, output));
        Assert.Equal(77, output[0]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void PredictionCannotOverwriteTheInputColumn(int offset)
    {
        var fitted = Numeric.Fit(Fixture, Score, cancellationToken: TestContext.Current.CancellationToken);
        double[] shared = [1, 2, 3, 4];
        ReadOnlyDataFrame data = [ReadOnlySeries.Create<double>(shared.AsMemory(0, 3), "hours")];
        Assert.Throws<ArgumentException>("destination", () => fitted.PredictInto(data, shared.AsSpan(offset, 3)));
        Assert.Equal([1d, 2, 3, 4], shared);
    }

    [Fact]
    public void AFailedPredictionLeavesTheWholeBufferUntouched()
    {
        var plan = Features.Combine(Hours.ImputeMean()).Then(Regressors.Ridge(1));
        var fitted = plan.Fit(Visits([-1, 1], [-3, 3]), Score, cancellationToken: TestContext.Current.CancellationToken);
        // The slope is 2. The first prediction fits but twice the largest finite double does not.
        double[] output = [7, 8];
        var query = Visits([1, double.MaxValue], [0, 0]);
        Assert.Throws<OverflowException>(() => fitted.PredictInto(query, output));
        Assert.Equal([7d, 8], output);
    }

    [Fact]
    public void PredictionOverflowIdentifiesTheOriginalTestRow()
    {
        var plan = Features.Combine(Hours.ImputeMean()).Then(Regressors.Ridge(1));
        var data = Visits([1, -1, double.MaxValue, 0], [3, -3, 0, 0]);
        var split = Splits.FromRows([new RowSplit(4, [1, 0], [3, 2])]);
        var error = Assert.Throws<InvalidOperationException>(() => FrameValidation.CrossValidateRepeated(
            plan, data, Score, split, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Contains("Fold 0", error.Message, StringComparison.Ordinal);
        Assert.Contains("row 2", error.Message, StringComparison.Ordinal);
        Assert.IsType<OverflowException>(error.InnerException);
    }

    [Fact]
    public void EmptyPredictionStillChecksTheSchema()
    {
        var fitted = Attendance().Fit(Fixture, Score, cancellationToken: TestContext.Current.CancellationToken);
        var empty = Fixture.SliceRows(0, 0);
        Assert.Empty(fitted.Predict(empty));
        fitted.PredictInto(empty, []);
        Assert.Throws<ArgumentException>(() => fitted.Predict(empty.SelectColumns(Hours)));
        Assert.Throws<ArgumentException>(() => fitted.PredictInto(empty, new double[1]));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Attendance().Fit(empty, Score, cancellationToken: TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("training")]
    [InlineData("test")]
    [InlineData("split")]
    public void InspectingAnExplicitSplitCannotChangeWhichRowsAreHeldOut(string list)
    {
        var sequence = Splits.FromRows([new RowSplit(3, [0, 1], [2])]);
        var rows = sequence.Draw(3, 0);
        switch (list)
        {
            case "training":
                TryReplaceFirst(rows[0].TrainingRows, 2);
                break;
            case "test":
                TryReplaceFirst(rows[0].TestRows, 0);
                break;
            case "split":
                TryReplaceFirst(rows, new RowSplit(3, [0, 2], [1]));
                break;
        }

        var scores = new ValidationScores(ValidationScore.RootMeanSquaredError) { KeepModels = true };
        var result = FrameValidation.CrossValidateRepeated(Numeric, Visits([0, 2, 1000], [5, 7, 6]), Score,
            sequence, scores, cancellationToken: TestContext.Current.CancellationToken);
        var fitted = Assert.Single(Assert.Single(result.Repetitions).FoldModels);
        Assert.Equal(1, Assert.IsType<FittedNumericFeature>(fitted.Encoder.Features[0]).FillValue);
        Assert.Equal(2, Assert.Single(result.Predictions).Row);

        static void TryReplaceFirst<T>(IReadOnlyList<T> items, T replacement)
        {
            try
            {
                if (items is System.Collections.ICollection { SyncRoot: T[] storage })
                {
                    storage[0] = replacement;
                }
            }
            catch (NotSupportedException)
            {
                // An immutable list can decline to expose a synchronization object.
            }
        }
    }

    private sealed class CountingFrame(IReadOnlyDataFrame data) : IReadOnlyDataFrame
    {
        public int Reads { get; private set; }
        public string? Name => data.Name;
        public int Count => data.Count;

        public IReadOnlySeries this[int index]
        {
            get
            {
                Reads++;
                return data[index];
            }
        }

        public IReadOnlySeries? this[string name] => data[name];
        public IEnumerable<IReadOnlySeries> GetReadOnlySeriesEnumerable() => data.GetReadOnlySeriesEnumerable();
    }
}
