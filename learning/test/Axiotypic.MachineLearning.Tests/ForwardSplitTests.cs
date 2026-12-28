// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

public sealed class ForwardSplitTests
{
    private static readonly FitOptions s_options = new() { Seed = 42, MaxDegreeOfParallelism = 3 };
    private static Tensor<double> Column(double[] x) => Tensor.Create(x, [x.Length, 1]);
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AGapSeparatesTrainingFromEachCompleteTest(bool growing)
    {
        var times = Enumerable.Range(0, 10).ToArray();
        var plan = Splits.Forward(times, initialTrainingSize: 4, testSize: 2, step: 2, gap: 1, growing: growing);
        var rows = plan.Draw(10, 42);
        Assert.Equal(1, plan.Repetitions);
        Assert.Equal(2, rows.Count);
        Assert.Equal([0, 1, 2, 3], rows[0].TrainingRows);
        Assert.Equal([5, 6], rows[0].TestRows);
        Assert.Equal(new ForwardWindow<int>(0, 3, 5, 6), plan.Window(0));
        int[] training = growing ? [0, 1, 2, 3, 4, 5] : [2, 3, 4, 5];
        Assert.Equal(training, rows[1].TrainingRows);
        Assert.Equal([7, 8], rows[1].TestRows);
        Assert.Equal(new ForwardWindow<int>(growing ? 0 : 2, 5, 7, 8), plan.Window(1));
    }

    [Fact]
    public void EqualTimesStayTogetherAndOverlappingTestsKeepBothPredictions()
    {
        var first = new DateOnly(2026, 1, 1);
        int[] days = [0, 0, 2, 3, 3, 5, 9, 9, 10];
        var times = Array.ConvertAll(days, first.AddDays);
        var plan = Splits.Forward(times, 2, 2, 1, gap: 1);
        Array.Clear(times);
        double[] y = [1, 2, 3, 6, 8, 9, 1, 3, 4];
        var report = Validation.CrossValidateRepeated(Regressors.Mean(), Column(y), y, plan,
            options: s_options, cancellationToken: Token);
        var rows = Assert.Single(report.Repetitions).Splits;
        Assert.Equal([0, 1, 2], rows[0].TrainingRows);
        Assert.Equal([5, 6, 7], rows[0].TestRows);
        Assert.Equal([0, 1, 2, 3, 4], rows[1].TrainingRows);
        Assert.Equal([6, 7, 8], rows[1].TestRows);
        Assert.Equal(new ForwardWindow<DateOnly>(first, first.AddDays(3), first.AddDays(9), first.AddDays(10)),
            plan.Window(1));
        Assert.Equal([0, 0, 0, 0, 0, 1, 2, 2, 1], report.TestCounts);
        // The first three targets average 2. The first five average 4.
        Assert.Equal([new TestPrediction(0, 0, 5, 2), new TestPrediction(0, 0, 6, 2), new TestPrediction(0, 0, 7, 2),
            new TestPrediction(0, 1, 6, 4), new TestPrediction(0, 1, 7, 4), new TestPrediction(0, 1, 8, 4)],
            report.Predictions);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(7)]
    public void NeitherTheGapNorLaterRowsAffectTheFirstFitOrPredictions(int changed)
    {
        var plan = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(3));
        var split = Splits.Forward(Enumerable.Range(0, 10).ToArray(), 4, 2, 2, gap: 1);
        var scores = new ValidationScores(ValidationScore.MeanAbsoluteError) { KeepModels = true };
        double[] x = [1, 3, 5, 2, 4, 6, 3, 4, 7, 8];
        double[] y = [2, 4, 3, 1, 7, 9, 3, 1, 5, 6];
        var expected = plan.Fit(Column(x[..4]), y[..4], s_options, Token);
        x[changed] = 10000;
        y[changed] = -50000;
        var result = Validation.CrossValidateRepeated(plan, Column(x), y, split, scores, s_options, Token);
        var model = result.Repetitions[0].FoldModels[0];
        Assert.Equal(expected.Standardizer.Means, model.Standardizer.Means);
        Assert.Equal(expected.Model.Intercept, model.Model.Intercept);
        Assert.Equal(expected.Predict(Column(x[5..7])), result.Predictions.Take(2).Select(p => p.Value));
    }

    [Fact]
    public void NestedSelectionMatchesFitsOnOnlyTheHistoryBeforeEachGap()
    {
        var times = Enumerable.Range(0, 12).ToArray();
        var x = Array.ConvertAll(times, i => (double)i);
        double[] y = [1, 4, 2, 1, 3, 5, 2, 3, 6, 1, 3, 7];
        RidgeRegressor[] plans = [Regressors.Ridge(1), Regressors.Ridge(50)];
        var scores = new ValidationScores(ValidationScore.MeanAbsoluteError);
        var outer = Splits.Forward(times, 5, 2, 2, gap: 1, growing: false);
        var result = Validation.EvaluateSelectionRepeated(plans, Column(x), y, outer, rows =>
        {
            var inner = Splits.Forward(rows.Select(row => times[row]).ToArray(), 2, 1, 1, gap: 1);
            var gap = outer.Window(rows[0] / 2).TrainingEnd + 1;
            foreach (var split in inner.Draw(rows.Count, 42))
            {
                Assert.All(split.TrainingRows.Concat(split.TestRows), i => Assert.True(times[rows[i]] < gap));
            }

            return inner;
        }, scores, s_options, Token);
        Assert.Equal(3, result.Selections.Count);
        for (var i = 0; i < 3; i++)
        {
            var start = 2 * i;
            var choice = result.Selections[i];
            var errors = new double[plans.Length];
            for (var j = 0; j < plans.Length; j++)
            {
                // Within each five-point history, train on two then three points. Skip one and predict one.
                for (var test = start + 3; test <= start + 4; test++)
                {
                    var range = start..(test - 1);
                    var model = plans[j].Fit(Column(x[range]), y[range], s_options, Token);
                    var prediction = model.Predict(Column([x[test]]))[0];
                    errors[j] += Math.Abs(prediction - y[test]) / 2;
                }

                Assert.Equal(errors[j], choice.Scores[j].ComparedValue, 12);
            }

            var best = errors[0] <= errors[1] ? 0 : 1;
            Assert.Equal(best, choice.BestIndex);
            var history = start..(start + 5);
            var refit = plans[best].Fit(Column(x[history]), y[history], s_options, Token);
            var expected = refit.Predict(Column(x[(start + 6)..(start + 8)]));
            var actual = result.Outer.Predictions.Where(p => p.Split == i).ToArray();
            Assert.Equal([start + 6, start + 7], actual.Select(p => p.Row));
            Assert.Equal(expected, actual.Select(p => p.Value));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void InspectingTheInnerHistoryCannotReplaceATrainingRowWithAFutureRow(bool forward)
    {
        double[] y = [1, 2, 3, 4, 5];
        MeanRegressor[] plans = [Regressors.Mean()];
        if (forward)
        {
            var outer = Splits.Forward<int>([0, 1, 2, 3, 4], 3, 1, 1, gap: 1);
            var result = Validation.EvaluateSelectionRepeated(plans, Column(y), y, outer, rows =>
            {
                Inspect(rows);
                return Splits.Forward(rows, 1, 1, 1, gap: 1);
            }, options: s_options, cancellationToken: Token);
            Assert.Equal(new TestPrediction(0, 0, 4, 2), Assert.Single(result.Outer.Predictions));
        }
        else
        {
            var outer = Splits.FromAssignments([-1, -1, -1, 0, 0]);
            var result = Validation.EvaluateSelection(plans, Column(y), y, outer, rows =>
            {
                Inspect(rows);
                return Splits.KFold(3);
            }, Metrics.RootMeanSquaredError, BestScore.Smallest, options: s_options, cancellationToken: Token);
            Assert.Equal(2, result.Outer.Predictions[4]);
        }

        static void Inspect(IReadOnlyList<int> rows)
        {
            try
            {
                if (rows is System.Collections.ICollection { SyncRoot: int[] storage })
                {
                    storage[0] = 4;
                }
            }
            catch (NotSupportedException)
            {
                // An immutable list need not expose a synchronization object.
            }

            Assert.Equal([0, 1, 2], rows);
        }
    }

    [Fact]
    public void AnImpossibleInnerWindowCannotBorrowTimeFromTheOuterGap()
    {
        int[] times = [0, 1, 2, 3, 4];
        double[] y = [1, 2, 3, 4, 5];
        var outer = Splits.Forward(times, 3, 1, 1, gap: 1);
        MeanRegressor[] plans = [Regressors.Mean()];
        var error = Assert.Throws<InvalidOperationException>(() => Validation.EvaluateSelectionRepeated(plans,
            Column(y), y, outer, rows => Splits.Forward(rows, 2, 1, 1, gap: 1),
            options: s_options, cancellationToken: Token));
        Assert.Contains("outer repetition 0, split 0", error.Message, StringComparison.Ordinal);
        Assert.Equal("times", Assert.IsType<ArgumentException>(error.InnerException).ParamName);
    }

    [Fact]
    public void InvalidTimesSizesAndIndicesFailBeforeFitting()
    {
        int[] times = [1, 2, 3];
        Assert.Throws<ArgumentNullException>("times", () => Splits.Forward<int>(null!, 1, 1, 1));
        Assert.Throws<ArgumentException>("times", () => Splits.Forward<int>([1, 3, 2], 1, 1, 1));
        Assert.Throws<ArgumentException>("times", () => Splits.Forward<string>(["a", null!], 1, 1, 1));
        Assert.Throws<ArgumentException>("times", () => Splits.Forward<double>([double.NaN, 1], 1, 1, 1));
        Assert.Throws<ArgumentException>("times", () => Splits.Forward<float>([1, float.PositiveInfinity], 1, 1, 1));
        Assert.Throws<ArgumentException>("times", () => Splits.Forward<int>([1, 1, 2], 1, 1, 1, gap: 1));
        Assert.Throws<ArgumentException>("times", () => Splits.Forward(times, int.MaxValue, 2, 1, gap: int.MaxValue));
        Assert.Throws<ArgumentOutOfRangeException>("initialTrainingSize", () => Splits.Forward(times, 0, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>("testSize", () => Splits.Forward(times, 1, 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>("step", () => Splits.Forward(times, 1, 1, 0));
        Assert.Throws<ArgumentOutOfRangeException>("gap", () => Splits.Forward(times, 1, 1, 1, gap: -1));
        var plan = Splits.Forward(times, 1, 2, int.MaxValue);
        Assert.Equal([1, 2], Assert.Single(plan.Draw(3, 42)).TestRows);
        Assert.Throws<ArgumentException>("rowCount", () => plan.Draw(4, 42));
        Assert.Throws<ArgumentOutOfRangeException>("split", () => plan.Window(1));
        Assert.Throws<ArgumentOutOfRangeException>(() => plan.Draw(3, 42)[-1]);
    }

    [Fact]
    public void CheckingWeightsDoesNotBuildEveryOverlappingHistory()
    {
        const int Width = 1000;
        var times = Enumerable.Range(0, 2 * Width + 1).ToArray();
        var split = Splits.Forward(times, Width, 1, 1, growing: false);
        var y = new double[times.Length];
        var features = Column(y);
        var weights = new double[times.Length];
        // Every window except the last contains the first weighted row. The last test cannot supply a weight.
        weights[Width - 1] = weights[^1] = 1;
        var scores = new ValidationScores(ValidationScore.MeanAbsoluteError).WithWeights(weights);
        ArgumentException Check() => Assert.Throws<ArgumentException>("weights", () =>
            Validation.CrossValidateRepeated(Regressors.Mean(), features, y, split, scores, s_options, Token));

        Assert.Contains("split 1000", Check().Message, StringComparison.Ordinal);
        // Materializing the training indices alone would need more than four million bytes.
        Assert.InRange(AllocationCounter.Allocated(Check), 0, Width * Width);
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 1)]
    [InlineData(false, 4)]
    public void ClassChecksMatchExplicitRowsWhenTheHistoryMoves(bool growing, int step)
    {
        int[] times = [0, 1, 1, 2, 3, 4, 5, 6, 7, 8, 9];
        double[] y = [1, 0, 1, 0, 0, 1, 0, 0, 1, 0, 1];
        var forward = Splits.Forward(times, 3, 1, step, gap: 1, growing: growing);
        var explicitRows = Splits.FromRows(forward.Draw(times.Length, 42));
        var scores = new ValidationScores(ValidationScore.MeanAbsoluteError)
            .WithWeights([1, 1, 0, 1, 1, 0, 1, 1, 1, 1, 1]);
        var features = Column(y);
        RepeatedValidationResult<PositiveShareClassificationModel> Run(SplitSequence split) =>
            Validation.CrossValidateRepeated(Classifiers.PositiveShare(), features, y, split, scores, s_options, Token);

        if (growing)
        {
            Assert.Equal(Run(explicitRows).Predictions, Run(forward).Predictions);
        }
        else
        {
            var expected = Assert.Throws<ArgumentException>("weights", () => Run(explicitRows));
            var actual = Assert.Throws<ArgumentException>("weights", () => Run(forward));
            Assert.Equal(expected.Message, actual.Message);
            Assert.Contains("split 1", actual.Message, StringComparison.Ordinal);
            Assert.Contains("class 1", actual.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void OverlappingPredictionsThatCannotFitInAListFailBeforeBuildingAnyHistories()
    {
        const int Size = 50000;
        var times = Enumerable.Range(0, 2 * Size).ToArray();
        var split = Splits.Forward(times, 1, Size, 1);
        var y = new double[times.Length];
        Assert.Throws<ArgumentException>("split", () => Validation.CrossValidateRepeated(Regressors.Mean(),
            Column(y), y, split, options: s_options, cancellationToken: Token));
    }
}
