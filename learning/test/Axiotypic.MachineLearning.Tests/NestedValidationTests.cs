// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Concurrent;
using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.MachineLearning;

public sealed class NestedValidationTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static readonly FitOptions s_options = new() { Seed = 42 };
    private static readonly double[] s_x = [1, 2, 3, 4, 5, 6];
    private static readonly double[] s_y = [1, 2, 3, 4, 9, 0];
    private static readonly int[] s_children = [0, 1, 2, 0, 1, 2];

    private static Tensor<double> Column(double[] values) => Tensor.Create(values, [values.Length, 1]);

    private static RegressionPipeline<RidgeRegressionModel> Ridge(double penalty) =>
        Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(penalty));

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void EachSearchMatchesASeparateLoopOverChildren(int workers)
    {
        var fits = new ConcurrentBag<Training>();
        Recorder[] plans = [new(1, fits), new(10, fits)];
        var calls = 0;
        var result = Validation.EvaluateSelection(plans, Column(s_x), s_y, Splits.GroupKFold(3, s_children, false),
            rows =>
            {
                Interlocked.Increment(ref calls);
                Assert.Throws<NotSupportedException>(() => ((IList<int>)rows)[0] = 5);
                return Splits.GroupKFold(2, rows.Select(row => s_children[row]).ToArray(), false);
            }, Metrics.RootMeanSquaredError, BestScore.Smallest, options: s_options with { MaxDegreeOfParallelism = workers },
            cancellationToken: Token);
        Assert.Equal(3, calls);
        Assert.Equal(15, fits.Count);
        Assert.All(fits, fit => Assert.Equal(1, fit.Workers));
        Assert.Equal(s_children, result.Outer.FoldAssignments);
        Assert.Equal([1, 1, 0], result.Selections.Select(choice => choice.BestIndex));

        var expected = new double[6];
        for (var fold = 0; fold < 3; fold++)
        {
            var choice = result.Selections[fold];
            var stream = PhiloxStreams.Create(42, RandomStreamOperation.LearningSplit, run: 1, job: fold);
            Assert.Equal(stream.NextUInt64(), choice.Seed);
            int[] test = [fold, fold + 3];
            int[] train = [.. Enumerable.Range(0, 6).Except(test)];
            Assert.Equal(test, choice.TestRows);
            Assert.Equal(5, fits.Count(fit => fit.Seed == choice.Seed));
            var settings = new FitOptions { Seed = choice.Seed };
            double[] penalties = [1, 10];
            var errors = new double[2];
            for (var plan = 0; plan < 2; plan++)
            {
                var predicted = new double[4];
                for (var inner = 0; inner < 2; inner++)
                {
                    // Each child has two visits. Fit on one child and predict the other.
                    int[] held = [train[inner], train[inner + 2]];
                    int[] kept = [train[1 - inner], train[3 - inner]];
                    var fitted = Ridge(penalties[plan]).Fit(X(kept), Y(kept), settings, Token);
                    var pair = fitted.Predict(X(held));
                    (predicted[inner], predicted[inner + 2]) = (pair[0], pair[1]);
                    Assert.Equal(Metrics.RootMeanSquaredError(Y(held), pair), choice.Scores[plan].FoldScores[inner]);
                }

                errors[plan] = Metrics.RootMeanSquaredError(Y(train), predicted);
                Assert.Equal(errors[plan], choice.Scores[plan].PooledScore);
            }

            var best = errors[0] <= errors[1] ? 0 : 1;
            Assert.Equal(best, choice.BestIndex);
            var model = Ridge(penalties[best]).Fit(X(train), Y(train), settings, Token);
            var estimates = model.Predict(X(test));
            (expected[fold], expected[fold + 3]) = (estimates[0], estimates[1]);
            Assert.Equal(Metrics.RootMeanSquaredError(Y(test), estimates), result.Outer.FoldScores[fold]);
        }

        Assert.Equal(expected, result.Outer.Predictions);
        Assert.Equal(Metrics.RootMeanSquaredError(s_y, expected), result.Outer.PooledScore);

        static Tensor<double> X(int[] rows) => Column(Array.ConvertAll(rows, row => s_x[row]));
        static double[] Y(int[] rows) => Array.ConvertAll(rows, row => s_y[row]);
    }

    [Fact]
    public void OnlyTheOuterErrorSeesAChangedTestTarget()
    {
        var before = Evaluate(s_y);
        var changed = Evaluate([1000, .. s_y[1..]]);
        Assert.Equal(before.Fits, changed.Fits);
        Assert.Equal(before.Result.Selections[0].BestIndex, changed.Result.Selections[0].BestIndex);
        Assert.Equal(before.Result.Outer.Predictions, changed.Result.Outer.Predictions);
        Assert.NotEqual(before.Result.Outer.PooledScore, changed.Result.Outer.PooledScore);
        Assert.Equal([0, -1, -1, 0, -1, -1], before.Result.Outer.FoldAssignments);
        Assert.True(double.IsNaN(before.Result.Outer.Predictions[1]));
        Assert.Equal([2.5, 2.5, 4.0], before.Fits.Select(fit => fit.Mean));

        static (NestedValidationResult Result, Training[] Fits) Evaluate(double[] targets)
        {
            var fits = new ConcurrentBag<Training>();
            Recorder[] plans = [new(1, fits), new(10, fits)];
            var result = Validation.EvaluateSelection(plans, Column(s_x), targets,
                Splits.FromAssignments([0, -1, -1, 0, -1, -1]), rows =>
                {
                    Assert.Equal([1, 2, 4, 5], rows);
                    return Splits.FromAssignments([-1, -1, 0, 0]);
                }, Metrics.MeanAbsoluteError, BestScore.Smallest, options: s_options, cancellationToken: Token);
            return (result, [.. fits.OrderBy(fit => fit.Mean).ThenBy(fit => fit.Slope)]);
        }
    }

    [Fact]
    public void SparseSearchReplaysItsSeedWithDifferentWorkerCounts()
    {
        var matrix = SparseMatrix.FromDense(new ReadOnlyTensorSpan<double>(s_x, [6, 1]));
        var plan = SparsePipeline.Start(Transforms.ScaleSparse()).Then(Regressors.SparseRidge(1));
        var split = Splits.KFold(3);
        var result = Run(new FitOptions());
        var again = Run(new FitOptions { Seed = result.Outer.Seed, MaxDegreeOfParallelism = 3 });
        Assert.Equal(result.Outer.FoldAssignments, again.Outer.FoldAssignments);
        Assert.Equal(result.Outer.Predictions, again.Outer.Predictions);
        Assert.Equal(result.Outer.FoldScores, again.Outer.FoldScores);
        Assert.Equal(3, result.Selections.Select(s => s.Seed).Distinct().Count());
        for (var fold = 0; fold < 3; fold++)
        {
            var choice = result.Selections[fold];
            Assert.Equal(0, choice.BestIndex);
            Assert.Equal(choice.Seed, again.Selections[fold].Seed);
            Assert.Equal(choice.Scores[0].FoldScores, again.Selections[fold].Scores[1].FoldScores);
            int[] train = [.. Enumerable.Range(0, 6).Except(choice.TestRows)];
            var manual = Validation.SelectBest([plan, plan], matrix.SelectRows(train),
                Array.ConvertAll(train, i => s_y[i]), Splits.Holdout(0.5), Metrics.MeanAbsoluteError, BestScore.Smallest,
                options: new FitOptions { Seed = choice.Seed }, cancellationToken: Token);
            Assert.Equal(manual.Scores[0].PooledScore, choice.Scores[0].PooledScore);
            Assert.Equal(manual.Model.Predict(matrix.SelectRows([.. choice.TestRows])),
                choice.TestRows.Select(row => result.Outer.Predictions[row]));
        }

        NestedValidationResult Run(FitOptions options) => Validation.EvaluateSelection([plan, plan], matrix, s_y, split,
            _ => Splits.Holdout(0.5), Metrics.MeanAbsoluteError, BestScore.Smallest, options: options,
            cancellationToken: Token);
    }

    [Fact]
    public void BothKindsOfClassifierFitOriginalLabelsAndScoreEventProbabilities()
    {
        double[] labels = [0, 7, 0, 0, 7, 0];
        var plan = Classifiers.PositiveShare(new LabelRule(0, 7));
        var split = Splits.FromAssignments([0, -1, -1, -1, -1, -1]);
        var matrix = SparseMatrix.FromDense(new ReadOnlyTensorSpan<double>(s_x, [6, 1]));
        var dense = Validation.EvaluateSelection([plan], Column(s_x), labels, split, Inner, Metrics.LogLoss,
            BestScore.Smallest, options: s_options, cancellationToken: Token);
        var sparse = Validation.EvaluateSelection([plan], matrix, labels, split, Inner, Metrics.LogLoss,
            BestScore.Smallest, options: s_options, cancellationToken: Token);
        Assert.Equal(dense.Outer.Predictions, sparse.Outer.Predictions);
        foreach (var result in new[] { dense, sparse })
        {
            var choice = Assert.Single(result.Selections);
            Assert.Equal([0], choice.TestRows);
            Assert.Equal(0.6, result.Outer.Predictions[0]);
            Assert.Equal(-Math.Log(0.6), result.Outer.PooledScore, 14);
            // Leaving out a zero gives it probability 1/2. Leaving out a seven gives it probability 1/4.
            Assert.Equal(((3 * Math.Log(2)) + (2 * Math.Log(4))) / 5, choice.Scores[0].PooledScore, 14);
        }

        static ValidationSplit Inner(IReadOnlyList<int> rows)
        {
            Assert.Equal([1, 2, 3, 4, 5], rows);
            return Splits.KFold(5);
        }
    }

    [Fact]
    public void AnInnerSplitMustMatchTheOuterTrainingRows()
    {
        var plan = Regressors.Mean();
        var split = Splits.GroupKFold(3, s_children);
        Assert.Throws<ArgumentException>("outerSplit", () => Validation.EvaluateSelection([plan], Column(s_x), s_y,
            Splits.FromAssignments([0, -1]), _ => split, Metrics.MeanAbsoluteError, BestScore.Smallest,
            cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("innerSplit", () => Validation.EvaluateSelection([plan], Column(s_x),
            s_y, split, null!, Metrics.MeanAbsoluteError, BestScore.Smallest, cancellationToken: Token));
        var error = Assert.Throws<InvalidOperationException>(() => Validation.EvaluateSelection([plan], Column(s_x),
            s_y, split, _ => split, Metrics.MeanAbsoluteError, BestScore.Smallest, cancellationToken: Token));
        Assert.Contains("outer fold 0", error.Message, StringComparison.Ordinal);
        Assert.Equal("innerSplit", Assert.IsType<ArgumentException>(error.InnerException).ParamName);
    }

    [Fact]
    public void AClassTooSmallToStratifyIsReportedInItsOuterFold()
    {
        double[] labels = [0, 1, 0, 1, 0, 0];
        var failure = Assert.Throws<InvalidOperationException>(() => Validation.EvaluateSelection(
            [Classifiers.PositiveShare()], Column(s_x), labels, Splits.FromAssignments([0, 0, -1, -1, -1, -1]),
            rows => Splits.StratifiedKFold(2, rows.Select(i => labels[i]).ToArray()), Metrics.LogLoss, BestScore.Smallest,
            options: s_options, cancellationToken: Token));
        Assert.Contains("outer fold 0", failure.Message, StringComparison.Ordinal);
        Assert.Contains("class '1'", failure.Message, StringComparison.Ordinal);
        Assert.IsType<ArgumentException>(failure.InnerException);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void FailuresNameBothFoldsAndThePlan(int workers)
    {
        Recorder[] plans = [new(1, []), new(10, [], () => throw new ArithmeticException("Fit failed."))];
        var failure = Assert.Throws<InvalidOperationException>(() => Validation.EvaluateSelection(plans, Column(s_x),
            s_y, Splits.KFold(3), _ => Splits.KFold(2), Metrics.MeanAbsoluteError, BestScore.Smallest,
            options: s_options with { MaxDegreeOfParallelism = workers }, cancellationToken: Token));
        Assert.Contains("outer fold 0", failure.Message, StringComparison.Ordinal);
        Assert.Contains("plan at index 1", failure.Message, StringComparison.Ordinal);
        Assert.Contains("fold 0", failure.InnerException!.Message, StringComparison.Ordinal);
        Assert.IsType<ArithmeticException>(failure.InnerException.InnerException);
    }

    [Fact]
    public void AnOuterMetricFailureNamesTheChosenPlan()
    {
        var error = Assert.Throws<InvalidOperationException>(() => Validation.EvaluateSelection(
            [Ridge(1), Ridge(10)], Column(s_x), s_y, Splits.GroupKFold(3, s_children, false),
            rows => Splits.GroupKFold(2, rows.Select(row => s_children[row]).ToArray(), false),
            (targets, predictions) => targets.SequenceEqual([1.0, 4.0])
                ? throw new ArithmeticException() : Metrics.RootMeanSquaredError(targets, predictions),
            BestScore.Smallest, options: s_options, cancellationToken: Token));
        Assert.Contains("outer fold 0", error.Message, StringComparison.Ordinal);
        Assert.Contains("plan at index 1", error.Message, StringComparison.Ordinal);
        Assert.IsType<ArithmeticException>(error.InnerException);
    }

    [Fact]
    public void CancellationDuringAnInnerFitAbortsTheSearch()
    {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var fits = new ConcurrentBag<Training>();
        var plan = new Recorder(1, fits, source.Cancel);
        Assert.Throws<OperationCanceledException>(() => Validation.EvaluateSelection([plan], Column(s_x), s_y,
            Splits.KFold(3), _ => Splits.KFold(2), Metrics.MeanAbsoluteError, BestScore.Smallest,
            options: s_options, cancellationToken: source.Token));
        Assert.Single(fits);
    }

    private sealed record Training(ulong Seed, int Workers, double Mean, double Scale, double Slope);

    private sealed class Recorder(double penalty, ConcurrentBag<Training> fits, Action? afterFit = null)
        : IRegressor<FittedPipeline<RidgeRegressionModel>>
    {
        public FittedPipeline<RidgeRegressionModel> Fit(Tensor<double> features, double[] targets, FitOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            var model = Ridge(penalty).Fit(features, targets, options, cancellationToken);
            fits.Add(new Training(options!.Seed!.Value, options.MaxDegreeOfParallelism, model.Standardizer.Means[0],
                model.Standardizer.Scales[0], model.Model.Slopes[0]));
            afterFit?.Invoke();
            return model;
        }
    }
}
