// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.MachineLearning;

public sealed class SearchSpaceTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static readonly FitOptions s_options = new() { Seed = 42, MaxDegreeOfParallelism = 1 };
    private static readonly ValidationScores s_scores = new(ValidationScore.MeanAbsoluteError);
    private static readonly double[] s_x = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12];
    private static readonly double[] s_y = [1, 4, 2, 1, 3, 5, 2, 3, 6, 1, 3, 7];
    private static Tensor<double> Column(double[] values) => Tensor.Create(values, [values.Length, 1]);

    private static SearchGrid<(double Penalty, bool Penalize)> Grid() =>
        SearchSpace.Grid<double>([0.1, 1, 10]).Cross([false, true], (penalty, penalize) => (penalty, penalize));

    private static RidgeRegressor Ridge((double Penalty, bool Penalize) setting) =>
        Regressors.Ridge(setting.Penalty, setting.Penalize);

    [Fact]
    public void GridMatchesAnExplicitListIncludingItsRefit()
    {
        var grid = Grid();
        RidgeRegressor[] plans =
        [
            Regressors.Ridge(0.1), Regressors.Ridge(0.1, true), Regressors.Ridge(1),
            Regressors.Ridge(1, true), Regressors.Ridge(10), Regressors.Ridge(10, true),
        ];
        var x = Column(s_x);
        var split = Splits.FromAssignments([0, 1, 2, 0, 1, 2, 1, 2, 1, 2, 2, 2]);
        var gain = ValidationScore.FromMetrics("Gain", (y, p) => -Metrics.MeanAbsoluteError(y, p),
            (y, p, w) => -Metrics.MeanAbsoluteError(y, p, w), BestScore.Largest, ComparedScore.MeanOfFolds);
        var scores = new ValidationScores(gain, ValidationScore.RootMeanSquaredError).WithWeights(s_x);
        var list = Validation.SelectBest(scores, plans, x, s_y, split, s_options, Token);
        var search = Validation.SelectBest(scores, grid, Ridge, x, s_y, split, s_options, Token);

        Assert.Equal(6, grid.Count);
        Assert.Equal(plans.Select(p => (p.Penalty, p.PenalizeIntercept)), search.Settings);
        Assert.Equal(list.Seed, search.Seed);
        Assert.Equal(list.FoldAssignments, search.Result.FoldAssignments);
        for (var i = 0; i < plans.Length; i++)
        {
            var actual = search.Result.Scores[i];
            Assert.Equal(list.Scores[i].FoldScores, actual.FoldScores);
            Assert.Equal(list.Scores[i].MeanFoldScore, actual.MeanFoldScore);
            Assert.Equal(list.Scores[i].PooledScore, actual.PooledScore);
            Assert.Equal(list.Scores[i].Metrics[1].PooledScore.Value, actual.Metrics[1].PooledScore.Value);
        }

        Assert.Equal(list.BestIndex, search.Result.BestIndex);
        Assert.Equal(list.Predictions, search.Result.Predictions);
        Assert.Equal(list.Model.Predict(x), search.Result.Model.Predict(x));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void TrialsReplayTheSamePenaltiesAndWinnerAsFSharp(int workers)
    {
        var options = s_options with { MaxDegreeOfParallelism = workers };
        var x = Column(new double[12]);
        double[] y = [.. Enumerable.Repeat(1.0, 12)];
        var split = Splits.KFold(3);
        static SearchSpace<int> Draws(int count) => SearchSpace.Sample(count, random => random.NextInt32(1, 11));
        static RidgeRegressor Plan(int p) => Regressors.Ridge(p, penalizeIntercept: true);
        var first = Validation.SelectBest(s_scores, Draws(1), Plan, x, y, split, options, Token);
        var all = Validation.SelectBest(s_scores, Draws(12), Plan, x, y, split, options, Token);

        // Each training set has eight ones. The fitted intercept is 8 / (8 + p).
        int[] penalties = [9, 3, 7, 8, 6, 7, 2, 1, 10, 5, 3, 4];
        Assert.Equal(penalties, all.Settings);
        Assert.Equal(7, all.Result.BestIndex);
        for (var i = 0; i < penalties.Length; i++)
        {
            Assert.Equal(penalties[i] / (8.0 + penalties[i]), all.Result.Scores[i].PooledScore, 12);
        }

        Assert.Equal(9, Assert.Single(first.Settings));
        Assert.Equal(first.Result.Scores[0].FoldScores, all.Result.Scores[0].FoldScores);
        Assert.Equal(first.Result.FoldAssignments, all.Result.FoldAssignments);
        var one = Validation.CrossValidate(Plan(9), x, y, split, options, Token);
        Assert.Equal(one.FoldAssignments, all.Result.FoldAssignments);
    }

    [Fact]
    public void NestedSearchMatchesTheLoopThatOnlyScoresUntouchedRows()
    {
        int[] folds = [0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2];
        var search = Validation.EvaluateSelection(s_scores, Grid(), Ridge, Column(s_x), s_y,
            Splits.FromAssignments(folds), _ => Splits.KFold(2, shuffle: false), s_options, Token);
        var predictions = new double[12];
        for (var fold = 0; fold < 3; fold++)
        {
            int[] train = [.. Enumerable.Range(0, 12).Where(i => folds[i] != fold)];
            int[] test = [.. Enumerable.Range(4 * fold, 4)];
            var choice = search.Result.Selections[fold];
            Assert.Equal(test, choice.TestRows);
            var errors = new double[6];
            for (var i = 0; i < errors.Length; i++)
            {
                var plan = Ridge(search.Settings[i]);
                var first = plan.Fit(X(train[4..]), Y(train[4..]), s_options, Token);
                var last = plan.Fit(X(train[..4]), Y(train[..4]), s_options, Token);
                double[] held = [.. first.Predict(X(train[..4])), .. last.Predict(X(train[4..]))];
                errors[i] = Metrics.MeanAbsoluteError(Y(train), held);
                Assert.Equal(errors[i], choice.Scores[i].PooledScore, 12);
            }

            int best = Array.IndexOf(errors, errors.Min());
            Assert.Equal(best, choice.BestIndex);
            var model = Ridge(search.Settings[best]).Fit(X(train), Y(train), s_options, Token);
            model.Predict(X(test)).CopyTo(predictions, 4 * fold);
        }

        var outer = search.Result.Outer;
        Assert.Equal(predictions, outer.Predictions);
        Assert.Equal(Metrics.MeanAbsoluteError(s_y, predictions), outer.PooledScore, 12);
        Assert.NotEqual(search.Result.Selections.Average(f => f.Scores[f.BestIndex].PooledScore), outer.PooledScore);

        static Tensor<double> X(int[] rows) => Column(Array.ConvertAll(rows, i => s_x[i]));
        static double[] Y(int[] rows) => Array.ConvertAll(rows, i => s_y[i]);
    }

    [Fact]
    public void NestedDrawsRunOnceAndReplayFromTheReportedSeed()
    {
        var calls = 0;
        var space = SearchSpace.Sample(5, random =>
        {
            calls++;
            return random.NextInt32(1, 11);
        });
        var outer = Splits.KFold(3);
        var first = Run(new() { MaxDegreeOfParallelism = 1 });
        Assert.Equal(5, calls);
        Assert.Equal(first.Result.Outer.Seed, first.Seed);
        var replay = Run(new() { Seed = first.Seed, MaxDegreeOfParallelism = 3 });
        Assert.Equal(first.Settings, replay.Settings);
        Assert.Equal(first.Result.Outer.FoldAssignments, replay.Result.Outer.FoldAssignments);
        Assert.Equal(first.Result.Outer.Predictions, replay.Result.Outer.Predictions);
        Assert.Equal(first.Result.Selections.Select(f => (f.Seed, f.BestIndex)),
            replay.Result.Selections.Select(f => (f.Seed, f.BestIndex)));

        SearchResult<int, NestedValidationResult<RidgeRegressionModel>> Run(FitOptions options) =>
            Validation.EvaluateSelection(s_scores, space, p => Regressors.Ridge(p), Column(s_x), s_y,
                outer, _ => Splits.KFold(2), options, Token);
    }

    [Fact]
    public void FiniteSamplesStopAtTheLastPositionAndKeepDuplicates()
    {
        int[] values = [0, 1, 2, 3, 4, 5];
        var grid = SearchSpace.Grid(values);
        Array.Clear(values);
        var all = grid.Sample(int.MaxValue);
        Assert.Equal(6, all.Count);
        Assert.Equal([5, 4, 0, 2, 1, 3], all.Draw(42, Token));
        Assert.Equal([5, 4, 0], grid.Sample(3).Draw(42, Token));
        Assert.Equal([5, 4, 0], all.Draw(42, Token).Take(3));
        Assert.Equal([3, 3], SearchSpace.Grid<int>([3, 3]).Sample(5).Draw(42, Token));
        var tied = Validation.SelectBest(s_scores, SearchSpace.Sample(3, _ => 7), p => Regressors.Ridge(p),
            Column(s_x), s_y, Splits.KFold(3), s_options, Token);
        Assert.Equal([7, 7, 7], tied.Settings);
        Assert.Equal(0, tied.Result.BestIndex);
    }

    [Fact]
    public void ShortSamplesDoNotExpandTheGridAndTooLargeAProductFailsBeforeDrawing()
    {
        var grid = SearchSpace.Grid(new int[40_000]);
        var calls = 0;
        var product = grid.Cross(new int[40_000], (a, b) =>
        {
            calls++;
            return a + b;
        });
        Assert.Equal(1_600_000_000, product.Count);
        Assert.Single(product.Sample(1).Draw(42, Token));
        Assert.Equal(1, calls);
        Assert.Throws<ArgumentException>("values", () => product.Cross([1, 2], (a, b) => a + b));
    }

    [Fact]
    public void InvalidSettingsAndBudgetsFailBeforeFitting()
    {
        Assert.Throws<ArgumentException>("values", () => SearchSpace.Grid<int>([]));
        Assert.Throws<ArgumentException>("values", () => SearchSpace.Grid<double>([1, double.NaN]));
        Assert.Throws<ArgumentException>("values", () => Grid().Cross<float, float>([float.PositiveInfinity], (_, p) => p));
        Assert.Throws<ArgumentException>("values", () => SearchSpace.Grid<string>(["one", null!]));
        Assert.Throws<ArgumentOutOfRangeException>("trials", () => Grid().Sample(0));
        Assert.Throws<ArgumentOutOfRangeException>("trials", () => SearchSpace.Sample(-1, _ => 1));
        Assert.Throws<ArgumentOutOfRangeException>("trials", () => SearchSpace.Sample(int.MaxValue, _ => 1));
        var bad = SearchSpace.Sample(1, _ => double.NegativeInfinity);
        Assert.Contains("index 0", Assert.Throws<InvalidOperationException>(() => bad.Draw(42, Token)).Message, StringComparison.Ordinal);
        var error = Assert.Throws<InvalidOperationException>(() => Validation.SelectBest(s_scores,
            SearchSpace.Grid<int>([1, -3]), p => Regressors.Ridge(p), Column(s_x), s_y, Splits.KFold(3), s_options, Token));
        Assert.Contains("index 1 (settings -3)", error.Message, StringComparison.Ordinal);
        Assert.IsType<ArgumentOutOfRangeException>(error.InnerException);
    }

    [Fact]
    public void AFailedFitIdentifiesTheCandidateAndFold()
    {
        var grid = SearchSpace.Grid<int>([1, 7]);
        var split = Splits.KFold(3);
        var x = Column(s_x);
        static IRegressor<RidgeRegressionModel> Plan(int p) => p == 7 ? new FailingPlan() : Regressors.Ridge(p);
        var ordinary = Assert.Throws<InvalidOperationException>(() =>
            Validation.SelectBest(s_scores, grid, Plan, x, s_y, split, s_options, Token));
        Assert.Contains("index 1 (settings 7) failed on fold 0", ordinary.Message, StringComparison.Ordinal);
        var nested = Assert.Throws<InvalidOperationException>(() =>
            Validation.EvaluateSelection(s_scores, grid, Plan, x, s_y, split, _ => Splits.KFold(2), s_options, Token));
        Assert.Contains("outer fold 0", nested.Message, StringComparison.Ordinal);
        Assert.Contains("index 1 (settings 7) failed on fold 0", nested.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnErrorFormattingSettingsDoesNotHideThePlanFailure()
    {
        var grid = SearchSpace.Grid<Setting>([new()]);
        var error = Assert.Throws<InvalidOperationException>(() => Validation.SelectBest(s_scores, grid,
            _ => new FailingPlan(), Column(s_x), s_y, Splits.KFold(3), s_options, Token));
        Assert.Contains("index 0 failed on fold 0", error.Message, StringComparison.Ordinal);
        Assert.Equal("Could not fit.", error.InnerException!.Message);
    }

    private sealed class Setting
    {
        public override string ToString() => throw new FormatException();
    }

    [Fact]
    public void IncompatibleLabelsNameTheFactoryAndTheSetting()
    {
        var grid = SearchSpace.Grid<int>([1, 2]);
        var error = Assert.Throws<ArgumentException>("plan", () => Validation.SelectBest(
            new ValidationScores(ValidationScore.BrierScore), grid, p => Classifiers.PositiveShare(new(p, 0)),
            Column(s_x), s_y, Splits.KFold(3), s_options, Token));
        Assert.Contains("index 1 (settings 2)", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void CancellationStopsTheSamplerBeforeItDrawsAgain()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var calls = 0;
        var space = SearchSpace.Sample(3, _ =>
        {
            calls++;
            stop.Cancel();
            return 1;
        });
        Assert.Throws<OperationCanceledException>(() => space.Draw(42, stop.Token));
        Assert.Equal(1, calls);
    }

    private sealed class FailingPlan : IRegressor<RidgeRegressionModel>
    {
        public RidgeRegressionModel Fit(Tensor<double> features, double[] targets, FitOptions? options = null,
            CancellationToken cancellationToken = default) => throw new InvalidOperationException("Could not fit.");
    }
}
