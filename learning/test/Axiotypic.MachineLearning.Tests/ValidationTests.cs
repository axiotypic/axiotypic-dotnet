// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Concurrent;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.MachineLearning;

public sealed class ValidationTests
{
    [Fact]
    public void ScoresUseTheTargetMeanAndAllowNegativeRSquared()
    {
        double[] targets = [1, 2, 3];
        double[] predictions = [2, 2, 1];
        Assert.Equal(1, Metrics.MeanAbsoluteError(targets, predictions));
        Assert.Equal(Math.Sqrt(5.0 / 3), Metrics.RootMeanSquaredError(targets, predictions), 14);
        Assert.Equal(-1.5, Metrics.RSquared(targets, predictions), 14);
        Assert.Equal(1, Metrics.RSquared(targets, targets));
        Assert.Equal(-1, Metrics.RSquared([0, double.Epsilon], [0, 0]), 14);
        Assert.True(double.IsNaN(Metrics.RSquared([1], [0])));
        Assert.True(double.IsNaN(Metrics.RSquared([3, 3], [3, 3])));
    }

    [Fact]
    public void ErrorsDoNotDriftWithTheNumberOfRows()
    {
        // Every term rounds in the same direction, so the error of a plain sum grows with the count.
        var targets = new double[1_000_000];
        var predictions = Enumerable.Repeat(0.1, targets.Length).ToArray();
        var tolerance = 4 * (Math.BitIncrement(0.1) - 0.1);
        Assert.Equal(0.1, Metrics.MeanAbsoluteError(targets, predictions), tolerance);
        Assert.Equal(0.1, Metrics.RootMeanSquaredError(targets, predictions), tolerance);
    }

    [Theory]
    [InlineData(1e-200)]
    [InlineData(1e200)]
    [InlineData(double.MaxValue)]
    public void ScoresAvoidIntermediateOverflowAndUnderflow(double magnitude)
    {
        double[] targets = [-magnitude, magnitude];
        Assert.Equal(magnitude, Metrics.MeanAbsoluteError(targets, [0, 0]));
        Assert.Equal(magnitude, Metrics.RootMeanSquaredError(targets, [0, 0]));
        Assert.Equal(-3, Metrics.RSquared(targets, [magnitude, -magnitude]), 12);
    }

    [Fact]
    public void UnequalFoldsReportBothThePooledErrorAndTheUnweightedMean()
    {
        var features = Column([1, 2, 3, 4, 5]);
        double[] targets = [0, 0, 6, 6, 12];
        var split = Splits.KFold(folds: 3, shuffle: false);
        var token = TestContext.Current.CancellationToken;
        var report = Validation.CrossValidate(Regressors.Mean(), features, targets, split, cancellationToken: token);

        Assert.Equal([0, 0, 1, 1, 2], report.FoldAssignments);
        Assert.Equal<double>([8, 8, 4, 4, 3], report.Predictions);
        Assert.Equal<double>([8, 2, 9], report.FoldScores);
        Assert.Equal(19.0 / 3, report.MeanFoldScore, 14);
        Assert.Equal(Math.Sqrt(217.0 / 5), report.PooledScore, 14);

        var r2 = Validation.CrossValidate(Regressors.Mean(), features, targets, split, Metrics.RSquared,
            cancellationToken: token);
        Assert.All(r2.FoldScores, score => Assert.True(double.IsNaN(score)));
        Assert.True(double.IsNaN(r2.MeanFoldScore));
        Assert.Equal(1 - 217.0 / 100.8, r2.PooledScore, 12);
    }

    [Theory]
    [InlineData(1e40, 1e20)]
    [InlineData(1e308, 1e308)]
    public void MeanFoldScorePreservesTheSmallScoreBetweenOpposingPairs(double outer, double inner)
    {
        static double MeanSignedError(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions)
        {
            var sum = 0.0;
            for (var i = 0; i < targets.Length; i++)
            {
                sum += (targets[i] - predictions[i]) / targets.Length;
            }

            return sum;
        }

        // Each test fold contains one row. The middle score survives both
        // cancellation inside the compensation and an overflowing partial sum.
        var report = Validation.CrossValidate(Regressors.Mean(), Column([0, 1, 2, 3, 4]),
            [outer, inner, 1, -inner, -outer], Splits.KFold(5, shuffle: false), MeanSignedError,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal<double>([1.25 * outer, 1.25 * inner, 1, -1.25 * inner, -1.25 * outer], report.FoldScores);
        Assert.Equal(0.2, report.MeanFoldScore);
    }

    [Theory]
    [InlineData(double.NaN, 1, double.NaN)]
    [InlineData(1, double.PositiveInfinity, double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity, 1, double.NegativeInfinity)]
    [InlineData(double.NegativeInfinity, double.PositiveInfinity, double.NaN)]
    public void NonfiniteFoldScoresPropagateThroughTheMean(double first, double second, double expected)
    {
        var report = Validation.CrossValidate(Regressors.Mean(), Column([0, 1]), [0, 1],
            Splits.KFold(2, shuffle: false), (targets, _) => targets[0] == 0 ? first : second,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(expected, report.MeanFoldScore);
    }

    [Theory]
    [InlineData(1000, 50000)]
    [InlineData(-1000, -50000)]
    public void StandardizationAndRidgeSeeOnlyTheTrainingRows(double outlier, double target)
    {
        var plan = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(3));
        var report = Validation.CrossValidateWithModels(plan, Column([0, 2, outlier]), [0, 2, target],
            Splits.KFold(3, shuffle: false), Metrics.MeanAbsoluteError,
            new FitOptions { MaxDegreeOfParallelism = 3 }, TestContext.Current.CancellationToken);

        // The last fold trains on [0, 2], independently of the held-out feature and target.
        var fitted = report.FoldModels[2];
        Assert.Equal(1, fitted.Standardizer.Means[0]);
        Assert.Equal(1, fitted.Standardizer.Scales[0]);
        Assert.Equal(1, fitted.Model.Intercept, 1e-12);
        Assert.Equal(0.4, fitted.Model.Slopes[0], 1e-12);
        var expected = 1 + 0.4 * (outlier - 1);
        Assert.Equal(expected, report.Predictions[2], 10);
        Assert.Equal(Math.Abs(target - expected), report.FoldScores[2], 9);
    }

    [Fact]
    public void AHoldoutReturnsTheSameModelThatMadeThePredictions()
    {
        var plan = new RecordingRegressor<MeanRegressionModel>(Regressors.Mean());
        var report = Validation.CrossValidateWithModels(plan, Column([1, 2, 3, 4]), [1, 4, 9, 16], Splits.Holdout(0.5),
            new() { Seed = 42 }, TestContext.Current.CancellationToken);
        var model = Assert.Single(report.FoldModels);
        Assert.Same(Assert.Single(plan.Fits).Model, model);
        Assert.Equal(2, report.Predictions.Count(prediction => prediction == model.Mean));
    }

    [Fact]
    public void AnOptionsExpressionWithoutATypeNameSelectsTheOptions()
    {
        // This call does not compile if no overload has priority.
        var report = Validation.CrossValidate(Regressors.Mean(), Column([0, 1, 2]), [0, 1, 2], Splits.KFold(3),
            new() { Seed = 42 });
        Assert.Equal(42UL, report.Seed);
    }

    [Fact]
    public void ShuffledStridedRowsRemainAlignedWithTargets()
    {
        // The two columns are x and x² with a padding element between them. The target is 5 + 2x − x².
        double[] values = [1, 2, 3, 4, 5, 6, 7, double.NaN, 1, 4, 9, 16, 25, 36, 49];
        var features = Tensor.Create(values, [7, 2], [1, 8]);
        double[] targets = [6, 5, 2, -3, -10, -19, -30];
        var report = Validation.CrossValidate(Regressors.OrdinaryLeastSquares(), features, targets, Splits.KFold(3),
            new FitOptions { Seed = 12 }, TestContext.Current.CancellationToken);
        for (var row = 0; row < targets.Length; row++)
        {
            Assert.Equal(targets[row], report.Predictions[row], 1e-10);
        }
    }

    [Fact]
    public void ShuffledRowsAndScoresAreIndependentOfWorkerCount()
    {
        double[] targets = [3, 1, 4, 1, 5, 9, 2, 6, 5, 3, 5];
        var features = Column([1, 3, 7, -1, 5, 2, 8, 4, 10, 9, 6]);
        var split = Splits.KFold(4);
        var plan = Regressors.Ridge(0.75);
        var options = new FitOptions { Seed = 42 };
        var token = TestContext.Current.CancellationToken;
        var serial = Validation.CrossValidate(plan, features, targets, split, Metrics.RootMeanSquaredError, options, token);
        var parallel = Validation.CrossValidate(plan, features, targets, split,
            options with { MaxDegreeOfParallelism = 3 }, token);

        var order = Enumerable.Range(0, targets.Length).ToArray();
        PhiloxStreams.Create(42, RandomStreamOperation.LearningSplit).Shuffle<int>(order.AsSpan());
        Assert.Equal([0, 0, 0, 1, 1, 1, 2, 2, 2, 3, 3], order.Select(i => serial.FoldAssignments[i]));
        Assert.Equal(serial.FoldAssignments, parallel.FoldAssignments);
        Assert.Equal(serial.Predictions, parallel.Predictions);
        Assert.Equal(serial.FoldScores, parallel.FoldScores);
        Assert.Equal(serial.PooledScore, parallel.PooledScore);
        Assert.Equal(serial.MeanFoldScore, parallel.MeanFoldScore);
        Assert.Equal(42UL, serial.Seed);
    }

    [Fact]
    public void GeneratedSeedReplaysAssignmentsAndEveryFitUsesOneWorker()
    {
        var features = Column([1, 2, 3, 4, 5, 6, 7]);
        double[] targets = [10, 20, 30, 40, 50, 60, 70];
        var token = TestContext.Current.CancellationToken;
        var split = Splits.KFold(3);
        var plan = new RecordingRegressor<MeanRegressionModel>(Regressors.Mean());
        var report = Validation.CrossValidate(plan, features, targets, split,
            new FitOptions { MaxDegreeOfParallelism = 2 }, token);
        var replay = Validation.CrossValidate(Regressors.Mean(), features, targets, split,
            new FitOptions { Seed = report.Seed }, token);

        Assert.Equal(report.FoldAssignments, replay.FoldAssignments);
        Assert.Equal(report.Predictions, replay.Predictions);
        Assert.Equal(split.Folds, plan.Fits.Count);
        Assert.All(plan.Fits, fit =>
        {
            Assert.Equal(report.Seed, fit.Options?.Seed);
            Assert.Equal(1, fit.Options?.MaxDegreeOfParallelism);
            Assert.Equal(token, fit.Token);
        });
        for (var row = 0; row < targets.Length; row++)
        {
            var fold = report.FoldAssignments[row];
            var expected = targets.Where((_, i) => report.FoldAssignments[i] != fold).Average();
            Assert.Equal(expected, report.Predictions[row]);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void CancellationDuringScoringStopsTheRun(int workers)
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        double Cancel(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions)
        {
            cancellation.Cancel();
            return Metrics.MeanAbsoluteError(targets, predictions);
        }

        var exception = Assert.ThrowsAny<OperationCanceledException>(() => Validation.CrossValidate(Regressors.Mean(),
            Column([1, 2, 3, 4]), [1, 2, 3, 4], Splits.KFold(4), Cancel,
            new FitOptions { MaxDegreeOfParallelism = workers }, cancellation.Token));
        Assert.Equal(cancellation.Token, exception.CancellationToken);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void AFailedFitAbortsTheRun(int workers)
    {
        // The second training partition has a constant predictor and cannot identify a slope.
        _ = Assert.Throws<InvalidOperationException>(() => Validation.CrossValidate(Regressors.OrdinaryLeastSquares(),
            Column([0, 0, 1, 2]), [1, 2, 3, 4], Splits.KFold(2, shuffle: false),
            new FitOptions { MaxDegreeOfParallelism = workers }, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    public void TheFirstFailedFoldIsReported(int workers)
    {
        using var laterFailure = new ManualResetEventSlim();

        // The stack trace assertion needs a distinct frame for the metric in optimized builds.
        [MethodImpl(MethodImplOptions.NoInlining)]
        double ThrowingMetric(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions)
        {
            if (targets[0] > 2)
            {
                laterFailure.Set();
                throw new NotSupportedException("A later fold failed.");
            }

            // With several workers let a later fold fail first, if one has started.
            _ = laterFailure.Wait(workers == 1 ? 0 : 200, TestContext.Current.CancellationToken);
            return targets[0] == 1 ? 0 : throw new ArithmeticException("The second fold failed.");
        }

        for (var repeat = 0; repeat < 5; repeat++)
        {
            laterFailure.Reset();
            var error = Assert.Throws<ArithmeticException>(() => Validation.CrossValidate(Regressors.Mean(),
                Column([1, 2, 3, 4]), [1, 2, 3, 4], Splits.KFold(4, shuffle: false), ThrowingMetric,
                new FitOptions { MaxDegreeOfParallelism = workers }, TestContext.Current.CancellationToken));
            Assert.Equal("The second fold failed.", error.Message);
            Assert.Contains(nameof(ThrowingMetric), error.StackTrace, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    public void AFailedFoldIsReportedWhenTheCallerThenCancels(int workers)
    {
        var token = TestContext.Current.CancellationToken;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        using var running = new ManualResetEventSlim();
        using var failed = new ManualResetEventSlim();
        double Fail(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions)
        {
            if (targets[0] == 1)
            {
                // With several workers let a later fold start first, so that it is running when this one fails.
                _ = running.Wait(workers == 1 ? 0 : 1000, token);
                failed.Set();
                throw new ArithmeticException("The first fold failed.");
            }

            running.Set();
            failed.Wait(token);
            cancellation.Cancel();
            return 0;
        }

        var error = Assert.Throws<ArithmeticException>(() => Validation.CrossValidate(Regressors.Mean(),
            Column([1, 2, 3, 4]), [1, 2, 3, 4], Splits.KFold(4, shuffle: false), Fail,
            new FitOptions { MaxDegreeOfParallelism = workers }, cancellation.Token));
        Assert.Equal("The first fold failed.", error.Message);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void AFoldThatCancelsItselfIsAFailure(int workers)
    {
        using var own = new CancellationTokenSource();
        own.Cancel();
        double Fail(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions) =>
            targets[0] == 2 ? throw new OperationCanceledException("The second fold stopped.", own.Token) : 0;

        var error = Assert.Throws<OperationCanceledException>(() => Validation.CrossValidate(Regressors.Mean(),
            Column([1, 2, 3, 4]), [1, 2, 3, 4], Splits.KFold(4, shuffle: false), Fail,
            new FitOptions { MaxDegreeOfParallelism = workers }, TestContext.Current.CancellationToken));
        Assert.Equal(own.Token, error.CancellationToken);
    }

    [Fact]
    public void InvalidSplitsAndDataFailBeforeFitting()
    {
        var features = Column([1, 2]);
        var plan = new RecordingRegressor<MeanRegressionModel>(Regressors.Mean());
        var token = TestContext.Current.CancellationToken;
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => Splits.KFold(1));
        _ = Assert.Throws<ArgumentException>(() =>
            Validation.CrossValidate(plan, features, [1, 2], Splits.KFold(3), cancellationToken: token));
        _ = Assert.Throws<ArgumentException>(() =>
            Validation.CrossValidate(plan, features, [1], Splits.KFold(2), cancellationToken: token));
        _ = Assert.Throws<ArgumentException>(() =>
            Validation.CrossValidate(plan, features, [1, double.NaN], Splits.KFold(2), cancellationToken: token));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() =>
            Validation.CrossValidate(plan, features, [1, 2], Splits.KFold(2), new FitOptions { MaxDegreeOfParallelism = 0 }, token));
        Assert.Empty(plan.Fits);
    }

    [Fact]
    public void OptionsDefaultToAFreshSeedAndOneWorker()
    {
        var options = new FitOptions();
        Assert.Null(options.Seed);
        Assert.Equal(1, options.MaxDegreeOfParallelism);
    }

    [Fact]
    public void EveryFitPassesItsOptionsThroughAPipeline()
    {
        var options = new FitOptions { Seed = 42, MaxDegreeOfParallelism = 3 };
        var token = TestContext.Current.CancellationToken;
        var x = Column([1, 2]);
        double[] y = [3, 4];

        // A pipeline calls a Regressor directly and any other regressor through the interface.
        var inner = new OptionsRegressor();
        var outer = new RecordingRegressor<MeanRegressionModel>(inner);
        foreach (var regressor in new IRegressor<MeanRegressionModel>[] { inner, outer })
        {
            var plan = Pipeline.Start(Transforms.Standardize()).Then(regressor);
            _ = plan.Fit(x, y, options, token);
            _ = plan.FitSpan(x.AsReadOnlyTensorSpan(), y, options, token);
            _ = plan.FitNumeric(x, y, options, token);
        }

        Assert.Equal(Enumerable.Repeat(options, 6), inner.Options);
        Assert.Equal(Enumerable.Repeat(options, 3), outer.Fits.Select(fit => fit.Options));

        _ = inner.Fit(x, y, options with { Seed = null }, token);
        Assert.NotNull(inner.Options[^1].Seed);
        Assert.Equal(3, inner.Options[^1].MaxDegreeOfParallelism);
    }

    [Fact]
    public void EveryFitChecksItsOptionsBeforeItsData()
    {
        var options = new FitOptions { MaxDegreeOfParallelism = 0 };
        var token = TestContext.Current.CancellationToken;
        var plan = Regressors.Mean();
        var x = Column([1, 2]);
        double[] y = [3, double.NaN];
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => plan.Fit(x, y, options, token));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => plan.FitSpan(x.AsReadOnlyTensorSpan(), y, options, token));

        // Two rows and one target. FitNumeric checks the shape before it copies the data.
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => plan.FitNumeric(x, [3], options, token));
    }

    [Fact]
    public void ScoresRequireOneFinitePredictionPerTarget()
    {
        _ = Assert.Throws<ArgumentException>(() => Metrics.MeanAbsoluteError([], []));
        _ = Assert.Throws<ArgumentException>(() => Metrics.RootMeanSquaredError([1, 2], [1]));
        _ = Assert.Throws<ArgumentException>(() => Metrics.RSquared([double.NaN], [1]));
        _ = Assert.Throws<ArgumentException>(() => Metrics.MeanAbsoluteError([1], [double.PositiveInfinity]));
    }

    private static Tensor<double> Column(double[] values) => Tensor.Create(values, [values.Length, 1]);

    private sealed class OptionsRegressor : Regressor<MeanRegressionModel>
    {
        public List<FitOptions> Options { get; } = [];

        protected override MeanRegressionModel FitCore(in ReadOnlyTensorSpan<double> features,
            ReadOnlySpan<double> targets, FitOptions options, CancellationToken cancellationToken)
        {
            Options.Add(options);
            return Regressors.Mean().FitSpan(features, targets, options, cancellationToken);
        }
    }

    private sealed class RecordingRegressor<TModel>(IRegressor<TModel> plan) : IRegressor<TModel>
        where TModel : IRegressionModel
    {
        public ConcurrentQueue<(TModel Model, FitOptions? Options, CancellationToken Token)> Fits { get; } = new();

        public TModel Fit(Tensor<double> features, double[] targets, FitOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            var model = plan.Fit(features, targets, options, cancellationToken);
            Fits.Enqueue((model, options, cancellationToken));
            return model;
        }
    }
}
