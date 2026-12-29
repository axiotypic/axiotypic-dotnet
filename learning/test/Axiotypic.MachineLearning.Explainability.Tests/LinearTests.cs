// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning.Explainability;

public sealed class LinearTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void AGroupKeepsTheRemainderOfProductsWithSubnormalSlopes()
    {
        // Both slopes are 3 times the smallest subnormal, to within the tolerance. The two columns
        // cancel except for one unit in the last place at 2^600, or 2^548.
        var large = Math.ScaleB(1, 600);
        var y = Math.ScaleB(3, -474);
        var x = Tensor.Create<double>([large, 0, -large, 0, 0, large, 0, -large], [4, 2]);
        var model = Regressors.Ridge(1).Fit(x, [y, -y, y, -y], cancellationToken: Token);
        var reference = Tensor.Create<double>([0, 0], [1, 2]);
        var rows = Tensor.Create<double>([Math.BitIncrement(large), -large], [1, 2]);
        var result = Shap.Linear(model, reference, rows, [[0, 1]], cancellationToken: Token);
        Assert.Equal(3, Math.ScaleB(result.Values[0, 0], 526), 1e-12);
    }

    [Fact]
    public void LeastSquaresSplitsTheChangeFromFourToThirteen()
    {
        // Fit f(x, y) = 5 + 2x - 3y on four corners. The reference is a different population.
        var training = Tensor.Create<double>([0, 0, 0, 2, 2, 0, 2, 2], [4, 2]);
        var model = Regressors.OrdinaryLeastSquares().Fit(training, [5, -1, 9, 3], cancellationToken: Token);
        var reference = Tensor.Create<double>([0, 0, 2, 2], [2, 2]);
        var rows = Tensor.Create<double>([4, 0], [1, 2]);
        var result = Shap.Linear(model, reference, rows, cancellationToken: Token);
        Assert.Equal(4, result.BaseValue, 1e-12);
        Assert.Equal(6, result.Values[0, 0], 1e-12);
        Assert.Equal(3, result.Values[0, 1], 1e-12);
        Assert.Equal(13, result.Predictions[0], 1e-12);
        Check(Shap.Exact(model, reference, rows, cancellationToken: Token), result);
    }

    [Fact]
    public void AReferenceMeanBetweenAdjacentDoublesKeepsItsRemainder()
    {
        // At 2^53 the next representable number is two units away. The mean is one unit above the origin.
        var a = Math.ScaleB(1, 53);
        var x = Tensor.Create<double>([a, a + 2, a + 4, a + 6], [4, 1]);
        double[] y = [0, 2, 4, 6];
        var reference = Tensor.Create<double>([a, a + 2], [2, 1]);
        var rows = Tensor.Create<double>([a + 4, a], [2, 1]);
        var estimator = Regressors.OrdinaryLeastSquares();
        var standard = Pipeline.Start(Transforms.Standardize());
        IRegressionModel[] models =
        [
            estimator.Fit(x, y, cancellationToken: Token),
            standard.Then(estimator).Fit(x, y, cancellationToken: Token),
        ];

        foreach (var model in models)
        {
            var result = Shap.Linear(model, reference, rows, cancellationToken: Token);
            Assert.Equal(1, result.BaseValue, 1e-12);
            Assert.Equal(3, result.Values[0, 0], 1e-12);
            Assert.Equal(-1, result.Values[1, 0], 1e-12);
            Check(Shap.Exact(model, reference, rows, cancellationToken: Token), result);
        }
    }

    [Theory]
    [InlineData(-600, 1.0)]
    [InlineData(-460, 1.0000152587890625)]
    public void SlopesThatLosePrecisionStillContributeIndividuallyAndInGroups(int exponent, double factor)
    {
        // The orthogonal columns give slopes small/large and twice that, to within the tolerance even
        // with a unit penalty. They round to zero or lose the 2^-16 part of the significand.
        var large = Math.ScaleB(1, 600);
        var small = Math.ScaleB(factor, exponent);
        var x = Tensor.Create<double>([large, 0, -large, 0, 0, large, 0, -large], [4, 2]);
        double[] y = [small, -small, 2 * small, -2 * small];
        var reference = Tensor.Create<double>([0, 0], [1, 2]);
        var rows = Tensor.Create<double>([large, -large], [1, 2]);
        IRegressionModel[] models =
        [
            Regressors.OrdinaryLeastSquares().Fit(x, y, cancellationToken: Token),
            Regressors.Ridge(1).Fit(x, y, cancellationToken: Token),
        ];

        foreach (var model in models)
        {
            var result = Shap.Linear(model, reference, rows, cancellationToken: Token);
            Assert.Equal(-1, result.Predictions[0] / small, 1e-12);
            Assert.Equal(1, result.Values[0, 0] / small, 1e-12);
            Assert.Equal(-2, result.Values[0, 1] / small, 1e-12);
            var grouped = Shap.Linear(model, reference, rows, [[1, 0]], cancellationToken: Token);
            Assert.Equal(-1, grouped.Values[0, 0] / small, 1e-12);
        }
    }

    [Fact]
    public void RidgeAndItsSavedPipelineUseTheSameGroupsAndConstantColumnAsEnumeration()
    {
        var x = Tensor.Create<double>([8, 1, 7, 8, 7, 7, 12, 1, 7, 12, 7, 7], [4, 3]);
        double[] y = [2, 4, 5, 15];
        var estimator = Regressors.Ridge(1);
        var pipeline = Pipeline.Start(Transforms.Standardize()).Then(estimator).Fit(x, y, cancellationToken: Token);
        using var stream = new MemoryStream();
        pipeline.Save(stream);
        stream.Position = 0;
        IRegressionModel[] models =
        [
            estimator.Fit(x, y, cancellationToken: Token),
            pipeline,
            Pipeline.Load<IRegressionModel>(stream),
        ];

        // The reference has different means and scales from training. The NaNs are in unused storage.
        var reference = Tensor.Create<double>([4, 9, 8, double.NaN, 2, 2, 8, double.NaN, 7, 7, 7], [3, 3], [1, 4]);
        var rows = Tensor.Create<double>([13, 4, 7, double.NaN, 12, 2, 7], [2, 3], [4, 1]);
        int[][] groups = [[2], [1, 0]];
        foreach (var model in models)
        {
            var result = Shap.Linear(model, reference, rows, cancellationToken: Token);
            Assert.Equal(0, result.Values[0, 2]);
            Check(Shap.Exact(model, reference, rows, cancellationToken: Token), result);
            var grouped = Shap.Linear(model, reference, rows, groups, cancellationToken: Token);
            Check(Shap.Exact(model, reference, rows, groups, cancellationToken: Token), grouped);
            Assert.Equal(result.Values[0, 0] + result.Values[0, 1], grouped.Values[0, 1], 1e-12);
        }
    }

    [Fact]
    public void LogisticRegressionUsesTheFittedPositiveLabelAndOnlyExplainsLogOdds()
    {
        var x = Tensor.Create<double>([8, 1, 8, 7, 12, 1, 12, 7], [4, 2]);
        double[] y = [2, 7, 7, 7];
        var estimator = Classifiers.Logistic(1, new LabelRule(positiveLabel: 2, negativeLabel: 7, threshold: 0.9));
        var pipeline = Pipeline.Start(Transforms.Standardize()).Then(estimator).Fit(x, y, cancellationToken: Token);
        using var stream = new MemoryStream();
        pipeline.Save(stream);
        stream.Position = 0;
        IBinaryClassificationModel[] models =
        [
            estimator.Fit(x, y, cancellationToken: Token),
            pipeline,
            Pipeline.LoadClassifier<IBinaryClassificationModel>(stream),
        ];
        var reference = Tensor.Create<double>([9, 5, 13, 4, 8, 1], [3, 2]);
        var rows = Tensor.Create<double>([12, 7, 6, 1], [2, 2]);
        foreach (var model in models)
        {
            var result = Shap.LinearBinary(model, reference, rows, ShapOutput.LogOdds, cancellationToken: Token);
            Assert.Equal(2, result.PositiveLabel);
            Assert.Equal(ShapOutput.LogOdds, result.Output);
            Check(Shap.ExactBinary(model, reference, rows, ShapOutput.LogOdds, cancellationToken: Token), result);
            int[][] groups = [[1, 0]];
            Check(Shap.ExactBinary(model, reference, rows, ShapOutput.LogOdds, groups, cancellationToken: Token),
                Shap.LinearBinary(model, reference, rows, ShapOutput.LogOdds, groups, cancellationToken: Token));
            Assert.Throws<ArgumentOutOfRangeException>("output", () =>
                Shap.LinearBinary(model, reference, rows, ShapOutput.Probability, cancellationToken: Token));
        }
    }

    [Fact]
    public void AChangeOfReferenceDoesNotRefitTheStandardizerOrLoseSubnormalScales()
    {
        var tiny = double.Epsilon;
        var training = Tensor.Create<double>([0, tiny, 2 * tiny, 3 * tiny], [4, 1]);
        var model = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(1))
            .Fit(training, [2, 4, 6, 8], cancellationToken: Token);
        var reference = Tensor.Create<double>([0, tiny], [2, 1]);
        var rows = Tensor.Create<double>([3 * tiny], [1, 1]);
        var result = Shap.Linear(model, reference, rows, cancellationToken: Token);
        Assert.Equal(4, result.Values[0, 0], 1e-12);
        Check(Shap.Exact(model, reference, rows, cancellationToken: Token), result);
    }

    [Fact]
    public void WideRidgeScoresEachRowOnceAndKeepsColumnsBeyondTheMaskWidthDistinct()
    {
        const int width = 128;
        var x = Tensor.Create<double>([.. new double[width], .. Enumerable.Repeat(1.0, width)], [2, width]);
        var model = Regressors.Ridge(1).Fit(x, [0, 2], cancellationToken: Token);
        var rows = Tensor.Create(new double[width], [1, width]);
        rows[0, 127] = 1;
        Assert.Throws<NotSupportedException>(() => Shap.Exact(model, x, rows, cancellationToken: Token));
        var result = Shap.Linear(model, x, rows, cancellationToken: Token);
        Assert.Equal(width, result.InputCount);
        Assert.Equal(3, result.EvaluationCount);
        Assert.Equal(2, result.BatchCount);
        // Every slope is 2 / (width + 2) by symmetry of this two-row fit.
        Assert.Equal(-1.0 / (width + 2), result.Values[0, 31], 1e-12);
        Assert.Equal(1.0 / (width + 2), result.Values[0, 127], 1e-12);
        Assert.Equal(model.Predict(rows)[0], result.BaseValue + result.GetValues(0).ToArray().Sum(), 1e-12);
    }

    [Fact]
    public void UnsupportedModelsAndScalesFailBeforeScoring()
    {
        var x = Tensor.Create<double>([0, 1], [2, 1]);
        var regressor = new TestRegressor(1, _ => throw new InvalidOperationException());
        Assert.Throws<NotSupportedException>(() => Shap.Linear(regressor, x, x, cancellationToken: Token));
        Assert.Empty(regressor.Batches);
        var classifier = new UnscorableClassifier();
        Assert.Throws<NotSupportedException>(() =>
            Shap.LinearBinary(classifier, x, x, ShapOutput.LogOdds, cancellationToken: Token));
        Assert.Throws<ArgumentOutOfRangeException>("output", () =>
            Shap.LinearBinary(classifier, x, x, ShapOutput.Probability, cancellationToken: Token));
    }

    [Fact]
    public void BothMatricesRespectTheBatchLimitAndShareTheEvaluationBudget()
    {
        var x = Tensor.Create<double>([2, 3, 4], [3, 1]);
        var rows = Tensor.Create<double>([0, 1, 2, 3, 4], [5, 1]);
        var model = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(2))
            .Fit(x, [2, -1, 7], cancellationToken: Token);
        var limits = new ShapLimits { MaxBatchRows = 2, MaxEvaluations = 8 };
        var result = Shap.Linear(model, x, rows, limits: limits, cancellationToken: Token);
        Assert.Equal(8, result.EvaluationCount);
        Assert.Equal(5, result.BatchCount);
        Check(Shap.Exact(model, x, rows, cancellationToken: Token), result);
        Assert.Throws<NotSupportedException>(() =>
            Shap.Linear(model, x, rows, limits: limits with { MaxEvaluations = 7 }, cancellationToken: Token));
        Assert.Throws<NotSupportedException>(() =>
            Shap.Linear(model, x, rows, limits: limits with { MaxBytes = 1 }, cancellationToken: Token));
        Assert.Throws<ArgumentException>("groups", () =>
            Shap.Linear(model, x, rows, [[0, 0]], cancellationToken: Token));
        using var canceled = CancellationTokenSource.CreateLinkedTokenSource(Token);
        canceled.Cancel();
        Assert.Throws<OperationCanceledException>(() =>
            Shap.Linear(model, x, rows, cancellationToken: canceled.Token));
    }

    [Fact]
    public void AnOverflowingDifferenceCanStillHaveAFiniteContribution()
    {
        var x = Tensor.Create<double>([-1, 0, 1], [3, 1]);
        var model = Regressors.OrdinaryLeastSquares().Fit(x, [-0.25, 0, 0.25], cancellationToken: Token);
        var reference = Tensor.Create<double>([-double.MaxValue, -double.MaxValue], [2, 1]);
        var rows = Tensor.Create<double>([double.MaxValue], [1, 1]);
        var result = Shap.Linear(model, reference, rows, cancellationToken: Token);
        Assert.Equal(0.5, result.Values[0, 0] / double.MaxValue, 1e-12);
        Assert.Equal(0.25, (result.BaseValue + result.Values[0, 0]) / double.MaxValue, 1e-12);
    }

    [Fact]
    public void AGroupUsesTheRidgeSolutionBeforeItsSlopesWereRounded()
    {
        // The slopes are 2 and 2/3. Multiplying the rounded second slope by a large value
        // leaves an error much larger than the entire change from the reference.
        var x = Tensor.Create<double>([-1, 0, 1, 0, 0, -1, 0, 1], [4, 2]);
        var model = Regressors.Ridge(1).Fit(x, [-3, 3, -1, 1], cancellationToken: Token);
        var large = Math.ScaleB(1, 100);
        var reference = Tensor.Create<double>([1, 0], [1, 2]);
        var rows = Tensor.Create<double>([large, -3 * large], [1, 2]);
        int[][] groups = [[0, 1]];
        var result = Shap.Linear(model, reference, rows, groups, cancellationToken: Token);
        Assert.Equal(-2, result.Values[0, 0]);
        Check(Shap.Exact(model, reference, rows, groups, cancellationToken: Token), result);
    }

    [Fact]
    public void AGroupKeepsASmallEffectBetweenTwoLargeOpposingEffects()
    {
        var x = Tensor.Create<double>([0, 0, 0, 1, 1, 1], [2, 3]);
        // With three identical columns the fitted slopes are all one and the intercept is one.
        var model = Regressors.Ridge(1).Fit(x, [0, 5], cancellationToken: Token);
        var reference = Tensor.Create<double>([0, 0, 0], [1, 3]);
        var rows = Tensor.Create<double>([1e20, 3, -1e20], [1, 3]);
        int[][] groups = [[0, 1, 2]];
        var result = Shap.Linear(model, reference, rows, groups, cancellationToken: Token);
        Assert.Equal(3, result.Values[0, 0], 1e-12);
        Check(Shap.Exact(model, reference, rows, groups, cancellationToken: Token), result);
    }

    [Theory]
    [InlineData(1.0, 1e20)]
    [InlineData(2.0, double.MaxValue)]
    public void OpposingColumnsKeepTheReferenceOffsetWithinAGroup(double slope, double value)
    {
        // The first change loses a unit when rounded. Its product with the slope can even overflow.
        var x = Tensor.Create<double>([0, 0, 0, 1, 1, 1], [2, 3]);
        var model = Regressors.Ridge(1).Fit(x, [0, 5 * slope], cancellationToken: Token);
        var reference = Tensor.Create<double>([1, 0, 0], [1, 3]);
        var rows = Tensor.Create<double>([value, 3, -value], [1, 3]);
        int[][] groups = [[0, 2], [1]];
        var exact = Shap.Exact(model, reference, rows, groups, cancellationToken: Token);
        Assert.Equal(-slope, exact.Values[0, 0], 1e-12);
        var result = Shap.Linear(model, reference, rows, groups, cancellationToken: Token);
        Check(exact, result);
    }

    [Fact]
    public void InfiniteLogOddsIdentifyTheOriginalQueryAcrossBatches()
    {
        var x = Tensor.Create<double>([-1, 1], [2, 1]);
        var model = Classifiers.Logistic(1e-9).Fit(x, [0, 1], cancellationToken: Token);
        var rows = Tensor.Create<double>([1, 2, 1e308], [3, 1]);
        var error = Assert.Throws<ArithmeticException>(() => Shap.LinearBinary(model, x, rows, ShapOutput.LogOdds,
            limits: new ShapLimits { MaxBatchRows = 2 }, cancellationToken: Token));
        Assert.Contains("query row 2", error.Message, StringComparison.Ordinal);
    }

    private sealed class UnscorableClassifier() : BinaryClassificationModel(1, new LabelRule())
    {
        protected override void PredictLogOddsCore(in ReadOnlyTensorSpan<double> features, Span<double> destination) =>
            throw new InvalidOperationException("Unsupported classifiers must be rejected before scoring.");
    }

    private static void Check(ShapResult expected, ShapResult actual)
    {
        Assert.Equal(ShapMethod.Linear, actual.Method);
        Assert.Equal(expected.Output, actual.Output);
        Assert.Equal(expected.PositiveLabel, actual.PositiveLabel);
        Assert.Equal(expected.ReferenceCount, actual.ReferenceCount);
        Assert.Equal(expected.InputCount, actual.InputCount);
        Assert.Equal(expected.Predictions.Length, actual.Predictions.Length);
        Assert.Equal(expected.ReferenceCount + expected.Predictions.Length, actual.EvaluationCount);
        Assert.Equal(expected.BaseValue, actual.BaseValue, 1e-12);
        for (var input = 0; input < actual.InputCount; input++)
        {
            Assert.Equal<int>(expected.GetColumns(input), actual.GetColumns(input));
        }

        for (var row = 0; row < actual.Predictions.Length; row++)
        {
            Assert.Equal(expected.Predictions[row], actual.Predictions[row], 1e-12);
            var sum = actual.BaseValue;
            for (var input = 0; input < actual.InputCount; input++)
            {
                Assert.Equal(expected.Values[row, input], actual.Values[row, input], 1e-12);
                sum += actual.Values[row, input];
            }

            Assert.Equal(actual.Predictions[row], sum, 1e-12);
        }
    }
}
