// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Concurrent;
using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.MachineLearning;

// ValidationTests covers what does not depend on the kind of features, such as which failure a run reports.
public sealed class SparseValidationTests
{
    private static readonly JsonElement s_problems = ReferenceFile.Load("sparse_ridge.json").GetProperty("problems");

    public static TheoryData<string> Problems => ReferenceFile.Names(s_problems);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [MemberData(nameof(Problems))]
    public void HeldOutPredictionsMatchExactFits(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var problem = ReferenceFile.Find(s_problems, name);
        var targets = ReferenceFile.Doubles(problem.GetProperty("targets"));
        var expected = ReferenceFile.Doubles(problem.GetProperty("held_out"));
        var features = SparseMatrix.FromCompressedRows<double>(targets.Length, problem.GetProperty("columns").GetInt32(),
            Integers(problem, "offsets"), Integers(problem, "indices"), ReferenceFile.Doubles(problem.GetProperty("values")));
        var plan = Regressors.SparseRidge(problem.GetProperty("penalty").GetDouble(), 1e-12);
        var split = Splits.KFold(problem.GetProperty("folds").GetInt32(), shuffle: false);
        var report = Validation.CrossValidate(plan, features, targets, split, Token);
        for (var row = 0; row < targets.Length; row++)
        {
            Assert.Equal(expected[row], report.Predictions[row], 1e-9);
        }

        Assert.Equal(Metrics.RootMeanSquaredError(targets, expected), report.PooledScore, 1e-9);
    }

    [Fact]
    public void AgreesWithTheDenseRunOnTheSameFolds()
    {
        var (dense, features, targets) = Data(rows: 31, columns: 12);
        var split = Splits.KFold(4);
        var options = new FitOptions { Seed = 42 };
        var expected = Validation.CrossValidate(Regressors.Ridge(0.5), Tensor.Create(dense, [31, 12]), targets, split,
            Metrics.MeanAbsoluteError, options, Token);
        var actual = Validation.CrossValidate(Regressors.SparseRidge(0.5, 1e-12), features, targets, split,
            Metrics.MeanAbsoluteError, options, Token);
        Assert.Equal(42UL, actual.Seed);
        Assert.Equal(expected.FoldAssignments, actual.FoldAssignments);
        Assert.All(expected.Predictions.Zip(actual.Predictions), pair => Assert.Equal(pair.First, pair.Second, 1e-9));
        Assert.All(expected.FoldScores.Zip(actual.FoldScores), pair => Assert.Equal(pair.First, pair.Second, 1e-9));
        Assert.Equal(expected.PooledScore, actual.PooledScore, 1e-9);
        Assert.Equal(expected.MeanFoldScore, actual.MeanFoldScore, 1e-9);
    }

    [Fact]
    public void EverySplitHoldsOutTheSameRowsAsForDenseFeatures()
    {
        var (dense, features, targets) = Data(rows: 24, columns: 5);
        int[] labels = [.. Enumerable.Range(0, 24).Select(row => row / 3)];
        ValidationSplit[] splits =
        [
            Splits.GroupKFold(3, labels), Splits.StratifiedKFold(3, labels), Splits.Holdout(0.25),
            Splits.GroupHoldout(0.25, labels), Splits.StratifiedHoldout(0.34, labels),
            Splits.FromAssignments([.. Enumerable.Range(0, 24).Select(row => row % 4 - 1)]),
        ];
        foreach (var split in splits)
        {
            var options = new FitOptions { Seed = 42 };
            var expected = Validation.CrossValidate(Regressors.Ridge(0.5), Tensor.Create(dense, [24, 5]), targets, split,
                options, Token);
            var actual = Validation.CrossValidate(Regressors.SparseRidge(0.5, 1e-12), features, targets, split, options, Token);
            Assert.Equal(expected.FoldAssignments, actual.FoldAssignments);
            Assert.Equal(expected.PooledScore, actual.PooledScore, 1e-9);

            // A row that no fold holds out has no prediction.
            Assert.All(expected.Predictions.Zip(actual.Predictions), pair => Assert.Equal(pair.First, pair.Second, 1e-9));
            Assert.Equal(actual.FoldAssignments.Select(fold => fold < 0), actual.Predictions.Select(double.IsNaN));
        }

        var error = Assert.Throws<ArgumentException>("split", () => Validation.CrossValidate(Regressors.SparseRidge(1),
            features.SelectRows([0, 1, 2]), [1, 2, 3], splits[0], Token));
        Assert.Contains("24 rows", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void EachFitGetsOnlyTheTrainingRowsInOrder(int workers)
    {
        var (_, features, targets) = Data(rows: 23, columns: 9);
        var plan = new RecordingRegressor(Regressors.SparseRidge(1));
        var report = Validation.CrossValidateWithModels(plan, features, targets, Splits.KFold(5),
            new() { MaxDegreeOfParallelism = workers }, Token);
        Assert.Equal(5, plan.Fits.Count);
        Assert.Equal(5, report.FoldModels.Count);
        for (var fold = 0; fold < 5; fold++)
        {
            int[] training = [.. Enumerable.Range(0, 23).Where(row => report.FoldAssignments[row] != fold)];
            int[] heldOut = [.. Enumerable.Range(0, 23).Where(row => report.FoldAssignments[row] == fold)];
            double[] trainingTargets = [.. training.Select(row => targets[row])];

            // The targets are all different, so they show which fold a fit belongs to.
            var fit = Assert.Single(plan.Fits, fit => fit.Targets.SequenceEqual(trainingTargets));
            Assert.Equal(new FitOptions { Seed = report.Seed }, fit.Options);
            Assert.Equal(Token, fit.Token);
            Assert.Equal((training.Length, 9), (fit.Features.RowCount, fit.Features.ColumnCount));
            for (var i = 0; i < training.Length; i++)
            {
                Assert.Equal(features.RowColumns(training[i]), fit.Features.RowColumns(i));
                Assert.Equal(features.RowValues(training[i]), fit.Features.RowValues(i));
            }

            // Fitting and predicting by hand gives the same bits, whatever the number of workers.
            var predictions = Regressors.SparseRidge(1).Fit(features.SelectRows(training), trainingTargets,
                cancellationToken: Token).Predict(features.SelectRows(heldOut));
            Assert.Equal(predictions, heldOut.Select(row => report.Predictions[row]));
            var replay = report.FoldModels[fold].Predict(features.SelectRows(heldOut));
            Assert.Equal(predictions.Select(BitConverter.DoubleToInt64Bits), replay.Select(BitConverter.DoubleToInt64Bits));
            Assert.Equal(Metrics.RootMeanSquaredError([.. heldOut.Select(row => targets[row])], predictions),
                report.FoldScores[fold]);
        }
    }

    [Fact]
    public void AColumnThatOnlyAHeldOutRowUsesDoesNotChangeItsPrediction()
    {
        // The other rows give the line 3 + x, as in the example solved by hand. Row 1 also uses column 1.
        double[] data = [-1, 0, 2, 7, 0, 0, 1, 0];
        var report = Validation.CrossValidate(Regressors.SparseRidge(1), Sparse(data, 2), [1, 100, 4, 4],
            Splits.KFold(4, shuffle: false), Metrics.MeanAbsoluteError, cancellationToken: Token);
        Assert.Equal(5, report.Predictions[1], 1e-14);
        Assert.Equal(95, report.FoldScores[1], 1e-12);
    }

    [Theory]
    [InlineData(1000, 50000)]
    [InlineData(-1000, -50000)]
    public void APlanCanLearnColumnFactorsFromTheTrainingRows(double outlier, double target)
    {
        // The last fold trains on [0, 2]. The factor 1/2 gives [0, 1], so Σ(x − x̄)² = 1/2 and Σ(x − x̄)y = 1. The slope
        // is 1 / (1/2 + 1/2) and the intercept 1/2, whatever the held-out row holds.
        var report = Validation.CrossValidate(new ScalingRegressor(Regressors.SparseRidge(0.5)),
            Sparse([0, 2, outlier], 1), [0, 2, target], Splits.KFold(3, shuffle: false), Token);
        Assert.Equal((outlier / 2) + 0.5, report.Predictions[2], 1e-9);
    }

    [Fact]
    public void APlanThatLearnsFactorsPredictsAColumnThatNoTrainingRowUses()
    {
        // The last fold trains on zeros only, so its slope is zero and its prediction is the mean of 0 and 2.
        var report = Validation.CrossValidate(new ScalingRegressor(Regressors.SparseRidge(1)), Sparse([0, 0, 7], 1),
            [0, 2, 9], Splits.KFold(3, shuffle: false), Token);
        Assert.Equal(1, report.Predictions[2], 1e-14);
    }

    [Fact]
    public void EveryOverloadRunsTheSameFolds()
    {
        var (_, features, targets) = Data(rows: 11, columns: 4);
        var plan = Regressors.SparseRidge(1);
        var split = Splits.KFold(3, shuffle: false);
        var seeded = Validation.CrossValidate(plan, features, targets, split, new() { Seed = 42 });
        Assert.Equal(42UL, seeded.Seed);
        CrossValidationResult[] others =
        [
            Validation.CrossValidate(plan, features, targets, split),
            Validation.CrossValidate(plan, features, targets, split, Token),
            Validation.CrossValidate(plan, features, targets, split, new() { Seed = 42 }, Token),
            Validation.CrossValidate(plan, features, targets, split, null, Token),
            Validation.CrossValidate(plan, features, targets, split, Metrics.RootMeanSquaredError),
            Validation.CrossValidate(plan, features, targets, split, Metrics.RootMeanSquaredError, new() { Seed = 42 }),
            Validation.CrossValidate(plan, features, targets, split, Metrics.RootMeanSquaredError, Token),
            Validation.CrossValidate(plan, features, targets, split, Metrics.RootMeanSquaredError, null, Token),
        ];
        Assert.All(others, other =>
        {
            Assert.Equal(seeded.Predictions, other.Predictions);
            Assert.Equal(seeded.FoldScores, other.FoldScores);
            Assert.Equal(seeded.PooledScore, other.PooledScore);
        });
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void AFitThatDoesNotReachItsToleranceStopsTheRun(int workers)
    {
        var (_, features, targets) = Data(rows: 20, columns: 8);
        var error = Assert.Throws<InvalidOperationException>(() => Validation.CrossValidate(
            Regressors.SparseRidge(1e-6, 1e-10, maxIterations: 1), features, targets, Splits.KFold(4),
            new() { MaxDegreeOfParallelism = workers }, Token));
        Assert.Contains("did not reach its tolerance", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void CancellationDuringAFitStopsTheRun(int workers)
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var (_, features, targets) = Data(rows: 20, columns: 8);
        var plan = new RecordingRegressor(Regressors.SparseRidge(1), cancellation.Cancel);
        var error = Assert.ThrowsAny<OperationCanceledException>(() => Validation.CrossValidate(plan, features, targets,
            Splits.KFold(4), new() { MaxDegreeOfParallelism = workers }, cancellation.Token));
        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.InRange(plan.Fits.Count, 1, workers);
    }

    [Fact]
    public void InvalidArgumentsFailBeforeAFit()
    {
        var plan = new RecordingRegressor(Regressors.SparseRidge(1));
        var split = Splits.KFold(2);
        var x = Sparse([1, 2], 1);
        Assert.Throws<ArgumentNullException>("plan", () => Validation.CrossValidate(
            (ISparseRegressor<SparseRidgeRegressionModel>)null!, x, [1, 2], split, Token));
        Assert.Throws<ArgumentNullException>("features", () => Validation.CrossValidate(plan, null!, [1, 2], split, Token));
        Assert.Throws<ArgumentNullException>("targets", () => Validation.CrossValidate(plan, x, null!, split, Token));
        Assert.Throws<ArgumentNullException>("split", () => Validation.CrossValidate(plan, x, [1, 2], null!, Token));
        Assert.Throws<ArgumentNullException>("metric",
            () => Validation.CrossValidate(plan, x, [1, 2], split, (RegressionMetric)null!, cancellationToken: Token));
        Assert.Throws<ArgumentException>("split", () => Validation.CrossValidate(plan, x, [1, 2], Splits.KFold(3), Token));
        Assert.Throws<ArgumentException>("targets", () => Validation.CrossValidate(plan, x, [1], split, Token));
        Assert.Throws<ArgumentException>("targets", () => Validation.CrossValidate(plan, x, [1, double.NaN], split, Token));
        var error = Assert.Throws<ArgumentException>("features",
            () => Validation.CrossValidate(plan, Sparse([1, double.NaN], 1), [1, 2], split, Token));
        Assert.Contains("row 1, column 0", error.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentOutOfRangeException>(() => Validation.CrossValidate(plan, x, [1, 2], split,
            new() { MaxDegreeOfParallelism = 0 }, Token));
        Assert.Throws<OperationCanceledException>(
            () => Validation.CrossValidate(plan, x, [1, 2], split, new CancellationToken(canceled: true)));
        Assert.Empty(plan.Fits);
    }

    private static (double[] Dense, SparseMatrix<double> Sparse, double[] Targets) Data(int rows, int columns)
    {
        var random = new Pcg64Dxsm(2612);
        double[] dense = [.. Enumerable.Range(0, rows * columns).Select(
            _ => random.NextDouble() < 0.3 ? 4 * random.NextDouble() - 1 : 0)];
        double[] targets = [.. Enumerable.Range(0, rows).Select(
            row => 10 + 2 * dense[row * columns] - dense[(row * columns) + 1] + random.NextDouble())];
        return (dense, Sparse(dense, columns), targets);
    }

    private static SparseMatrix<double> Sparse(double[] dense, int columns) =>
        SparseMatrix.FromDense(new ReadOnlyTensorSpan<double>(dense, [dense.Length / columns, columns]));

    private static int[] Integers(JsonElement problem, string name) =>
        [.. problem.GetProperty(name).EnumerateArray().Select(value => value.GetInt32())];

    // Divides each column by its largest training value, or by one if it has no other value than zero.
    private sealed class ScalingRegressor(SparseRidgeRegressor plan) : ISparseRegressor<ScalingModel>
    {
        public ScalingModel Fit(SparseMatrix<double> features, ReadOnlySpan<double> targets, FitOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            var factors = new double[features.ColumnCount];
            for (var row = 0; row < features.RowCount; row++)
            {
                foreach (var (column, value) in features.RowColumns(row).ToArray().Zip(features.RowValues(row).ToArray()))
                {
                    factors[column] = Math.Max(factors[column], Math.Abs(value));
                }
            }

            factors.AsSpan().Replace(0, 1);
            TensorPrimitives.Reciprocal(factors, factors);
            return new(factors, plan.Fit(features.ScaleColumns(factors), targets, options, cancellationToken));
        }
    }

    private sealed class ScalingModel(double[] factors, SparseRidgeRegressionModel model) : ISparseRegressionModel
    {
        public int FeatureCount => model.FeatureCount;

        public double[] Predict(SparseMatrix<double> features) => model.Predict(features.ScaleColumns(factors));

        public void PredictInto(SparseMatrix<double> features, Span<double> destination) =>
            model.PredictInto(features.ScaleColumns(factors), destination);
    }

    private sealed class RecordingRegressor(SparseRidgeRegressor plan, Action? afterFit = null)
        : ISparseRegressor<SparseRidgeRegressionModel>
    {
        public ConcurrentQueue<(SparseMatrix<double> Features, double[] Targets, FitOptions? Options,
            CancellationToken Token)> Fits
        { get; } = new();

        public SparseRidgeRegressionModel Fit(SparseMatrix<double> features, ReadOnlySpan<double> targets,
            FitOptions? options = null, CancellationToken cancellationToken = default)
        {
            Fits.Enqueue((features, targets.ToArray(), options, cancellationToken));
            var model = plan.Fit(features, targets, options, cancellationToken);
            afterFit?.Invoke();
            return model;
        }
    }
}
