// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.MachineLearning;

public sealed class SparseScalerTests
{
    private static readonly JsonElement s_problems = ReferenceFile.Load("sparse_ridge.json").GetProperty("problems");

    public static TheoryData<string> Problems => ReferenceFile.Names(s_problems);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [MemberData(nameof(Problems))]
    public void ScalesMatchExactValues(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var (features, _, problem) = Load(name);
        var expected = ReferenceFile.Doubles(problem.GetProperty("scales"));
        var scaler = Transforms.ScaleSparse().Fit(features);
        Assert.Equal(expected.Length, scaler.FeatureCount);
        AssertClose(expected, scaler.Scales, 1e-15);
    }

    [Theory]
    [MemberData(nameof(Problems))]
    public void HeldOutPredictionsUseScalesFromTheTrainingRows(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var (features, targets, problem) = Load(name);
        var expected = ReferenceFile.Doubles(problem.GetProperty("scaled_held_out"));
        var plan = Plan(Regressors.SparseRidge(problem.GetProperty("penalty").GetDouble(), 1e-12));
        var split = Splits.KFold(problem.GetProperty("folds").GetInt32(), shuffle: false);
        var report = Validation.CrossValidate(plan, features, targets, split, Token);
        AssertClose(expected, [.. report.Predictions], 1e-10);
    }

    [Theory]
    [MemberData(nameof(Problems))]
    public void PredictsLikeStandardizedDenseRidge(string name)
    {
        // The intercept has no penalty, so it makes up for the means that the scaler leaves in place.
        ArgumentNullException.ThrowIfNull(name);
        var (features, targets, problem) = Load(name);
        var penalty = problem.GetProperty("penalty").GetDouble();
        var x = Tensor.Create(Dense(features), [features.RowCount, features.ColumnCount]);
        var expected = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(penalty))
            .Fit(x, targets, cancellationToken: Token);
        var actual = Plan(Regressors.SparseRidge(penalty, 1e-12)).Fit(features, targets, cancellationToken: Token);
        AssertClose(expected.Standardizer.Scales, actual.Scaler.Scales, 1e-15);
        AssertClose(expected.Predict(x), actual.Predict(features), 1e-10);
        for (var j = 0; j < features.ColumnCount; j++)
        {
            Assert.Equal(expected.Model.Slopes[j], actual.Model.Slopes[j], 1e-9);
        }
    }

    [Fact]
    public void TheUnitsOfAColumnDoNotChangeTheFit()
    {
        var (dollars, targets, _) = Load("more rows than columns");
        double[] cents = [1, 100, 1, 1, 0.001, 1, 1];
        var expected = Plan(Regressors.SparseRidge(1, 1e-12)).Fit(dollars, targets, cancellationToken: Token);
        var actual = Plan(Regressors.SparseRidge(1, 1e-12)).Fit(dollars.ScaleColumns(cents), targets, cancellationToken: Token);
        AssertClose(expected.Predict(dollars), actual.Predict(dollars.ScaleColumns(cents)), 1e-10);

        // Without the scaler, the same change moves the predictions.
        var raw = Regressors.SparseRidge(1, 1e-12);
        Assert.NotEqual(raw.Fit(dollars, targets, cancellationToken: Token).Predict(dollars)[0],
            raw.Fit(dollars.ScaleColumns(cents), targets, cancellationToken: Token).Predict(dollars.ScaleColumns(cents))[0], 0.01);
    }

    [Fact]
    public void TransformingKeepsTheStoredEntriesAndTheMeans()
    {
        // Column 0 holds 0, 2, 4 and 2, with mean 2 and scale √2. Column 1 holds 0, 0, 0 and 8, with scale 2√3.
        // Each has a stored zero.
        var features = SparseMatrix.FromCompressedRows<double>(4, 2, [0, 2, 3, 4, 6], [0, 1, 0, 0, 0, 1],
            [0, 0, 2, 4, 2, 8]);
        var scaler = Transforms.ScaleSparse().Fit(features);
        AssertClose([Math.Sqrt(2), Math.Sqrt(12)], scaler.Scales, 1e-15);
        var scaled = scaler.Transform(features);
        Assert.Equal((4, 2), (scaled.RowCount, scaled.ColumnCount));
        Assert.Equal(features.RowOffsets, scaled.RowOffsets);
        Assert.Equal(features.ColumnIndices, scaled.ColumnIndices);
        AssertClose([0, 0, Math.Sqrt(2), Math.Sqrt(8), Math.Sqrt(2), 8 / Math.Sqrt(12)], scaled.Values, 1e-15);
        Assert.Equal([0, 0, 2, 4, 2, 8], features.Values);
    }

    [Fact]
    public void ConstantColumnsKeepTheirValues()
    {
        // Column 0 is empty, column 1 stores one zero, column 2 stores 1e300 in each row and column 3 stores -0.1.
        // Column 4 stores 3 in two rows and leaves out the third, so it varies.
        var features = SparseMatrix.FromCompressedRows<double>(3, 5, [0, 4, 7, 9], [1, 2, 3, 4, 2, 3, 4, 2, 3],
            [0, 1e300, -0.1, 3, 1e300, -0.1, 3, 1e300, -0.1]);
        var scaler = Transforms.ScaleSparse().Fit(features);
        Assert.Equal([1, 1, 1, 1], scaler.Scales[..4]);
        AssertClose([Math.Sqrt(2)], scaler.Scales[4..], 1e-15);
        Assert.Equal([0, 1e300, -0.1], scaler.Transform(features).RowValues(0)[..3]);

        // One row makes every column constant.
        Assert.Equal([1, 1], Transforms.ScaleSparse().Fit(Sparse([0, 7], 2)).Scales);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(1, 1_000)]
    [InlineData(1, -1_000_000_000_000)]
    [InlineData(1e-300, 0)]
    [InlineData(1e300, 0)]
    [InlineData(1e300, 100_000)]
    public void ScalesStayAccurateFarFromOne(double unit, double offset)
    {
        // An offset fills the columns, and they then vary by far less than their size. The tolerance leaves room for
        // rounding in the dense standardizer. The sparse scales are closer to the exact ones.
        var random = new Pcg64Dxsm(7);
        double[] dense = [.. Enumerable.Range(0, 3 * 5_000).Select(
            _ => ((random.NextDouble() < 0.2 ? random.NextInt32(1, 9) : 0) + offset) * unit)];
        var expected = Transforms.Standardize().Fit(Tensor.Create(dense, [5_000, 3])).Scales;
        AssertClose(expected, Transforms.ScaleSparse().Fit(Sparse(dense, 3)).Scales, 1e-12);
    }

    [Fact]
    public void ScalesUseTheWholeRangeOfNormalNumbers()
    {
        var (large, small) = (double.MaxValue, Math.ScaleB(1, -1021));
        var scaler = Transforms.ScaleSparse().Fit(Sparse([large, small, -large, 0], 2));
        Assert.Equal([large, small / 2], scaler.Scales);
        AssertClose([1, 2, -1], scaler.Transform(Sparse([large, small, -large, 0], 2)).Values, 1e-15);

        // The scale is half the difference. That was the smallest normal number, so these are too small.
        foreach (var value in new[] { small * 0.75, double.Epsilon })
        {
            var error = Assert.Throws<OverflowException>(() => Transforms.ScaleSparse().Fit(Sparse([1, value, 1, 0], 2)));
            Assert.Contains("column 1", error.Message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(-1, -1, -1, 1, 1, 1, 1, 1, 1, 1, 2, 2, 2, 2, 0, 0, 0, 0)]
    [InlineData(1, 2, -1, 2, -1, 2, 1, 1, 2, 1, 2, 1, 3, 2, 2, 2, 1, 1)]
    public void AScaleOfExactlyTheSmallestNormalNumberIsAccepted(params int[] multiples)
    {
        // The population variance of these integers is exactly one. An ordinary sum of the squares rounds to less.
        ArgumentNullException.ThrowIfNull(multiples);
        var smallest = Math.ScaleB(1, -1022);
        double[] values = [.. multiples.Select(multiple => multiple * smallest)];
        Assert.Equal([smallest], Transforms.ScaleSparse().Fit(Sparse(values, 1)).Scales);
        Assert.Equal([smallest], Transforms.ScaleSparse().Fit(StoreEveryValue(values, 1)).Scales);
    }

    [Fact]
    public void StoredZerosDoNotChangeAnyScale()
    {
        var random = new Pcg64Dxsm(11);
        double[] dense = [.. Enumerable.Range(0, 300 * 50).Select(
            _ => random.NextDouble() < 0.4 ? 0 : random.NextDouble() + 3)];
        Assert.Equal(Transforms.ScaleSparse().Fit(Sparse(dense, 50)).Scales,
            Transforms.ScaleSparse().Fit(StoreEveryValue(dense, 50)).Scales);
    }

    [Fact]
    public void TransformingOverflowsOnlyWhereTheQuotientDoes()
    {
        // Multiplying by the rounded reciprocal of the scale gets both of these wrong.
        var scaler = Transforms.ScaleSparse().Fit(Sparse([0, 1.8], 1));
        Assert.Equal([double.MaxValue], scaler.Transform(Sparse([0.9 * double.MaxValue], 1)).Values);

        scaler = Transforms.ScaleSparse().Fit(Sparse([0, 0.18], 1));
        Assert.Throws<OverflowException>(() => scaler.Transform(Sparse([Math.ScaleB(0.09, 1024)], 1)));
    }

    [Fact]
    public void OneDifferentValueAmongManyDoesNotLookConstant()
    {
        // Adding up a million times 0.1 without a correction leaves the mean about 1e-12 away. The values differ by 1e-17.
        var values = new double[1_000_000];
        Array.Fill(values, 0.1);
        values[500] = Math.BitIncrement(0.1);
        var expected = (values[500] - 0.1) * Math.Sqrt(999_999) / 1_000_000;
        AssertClose([expected], Transforms.ScaleSparse().Fit(Sparse(values, 1)).Scales, 1e-9);
    }

    [Fact]
    public void TheRegressorGetsScaledFeaturesAndTheSettingsOfTheRun()
    {
        var features = Sparse([0, 3, 4, 0, 0, 5], 2);
        double[] targets = [1, 2, 3];
        var regressor = new RecordingRegressor();
        var options = new FitOptions { Seed = 42, MaxDegreeOfParallelism = 3 };
        var fitted = SparsePipeline.Start(Transforms.ScaleSparse()).Then(regressor).Fit(features, targets, options, Token);
        Assert.Same(regressor.Model, fitted.Model);
        Assert.Equal(2, fitted.FeatureCount);
        Assert.Equal(fitted.Scaler.Transform(features).Values, regressor.Features!.Values);
        Assert.Equal(targets, regressor.Targets);
        Assert.Equal(options, regressor.Options);
        Assert.Equal(Token, regressor.Token);

        // New rows use the training scales. The model adds up each row.
        var query = Sparse([1, 1, 0, 10], 2);
        var (first, second) = (1 / fitted.Scaler.Scales[0], 1 / fitted.Scaler.Scales[1]);
        double[] expected = [first + second, 10 * second];
        AssertClose(expected, fitted.Predict(query), 1e-15);
        var destination = new double[2];
        fitted.PredictInto(query, destination);
        AssertClose(expected, destination, 1e-15);
        Assert.Empty(fitted.Predict(SparseMatrix.FromCompressedRows<double>(0, 2, [0], [], [])));
    }

    [Fact]
    public void ACancellationThatTheRegressorIgnoresStopsThePipeline()
    {
        Action<RecordingRegressor, CancellationToken>[] fits =
        [
            (regressor, token) => SparsePipeline.Start(Transforms.ScaleSparse()).Then(regressor)
                .Fit(Sparse([1, 2], 1), [1, 2], cancellationToken: token),
            (regressor, token) => TextPipeline.Start(Transforms.CountWords()).Then(regressor)
                .Fit(["a", "a a"], [1, 2], cancellationToken: token),
        ];
        foreach (var fit in fits)
        {
            using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
            var regressor = new RecordingRegressor(source.Cancel);
            Assert.Throws<OperationCanceledException>(() => fit(regressor, source.Token));
            Assert.NotNull(regressor.Model);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void AWrongDestinationLengthFailsBeforeTheModelWrites(int length)
    {
        // This model does not check the length itself.
        var x = Sparse([1, 2], 1);
        var fitted = SparsePipeline.Start(Transforms.ScaleSparse()).Then(new RecordingRegressor())
            .Fit(x, [1, 2], cancellationToken: Token);
        var destination = new double[length];
        Array.Fill(destination, -1);
        Assert.Throws<ArgumentException>("destination", () => fitted.PredictInto(x, destination));
        Assert.All(destination, value => Assert.Equal(-1, value));
        Assert.Throws<ArgumentNullException>("features", () => fitted.PredictInto(null!, destination));
    }

    [Fact]
    public void InvalidFeaturesSayWhatIsWrong()
    {
        var plan = Transforms.ScaleSparse();
        Assert.Throws<ArgumentNullException>("features", () => plan.Fit(null!));
        Assert.Throws<ArgumentException>("features", () => plan.Fit(SparseMatrix.FromCompressedRows<double>(0, 2, [0], [], [])));
        Assert.Throws<ArgumentException>("features", () => plan.Fit(SparseMatrix.FromCompressedRows<double>(1, 0, [0, 0], [], [])));
        var error = Assert.Throws<ArgumentException>("features", () => plan.Fit(Sparse([1, 2, 3, double.NaN], 2)));
        Assert.Contains("row 1, column 1", error.Message, StringComparison.Ordinal);

        var fitted = plan.Fit(Sparse([0, 1, 0.5, 0], 2));
        Assert.Throws<ArgumentNullException>("features", () => fitted.Transform(null!));
        Assert.Throws<ArgumentException>("features", () => fitted.Transform(Sparse([1, 2, 3], 3)));
        Assert.Throws<ArgumentException>("features", () => fitted.Transform(Sparse([1, double.PositiveInfinity], 2)));
        var overflow = Assert.Throws<OverflowException>(() => fitted.Transform(Sparse([1, 1, double.MaxValue, 0], 2)));
        Assert.Contains("row 1, column 0", overflow.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void InvalidPipelineArgumentsFailBeforeAFit()
    {
        var regressor = new RecordingRegressor();
        Assert.Throws<ArgumentNullException>("transform", () => SparsePipeline.Start(null!));
        var start = SparsePipeline.Start(Transforms.ScaleSparse());
        Assert.Throws<ArgumentNullException>("regressor", () => start.Then<SumModel>(null!));
        var plan = start.Then(regressor);
        var x = Sparse([1, 2], 1);
        Assert.Throws<ArgumentNullException>("features", () => plan.Fit(null!, [1, 2], cancellationToken: Token));
        Assert.Throws<ArgumentException>("targets", () => plan.Fit(x, [1], cancellationToken: Token));
        Assert.Throws<ArgumentException>("targets", () => plan.Fit(x, [1, double.NaN], cancellationToken: Token));
        Assert.Throws<ArgumentException>("features", () => plan.Fit(Sparse([1, double.NaN], 1), [1, 2], cancellationToken: Token));
        Assert.Throws<ArgumentOutOfRangeException>(() => plan.Fit(x, [1, 2], new() { MaxDegreeOfParallelism = 0 }, Token));
        Assert.Throws<OperationCanceledException>(() => plan.Fit(x, [1, 2], cancellationToken: new(canceled: true)));
        Assert.Null(regressor.Features);

        var fitted = Plan(Regressors.SparseRidge(1)).Fit(x, [1, 2], cancellationToken: Token);
        Assert.Throws<ArgumentNullException>("features", () => fitted.Predict(null!));
        Assert.Throws<ArgumentException>("features", () => fitted.Predict(Sparse([1, 2], 2)));
        Assert.Throws<ArgumentException>("destination", () => fitted.PredictInto(x, new double[1]));
    }

    private static SparseRegressionPipeline<SparseRidgeRegressionModel> Plan(SparseRidgeRegressor regressor) =>
        SparsePipeline.Start(Transforms.ScaleSparse()).Then(regressor);

    private static (SparseMatrix<double> Features, double[] Targets, JsonElement Problem) Load(string name)
    {
        var problem = ReferenceFile.Find(s_problems, name);
        var targets = ReferenceFile.Doubles(problem.GetProperty("targets"));
        var features = SparseMatrix.FromCompressedRows<double>(targets.Length, problem.GetProperty("columns").GetInt32(),
            Integers("offsets"), Integers("indices"), ReferenceFile.Doubles(problem.GetProperty("values")));
        return (features, targets, problem);

        int[] Integers(string property) =>
            [.. problem.GetProperty(property).EnumerateArray().Select(value => value.GetInt32())];
    }

    private static SparseMatrix<double> Sparse(double[] dense, int columns) =>
        SparseMatrix.FromDense(new ReadOnlyTensorSpan<double>(dense, [dense.Length / columns, columns]));

    private static SparseMatrix<double> StoreEveryValue(double[] dense, int columns)
    {
        var rows = dense.Length / columns;
        return SparseMatrix.FromCompressedRows<double>(rows, columns, [.. Enumerable.Range(0, rows + 1).Select(row => row * columns)],
            [.. Enumerable.Range(0, dense.Length).Select(k => k % columns)], dense);
    }

    private static double[] Dense(SparseMatrix<double> features) =>
        [.. from row in Enumerable.Range(0, features.RowCount)
            from column in Enumerable.Range(0, features.ColumnCount)
            select features[row, column]];

    private static void AssertClose(ReadOnlySpan<double> expected, ReadOnlySpan<double> actual, double relative)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], actual[i], Math.Abs(expected[i]) * relative);
        }
    }

    private sealed class RecordingRegressor(Action? afterFit = null) : ISparseRegressor<SumModel>
    {
        public SumModel? Model { get; private set; }

        public SparseMatrix<double>? Features { get; private set; }

        public double[]? Targets { get; private set; }

        public FitOptions? Options { get; private set; }

        public CancellationToken Token { get; private set; }

        public SumModel Fit(SparseMatrix<double> features, ReadOnlySpan<double> targets, FitOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            (Features, Targets, Options, Token) = (features, targets.ToArray(), options, cancellationToken);
            Model = new(features.ColumnCount);
            afterFit?.Invoke();
            return Model;
        }
    }

    private sealed class SumModel(int featureCount) : ISparseRegressionModel
    {
        public int FeatureCount => featureCount;

        public double[] Predict(SparseMatrix<double> features)
        {
            var output = new double[features.RowCount];
            PredictInto(features, output);
            return output;
        }

        public void PredictInto(SparseMatrix<double> features, Span<double> destination)
        {
            for (var row = 0; row < destination.Length; row++)
            {
                destination[row] = TensorPrimitives.Sum(features.RowValues(row));
            }
        }
    }
}
