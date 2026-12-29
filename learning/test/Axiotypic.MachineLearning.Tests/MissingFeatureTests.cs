// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

public sealed class MissingFeatureTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void MissingFeaturesGiveTheSamePredictionsAsFittingEachFoldByHand(int workers)
    {
        double[] x = [double.NaN, 1, 2, double.NaN, double.NaN, 3, 4];
        double[] y = [2, 10, 20, 4, 8, 30, 40];
        int[] assignments = [2, 2, 1, 1, 0, 0, -1];
        var split = Splits.FromAssignments(assignments);
        var plan = new TwoMeansRegressor();
        var options = new FitOptions { Seed = 42, MaxDegreeOfParallelism = workers };
        var report = Validation.CrossValidate(plan, Column(x), y, split, options, Token);
        var kept = Validation.CrossValidateWithModels(plan, Column(x), y, split, options, Token);

        // The last row trains every model. The first row gets (4 + 8) / 2 and the second (20 + 30 + 40) / 3.
        Assert.Equal(6, report.Predictions[0]);
        Assert.Equal(30, report.Predictions[1]);
        Assert.True(double.IsNaN(report.Predictions[^1]));
        Assert.IsType<CrossValidationResult>(report);
        Assert.Equal(report.Predictions, kept.Predictions);
        Assert.Equal(report.FoldScores, kept.FoldScores);
        Assert.Equal(report.PooledScore, kept.PooledScore);
        Assert.Equal(split.Folds, kept.FoldModels.Count);
        Assert.Equal<double>([3, 5, 6], kept.FoldModels.Select(model => model.MissingMean));
        var list = Assert.IsAssignableFrom<IList<TwoMeansModel>>(kept.FoldModels);
        Assert.Throws<NotSupportedException>(() => list[0] = list[1]);
        for (var fold = 0; fold < split.Folds; fold++)
        {
            var training = Column([.. x.Where((_, row) => assignments[row] != fold)]);
            var model = plan.Fit(training, [.. y.Where((_, row) => assignments[row] != fold)], cancellationToken: Token);
            var heldOut = Column([.. x.Where((_, row) => assignments[row] == fold)]);
            var expected = model.Predict(heldOut);
            var actual = kept.Predictions.Where((_, row) => assignments[row] == fold).Select(BitConverter.DoubleToInt64Bits);
            Assert.Equal(expected.Select(BitConverter.DoubleToInt64Bits), actual);
            var replay = kept.FoldModels[fold].Predict(heldOut);
            Assert.Equal(actual, replay.Select(BitConverter.DoubleToInt64Bits));
        }
    }

    [Fact]
    public void StandardizationAndTheBuiltInRegressorsStillRequireFiniteFeatures()
    {
        var pipeline = Pipeline.Start(Transforms.Standardize());
        var x = Tensor.Create<double>([1, 2, 3, 4, 5, double.NaN, 7, 8], [4, 2]);
        double[] y = [1, 2, 3, 4];
        IRegressor<IRegressionModel>[] regressors =
            [Regressors.Mean(), Regressors.OrdinaryLeastSquares(), Regressors.Ridge(1)];
        foreach (var regressor in regressors)
        {
            Check(regressor);
            Check(pipeline.Then(regressor));
        }

        Check(pipeline.Then(new TwoMeansRegressor()));

        void Check(IRegressor<IRegressionModel> plan)
        {
            Assert.False(plan.AcceptsMissingFeatures);
            var fit = Assert.Throws<ArgumentException>("features", () => plan.Fit(x, y, cancellationToken: Token));
            var validation = Assert.Throws<ArgumentException>("features",
                () => Validation.CrossValidate(plan, x, y, Splits.KFold(2), Token));
            Assert.StartsWith("Feature at row 2, column 1 must be finite.", fit.Message, StringComparison.Ordinal);
            Assert.Equal(fit.Message, validation.Message);
        }
    }

    [Theory]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void AnInfiniteFeatureOrNonfiniteTargetAlwaysNamesTheSourceRow(double infinity)
    {
        var x = Tensor.Create<double>([0, 1, 2, 3, 4, infinity], [3, 2]);
        var split = Splits.FromAssignments([0, 0, -1]);
        IRegressor<IRegressionModel>[] plans =
            [Regressors.Mean(), Regressors.OrdinaryLeastSquares(), Regressors.Ridge(1), new TwoMeansRegressor()];
        foreach (var plan in plans)
        {
            var error = Assert.Throws<ArgumentException>("features",
                () => Validation.CrossValidate(plan, x, [1, 2, 3], split, Token));
            Assert.StartsWith("Feature at row 2, column 1 must be finite.", error.Message, StringComparison.Ordinal);
            foreach (var bad in new[] { double.NaN, infinity })
            {
                error = Assert.Throws<ArgumentException>("targets",
                    () => Validation.CrossValidateWithModels(plan, Column([1, 2, 3]), [1, 2, bad], split, Token));
                Assert.StartsWith("Target at row 2 must be finite.", error.Message, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void AStoredNaNIsMissingButAnUnstoredEntryIsZero()
    {
        var plan = new TwoMeansRegressor();
        var x = SparseMatrix.FromDense(new ReadOnlyTensorSpan<double>([double.NaN, 0, 2, double.NaN], [4, 1]));
        double[] y = [2, 10, 20, 4];
        var split = Splits.KFold(2, shuffle: false);
        var report = Validation.CrossValidateWithModels(plan, x, y, split, Token);
        Assert.Equal<double>([4, 20, 10, 2], report.Predictions);
        Assert.Equal(4, report.FoldModels[0].MissingMean);

        var pipeline = SparsePipeline.Start(Transforms.ScaleSparse()).Then(plan);
        Assert.Throws<ArgumentException>("features", () => Validation.CrossValidate(pipeline, x, y, split, Token));
        Assert.Throws<ArgumentException>("targets", () => Validation.CrossValidate(plan, x, [2, 10, 20, double.NaN], split, Token));
        var invalid = SparseMatrix.FromDense(new ReadOnlyTensorSpan<double>([double.NaN, 0, 2, double.PositiveInfinity], [4, 1]));
        var error = Assert.Throws<ArgumentException>("features", () => Validation.CrossValidate(plan, invalid, y, split, Token));
        Assert.Contains("row 3, column 0", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AModelThatAcceptsMissingFeaturesChecksInfinitiesAndOverlapBeforeWriting()
    {
        var plan = new TwoMeansRegressor();
        var training = Tensor.Create<float>([1, float.NaN], [2, 1]);
        int[] targets = [2, 4];
        var model = plan.FitNumeric(training, targets, cancellationToken: Token);
        Assert.Equal([2, 4], model.Predict(training));
        double[] output = [0, 0];
        model.PredictInto(training.AsReadOnlyTensorSpan(), output);
        Assert.Equal([2, 4], output);

        // The first infinity is padding. The missing feature must not hide the infinity in the second row.
        double[] values = [double.NaN, double.PositiveInfinity, double.NegativeInfinity];
        var x = Tensor.Create(values, [2, 1], [2, 0]);
        var error = Assert.Throws<ArgumentException>("features", () => model.PredictInto(x.AsReadOnlyTensorSpan(), output));
        Assert.Contains("row 1, column 0", error.Message, StringComparison.Ordinal);
        Assert.Equal([2, 4], output);
        Assert.Throws<ArgumentException>("features", () => model.Predict(x));
        Assert.Throws<ArgumentException>("features", () => plan.Fit(x, [1, 2], cancellationToken: Token));
        values[2] = 1;
        Assert.Equal([4, 2], model.Predict(x));
        Assert.Throws<ArgumentException>("destination", () => model.PredictInto(x.AsReadOnlyTensorSpan(), values.AsSpan(0, 2)));
        Assert.True(double.IsNaN(values[0]));
    }

    private static Tensor<double> Column(double[] values) => Tensor.Create(values, [values.Length, 1]);

    private static Tensor<double> FirstColumn(SparseMatrix<double> features) =>
        Column([.. Enumerable.Range(0, features.RowCount).Select(row => features[row, 0])]);

    // Learn a separate target mean for rows with and without a value in the first column.
    private sealed class TwoMeansRegressor : Regressor<TwoMeansModel>, ISparseRegressor<TwoMeansModel>
    {
        public override bool AcceptsMissingFeatures => true;

        public TwoMeansModel Fit(SparseMatrix<double> features, ReadOnlySpan<double> targets, FitOptions? options = null,
            CancellationToken cancellationToken = default) =>
            FitSpan(FirstColumn(features).AsReadOnlyTensorSpan(), targets, options, cancellationToken);

        protected override TwoMeansModel FitCore(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets,
            FitOptions options, CancellationToken cancellationToken)
        {
            var missing = 0;
            double missingSum = 0, observedSum = 0;
            for (var row = 0; row < targets.Length; row++)
            {
                if (double.IsNaN(features[row, 0]))
                {
                    missing++;
                    missingSum += targets[row];
                }
                else
                {
                    observedSum += targets[row];
                }
            }

            return new(missingSum / missing, observedSum / (targets.Length - missing));
        }
    }

    private sealed class TwoMeansModel(double missingMean, double observedMean) : RegressionModel(1), ISparseRegressionModel
    {
        public override bool AcceptsMissingFeatures => true;

        public double MissingMean => missingMean;

        public double[] Predict(SparseMatrix<double> features) => Predict(FirstColumn(features));

        public void PredictInto(SparseMatrix<double> features, Span<double> destination) =>
            PredictInto(FirstColumn(features).AsReadOnlyTensorSpan(), destination);

        protected override void PredictCore(in ReadOnlyTensorSpan<double> features, Span<double> destination)
        {
            for (var row = 0; row < destination.Length; row++)
            {
                destination[row] = double.IsNaN(features[row, 0]) ? MissingMean : observedMean;
            }
        }
    }
}
