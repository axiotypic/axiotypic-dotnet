// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.MachineLearning;

public sealed class PlanSelectionTests
{
    // The examples solved by hand use constant predictions, which need no features.
    private static readonly Tensor<double> s_none = Column([0, 0, 0, 0]);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(null, 1)]
    [InlineData(null, 3)]
    [InlineData(42UL, 1)]
    [InlineData(42UL, 3)]
    public void DenseScoresAndTheModelEqualThoseOfSeparateRuns(ulong? seed, int workers)
    {
        var (x, _, y) = Data();
        RidgeRegressor[] plans = [Regressors.Ridge(0.1), Regressors.Ridge(1), Regressors.Ridge(10)];
        foreach (var split in SplitsToTry())
        {
            // The type of the model comes from the plans, so its slopes need no cast.
            var selection = Validation.SelectBest(plans, x, y, split, Metrics.RootMeanSquaredError, BestScore.Smallest,
                options: new() { Seed = seed, MaxDegreeOfParallelism = workers }, cancellationToken: Token);
            var options = new FitOptions { Seed = selection.Seed };
            CheckScores(selection, seed,
                [.. plans.Select(plan => Validation.CrossValidate(plan, x, y, split, options, Token))]);
            var model = plans[selection.BestIndex].Fit(x, y, options, Token);
            Assert.Equal(Bits([model.Intercept, .. model.Slopes]), Bits([selection.Model.Intercept, .. selection.Model.Slopes]));
        }
    }

    [Theory]
    [InlineData(null, 1)]
    [InlineData(null, 3)]
    [InlineData(42UL, 1)]
    [InlineData(42UL, 3)]
    public void SparseScoresAndTheModelEqualThoseOfSeparateRuns(ulong? seed, int workers)
    {
        var (_, x, y) = Data();
        SparseRidgeRegressor[] plans = [Regressors.SparseRidge(0.1), Regressors.SparseRidge(1), Regressors.SparseRidge(10)];
        foreach (var split in SplitsToTry())
        {
            var selection = Validation.SelectBest(plans, x, y, split, Metrics.RootMeanSquaredError, BestScore.Smallest,
                options: new() { Seed = seed, MaxDegreeOfParallelism = workers }, cancellationToken: Token);
            var options = new FitOptions { Seed = selection.Seed };
            CheckScores(selection, seed,
                [.. plans.Select(plan => Validation.CrossValidate(plan, x, y, split, options, Token))]);
            var model = plans[selection.BestIndex].Fit(x, y, options, Token);
            Assert.Equal(Bits([model.Intercept, .. model.Slopes]), Bits([selection.Model.Intercept, .. selection.Model.Slopes]));
        }
    }

    [Fact]
    public void PipelinesKeepTheirType()
    {
        var (dense, sparse, y) = Data();
        double[] penalties = [0.1, 1, 10];
        var split = Splits.KFold(4);
        var plans = penalties.Select(penalty => Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(penalty)));
        var selection = Validation.SelectBest([.. plans], dense, y, split, Metrics.MeanAbsoluteError, BestScore.Smallest,
            cancellationToken: Token);
        var expected = plans.ElementAt(selection.BestIndex).Fit(dense, y, cancellationToken: Token);
        Assert.Equal(expected.Standardizer.Scales, selection.Model.Standardizer.Scales);
        Assert.Equal(Bits([.. expected.Model.Slopes]), Bits([.. selection.Model.Model.Slopes]));

        var sparsePlans = penalties.Select(
            penalty => SparsePipeline.Start(Transforms.ScaleSparse()).Then(Regressors.SparseRidge(penalty))).ToList();
        var scaled = Validation.SelectBest(sparsePlans, sparse, y, split, Metrics.MeanAbsoluteError, BestScore.Smallest,
            cancellationToken: Token);
        var expectedScaled = sparsePlans[scaled.BestIndex].Fit(sparse, y, cancellationToken: Token);
        Assert.Equal(expectedScaled.Scaler.Scales, scaled.Model.Scaler.Scales);
        Assert.Equal(Bits([.. expectedScaled.Model.Slopes]), Bits([.. scaled.Model.Model.Slopes]));
    }

    [Fact]
    public void TheCallerSaysWhichScoreIsBest()
    {
        // The targets have the mean 3, and their squared distances from it sum to 26. Every prediction is the constant, so
        // the sums of squared errors are 26 + 4 × 7² = 222, 26 and 26 + 4 × 1² = 30.
        double[] y = [0, 1, 5, 6];
        ConstantRegressor[] plans = [new(10), new(3), new(4)];
        var split = Splits.KFold(2, shuffle: false);
        var error = Validation.SelectBest(plans, s_none, y, split, Metrics.RootMeanSquaredError, BestScore.Smallest,
            cancellationToken: Token);
        Assert.Equal(1, error.BestIndex);
        Assert.Equal(3, error.Model.Value);
        Assert.Equal([3, 3, 3, 3], error.Predictions);
        AssertClose([Math.Sqrt(222 / 4.0), Math.Sqrt(26 / 4.0), Math.Sqrt(30 / 4.0)], error.Scores);

        var share = Validation.SelectBest(plans, s_none, y, split, Metrics.RSquared, BestScore.Largest,
            cancellationToken: Token);
        Assert.Equal(1, share.BestIndex);
        AssertClose([1 - (222 / 26.0), 0, 1 - (30 / 26.0)], share.Scores);

        // The other direction picks the worst plan for each metric.
        Assert.Equal(0, Validation.SelectBest(plans, s_none, y, split, Metrics.RootMeanSquaredError, BestScore.Largest,
            cancellationToken: Token).BestIndex);
        Assert.Equal(0, Validation.SelectBest(plans, s_none, y, split, Metrics.RSquared, BestScore.Smallest,
            cancellationToken: Token).BestIndex);
    }

    [Fact]
    public void ThePooledScoreAndTheMeanOfTheFoldsCanFavorDifferentPlans()
    {
        // Fold 0 holds out one row with target 0, and fold 1 three rows with target 10. The constant 12 has fold errors 12
        // and 2, and 0 has 0 and 10. The means are 7 and 5, but the pooled errors are √(156/4) and √(300/4).
        double[] y = [0, 10, 10, 10];
        ConstantRegressor[] plans = [new(12), new(0)];
        var split = Splits.FromAssignments([0, 1, 1, 1]);
        var pooled = Validation.SelectBest(plans, s_none, y, split, Metrics.RootMeanSquaredError, BestScore.Smallest,
            cancellationToken: Token);
        var mean = Validation.SelectBest(plans, s_none, y, split, Metrics.RootMeanSquaredError, BestScore.Smallest,
            ComparedScore.MeanOfFolds, cancellationToken: Token);
        Assert.Equal((0, 1), (pooled.BestIndex, mean.BestIndex));
        Assert.Equal([12, 12, 12, 12], pooled.Predictions);
        Assert.Equal([0, 0, 0, 0], mean.Predictions);
        foreach (var selection in new[] { pooled, mean })
        {
            Assert.Equal([[12, 2], [0, 10]], selection.Scores.Select(scores => scores.FoldScores));
            Assert.Equal([7, 5], selection.Scores.Select(scores => scores.MeanFoldScore));
            AssertClose([Math.Sqrt(39), Math.Sqrt(75)], selection.Scores);
        }
    }

    [Theory]
    [InlineData(1, ComparedScore.Pooled, 0)]
    [InlineData(3, ComparedScore.Pooled, 0)]
    [InlineData(1, ComparedScore.MeanOfFolds, 1)]
    [InlineData(3, ComparedScore.MeanOfFolds, 1)]
    public void OnlyThePrimaryMeasureChoosesBetweenUnequalFolds(int workers, ComparedScore comparison, int expected)
    {
        ConstantRegressor[] plans = [new(12), new(0)];
        var scores = new ValidationScores(
            new ValidationScore("error", Metrics.RootMeanSquaredError, BestScore.Smallest, comparison),
            ValidationScore.MeanAbsoluteError, ValidationScore.RSquared);
        var result = Validation.SelectBest(scores, plans, s_none, [0, 10, 10, 10], Splits.FromAssignments([0, 1, 1, 1]),
            new FitOptions { Seed = 42, MaxDegreeOfParallelism = workers }, Token);
        Assert.Equal(expected, result.BestIndex);
        Assert.Equal([7, 5], result.Scores.Select(plan => plan.Metrics[0].MeanFoldScore));
        Assert.All(result.Scores, plan =>
        {
            Assert.Equal(scores.All, plan.Metrics.Select(m => m.Score));
            Assert.Equal([1, 3], plan.Metrics[0].FoldScores.Select(fold => fold.SampleCount));
            Assert.True(double.IsNaN(plan.Metrics[2].MeanFoldScore));
        });
    }

    [Theory]
    [InlineData(BestScore.Smallest, ComparedScore.Pooled, 0)]
    [InlineData(BestScore.Smallest, ComparedScore.MeanOfFolds, 1)]
    [InlineData(BestScore.Largest, ComparedScore.Pooled, 1)]
    [InlineData(BestScore.Largest, ComparedScore.MeanOfFolds, 0)]
    public void NestedSearchUsesTheRequestedComparisonForUnequalFolds(BestScore best, ComparedScore compared, int index)
    {
        ConstantRegressor[] plans = [new(12), new(0), new(0)];
        var result = Validation.EvaluateSelection(plans, Column([0, 0, 0, 0, 0]), [0, 10, 10, 10, 5],
            Splits.FromAssignments([-1, -1, -1, -1, 0]), _ => Splits.FromAssignments([0, 1, 1, 1]),
            Metrics.RootMeanSquaredError, best, compared, cancellationToken: Token);
        Assert.Equal(index, Assert.Single(result.Selections).BestIndex);
        Assert.Equal(index == 0 ? 7 : 5, result.Outer.PooledScore);
    }

    [Theory]
    [InlineData(BestScore.Smallest)]
    [InlineData(BestScore.Largest)]
    public void TheFirstOfTwoEqualPlansWins(BestScore best)
    {
        // The middle two plans are the same, and are the best for either direction.
        ConstantRegressor[] plans = [new(best == BestScore.Smallest ? 9 : 0), new(1), new(1), new(9)];
        double[] y = [1, 1, 1, 1];
        RegressionMetric metric = best == BestScore.Smallest ? Metrics.MeanAbsoluteError
            : (targets, predictions) => -Metrics.MeanAbsoluteError(targets, predictions);
        var selection = Validation.SelectBest(plans, s_none, y, Splits.KFold(2), metric, best, cancellationToken: Token);
        Assert.Equal(1, selection.BestIndex);
        Assert.Equal(selection.Scores[1].PooledScore, selection.Scores[2].PooledScore);

        // Only the first of them is fitted to all rows, after its two folds.
        Assert.Equal([2, 3, 2, 2], plans.Select(plan => plan.Fits));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void APlanThatCannotConvergeIsNamed(int workers)
    {
        var (_, x, y) = Data();
        SparseRidgeRegressor[] plans = [Regressors.SparseRidge(1), Regressors.SparseRidge(1e-6, 1e-10, maxIterations: 1)];
        var error = Assert.Throws<InvalidOperationException>(() => Validation.SelectBest(plans, x, y, Splits.KFold(4),
            Metrics.RootMeanSquaredError, BestScore.Smallest, options: new() { MaxDegreeOfParallelism = workers },
            cancellationToken: Token));
        Assert.StartsWith("The plan at index 1 failed on fold 0: ", error.Message, StringComparison.Ordinal);
        var cause = Assert.IsType<InvalidOperationException>(error.InnerException);
        Assert.Contains("did not reach its tolerance", cause.Message, StringComparison.Ordinal);
        Assert.EndsWith(cause.Message, error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void AScoreThatIsNotANumberNamesThePlanAndTheFold(int workers)
    {
        // Fold 1 holds out two equal targets, so its R² is undefined. The pooled R² is not.
        double[] y = [0, 1, 5, 5];
        ConstantRegressor[] plans = [new(1), new(2)];
        var options = new FitOptions { MaxDegreeOfParallelism = workers };
        var split = Splits.KFold(2, shuffle: false);
        Assert.False(double.IsNaN(Validation.CrossValidate(plans[0], s_none, y, split, Metrics.RSquared, options, Token)
            .PooledScore));
        var error = Assert.Throws<InvalidOperationException>(() => Validation.SelectBest(plans, s_none, y, split,
            Metrics.RSquared, BestScore.Largest, options: options, cancellationToken: Token));
        Assert.Equal("The score of the plan at index 0 is not a number on fold 1.", error.Message);

        // The metric fails only on the predictions of plan 1, then only on all four rows.
        error = Assert.Throws<InvalidOperationException>(() => Validation.SelectBest(plans, s_none, y, split,
            (_, predictions) => predictions[0] == 2 ? throw new FormatException("Bad.") : 0, BestScore.Smallest,
            options: options, cancellationToken: Token));
        Assert.Equal("The plan at index 1 failed on fold 0: Bad.", error.Message);
        Assert.IsType<FormatException>(error.InnerException);
        error = Assert.Throws<InvalidOperationException>(() => Validation.SelectBest(plans, s_none, y, split,
            (_, predictions) => predictions.Length == 4 ? double.NaN : 0, BestScore.Smallest, options: options,
            cancellationToken: Token));
        Assert.Equal("The score of the plan at index 0 is not a number on the held-out rows of all folds together.",
            error.Message);
    }

    [Fact]
    public void AnInfiniteScoreLosesButInfinitiesOfOppositeSignsHaveNoMean()
    {
        double[] y = [0, 1, 5, 6];
        ConstantRegressor[] plans = [new(1), new(2)];
        var split = Splits.KFold(2, shuffle: false);
        var selection = Validation.SelectBest(plans, s_none, y, split,
            (_, predictions) => predictions[0] == 1 ? double.PositiveInfinity : 7, BestScore.Smallest,
            cancellationToken: Token);
        Assert.Equal(1, selection.BestIndex);
        Assert.Equal(double.PositiveInfinity, selection.Scores[0].PooledScore);

        var error = Assert.Throws<InvalidOperationException>(() => Validation.SelectBest(plans, s_none, y, split,
            (targets, _) => targets[0] == 0 ? double.PositiveInfinity : double.NegativeInfinity, BestScore.Smallest,
            ComparedScore.MeanOfFolds, cancellationToken: Token));
        Assert.Equal("The score of the plan at index 0 is not a number on average over the folds.", error.Message);
    }

    [Fact]
    public void AFailedFitToAllRowsNamesThePlan()
    {
        ConstantRegressor[] plans = [new(9), new(1, failsOnRows: 4)];
        var error = Assert.Throws<InvalidOperationException>(() => Validation.SelectBest(plans, s_none, [1, 1, 1, 1],
            Splits.KFold(2), Metrics.RootMeanSquaredError, BestScore.Smallest, cancellationToken: Token));
        Assert.Equal("The plan at index 1 failed on all rows, after it had the best score: Too many rows.", error.Message);
        Assert.IsType<NotSupportedException>(error.InnerException);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(3, 1)]
    [InlineData(1, 5)]
    public void CancellationDuringAFitStopsTheRun(int workers, int cancelAt)
    {
        // The fifth fit is the one to all rows, after two plans with two folds.
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var fits = 0;
        void Count()
        {
            if (Interlocked.Increment(ref fits) == cancelAt)
            {
                cancellation.Cancel();
            }
        }

        ConstantRegressor[] plans = [new(1, afterFit: Count), new(1, afterFit: Count)];
        var error = Assert.ThrowsAny<OperationCanceledException>(() => Validation.SelectBest(plans, s_none, [1, 1, 1, 1],
            Splits.KFold(2), Metrics.RootMeanSquaredError, BestScore.Smallest,
            options: new() { MaxDegreeOfParallelism = workers }, cancellationToken: cancellation.Token));
        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.InRange(fits, cancelAt, cancelAt + workers - 1);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void ClassifiersAreScoredOnTheirProbabilities(int workers)
    {
        // The label 7 is positive. The plans differ only in their threshold, which no probability depends on.
        double[] y = [7, 5, 5, 7, 7, 5];
        double[] x = [1, 2, 3, 4, 5, 6];
        var split = Splits.FromAssignments([0, 0, 1, 1, 1, 0]);
        var options = new FitOptions { MaxDegreeOfParallelism = workers };
        PositiveShareClassifier[] plans =
            [Classifiers.PositiveShare(new(7, 5)), Classifiers.PositiveShare(new(7, 5, threshold: 0.9))];
        var expected = Validation.CrossValidate(plans[0], Column(x), y, split, Metrics.LogLoss, options, Token);
        var sparse = SparseMatrix.FromDense(new ReadOnlyTensorSpan<double>(x, [6, 1]));
        foreach (var selection in new[]
        {
            Validation.SelectBest(plans, Column(x), y, split, Metrics.LogLoss, BestScore.Smallest, options: options,
                cancellationToken: Token),
            Validation.SelectBest(plans, sparse, y, split, Metrics.LogLoss, BestScore.Smallest, options: options,
                cancellationToken: Token),
        })
        {
            // Fold 0 trains on rows 2 to 4, with two positive rows in three, and fold 1 on the others, with one in three.
            Assert.Equal([2 / 3.0, 2 / 3.0, 1 / 3.0, 1 / 3.0, 1 / 3.0, 2 / 3.0], selection.Predictions);
            Assert.Equal(0, selection.BestIndex);
            Assert.Equal(0.5, selection.Model.PositiveShare);
            Assert.Equal(0.5, selection.Model.LabelRule.Threshold);
            Assert.All(selection.Scores, scores =>
            {
                Assert.Equal(Bits(expected.FoldScores), Bits(scores.FoldScores));
                Assert.Equal(expected.PooledScore, scores.PooledScore);
            });
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void ThePenaltyOfALogisticPipelineCanBeChosen(int workers)
    {
        var (x, _, y) = Data();
        double[] labels = [.. y.Select(target => target > 4 ? 2.0 : 1.0)];
        var split = Splits.StratifiedKFold(4, labels);
        var rule = new LabelRule(positiveLabel: 2, negativeLabel: 1);
        ClassificationPipeline<LogisticClassificationModel>[] plans = [.. new[] { 0.1, 1, 10 }.Select(
            penalty => Pipeline.Start(Transforms.Standardize()).Then(Classifiers.Logistic(penalty, rule)))];
        var selection = Validation.SelectBest(plans, x, labels, split, Metrics.LogLoss, BestScore.Smallest,
            options: new() { MaxDegreeOfParallelism = workers }, cancellationToken: Token);
        var options = new FitOptions { Seed = selection.Seed };
        CheckScores(selection, null,
            [.. plans.Select(plan => Validation.CrossValidate(plan, x, labels, split, Metrics.LogLoss, options, Token))]);
        var model = plans[selection.BestIndex].Fit(x, labels, options, Token).Model;
        var chosen = selection.Model.Model;
        Assert.Equal(Bits([model.Intercept, .. model.Slopes]), Bits([chosen.Intercept, .. chosen.Slopes]));
    }

    [Fact]
    public void ClassifiersNeedTheSameLabelsAndBothOfThemInEveryFold()
    {
        double[] y = [1, 1, 0, 0];
        var plan = Classifiers.PositiveShare();
        var sparse = SparseMatrix.FromDense(new ReadOnlyTensorSpan<double>([1, 2, 3, 4], [4, 1]));
        var split = Splits.StratifiedKFold(2, y);
        PositiveShareClassifier[] exchanged = [plan, plan, Classifiers.PositiveShare(new(0, 1))];
        var error = Assert.Throws<ArgumentException>("plans", () => Validation.SelectBest(exchanged, s_none, y, split,
            Metrics.LogLoss, BestScore.Smallest, cancellationToken: Token));
        Assert.StartsWith("The plan at index 2 has other labels than the first plan.", error.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>("plans", () => Validation.SelectBest(exchanged, sparse, y, split,
            Metrics.LogLoss, BestScore.Smallest, cancellationToken: Token));

        error = Assert.Throws<ArgumentException>("split", () => Validation.SelectBest([plan], s_none, y,
            Splits.KFold(2, shuffle: false), Metrics.LogLoss, BestScore.Smallest, cancellationToken: Token));
        Assert.StartsWith("Every row that fold 0 trains on has the label 0,", error.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>("split", () => Validation.SelectBest([plan], sparse, y,
            Splits.KFold(2, shuffle: false), Metrics.LogLoss, BestScore.Smallest, cancellationToken: Token));
    }

    [Fact]
    public void InvalidArgumentsFailBeforeAFit()
    {
        var plan = new ConstantRegressor(1);
        double[] y = [0, 1, 5, 6];
        var split = Splits.KFold(2);
        RegressionMetric metric = Metrics.RootMeanSquaredError;
        const BestScore Best = BestScore.Smallest;
        IRegressor<ConstantModel>[] plans = [plan, plan];
        Assert.Throws<ArgumentNullException>("plans", () => Validation.SelectBest(
            (IReadOnlyList<IRegressor<ConstantModel>>)null!, s_none, y, split, metric, Best, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("features",
            () => Validation.SelectBest(plans, null!, y, split, metric, Best, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("targets",
            () => Validation.SelectBest(plans, s_none, null!, split, metric, Best, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("split",
            () => Validation.SelectBest(plans, s_none, y, null!, metric, Best, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("metric",
            () => Validation.SelectBest(plans, s_none, y, split, null!, Best, cancellationToken: Token));
        Assert.Throws<ArgumentOutOfRangeException>("best",
            () => Validation.SelectBest(plans, s_none, y, split, metric, (BestScore)2, cancellationToken: Token));
        Assert.Throws<ArgumentOutOfRangeException>("compared", () => Validation.SelectBest(plans, s_none, y, split, metric,
            Best, (ComparedScore)2, cancellationToken: Token));
        Assert.Throws<ArgumentException>("plans", () => Validation.SelectBest(Array.Empty<ConstantRegressor>(), s_none, y,
            split, metric, Best, cancellationToken: Token));
        var error = Assert.Throws<ArgumentException>("plans", () => Validation.SelectBest([plan, null!], s_none, y, split,
            metric, Best, cancellationToken: Token));
        Assert.StartsWith("The plan at index 1 is null.", error.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>("targets",
            () => Validation.SelectBest(plans, s_none, [1, 2], split, metric, Best, cancellationToken: Token));
        Assert.Throws<ArgumentException>("split",
            () => Validation.SelectBest(plans, s_none, y, Splits.KFold(5), metric, Best, cancellationToken: Token));
        Assert.Throws<OperationCanceledException>(() => Validation.SelectBest(plans, s_none, y, split, metric, Best,
            cancellationToken: new CancellationToken(canceled: true)));

        // Every plan has to accept a missing feature, whatever its place in the list.
        var missing = Column([0, double.NaN, 0, 0]);
        var accepting = new ConstantRegressor(1, acceptsMissing: true);
        Assert.Throws<ArgumentException>("features", () => Validation.SelectBest([accepting, plan], missing, y, split,
            metric, Best, cancellationToken: Token));
        Assert.Equal((0, 0), (plan.Fits, accepting.Fits));
        Assert.Equal(0, Validation.SelectBest([accepting, accepting], missing, y, split, metric, Best,
            cancellationToken: Token).BestIndex);
    }

    // The second split has rows that no fold holds out. They are still part of the final fit.
    private static ValidationSplit[] SplitsToTry() => [Splits.KFold(4), Splits.Holdout(0.3), Splits.KFold(5, shuffle: false)];

    private static void CheckScores<TModel>(PlanSelection<TModel> selection, ulong? seed, CrossValidationResult[] expected)
    {
        Assert.Equal(seed ?? selection.Seed, selection.Seed);
        Assert.Equal(expected.Length, selection.Scores.Count);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(Bits(expected[i].FoldScores), Bits(selection.Scores[i].FoldScores));
            Assert.Equal(Bits([expected[i].PooledScore, expected[i].MeanFoldScore]),
                Bits([selection.Scores[i].PooledScore, selection.Scores[i].MeanFoldScore]));
        }

        // The three penalties give different scores, so there is one best plan.
        Assert.Equal(3, expected.Select(report => report.PooledScore).Distinct().Count());
        var best = expected[selection.BestIndex];
        Assert.Equal(expected.Min(report => report.PooledScore), best.PooledScore);
        Assert.Equal(best.FoldAssignments, selection.FoldAssignments);
        Assert.Equal(Bits(best.Predictions), Bits(selection.Predictions));
    }

    private static void AssertClose(double[] expected, IReadOnlyList<PlanScores> scores)
    {
        Assert.Equal(expected.Length, scores.Count);
        Assert.All(expected.Zip(scores), pair => Assert.Equal(pair.First, pair.Second.PooledScore, 1e-14));
    }

    private static long[] Bits(IEnumerable<double> values) => [.. values.Select(BitConverter.DoubleToInt64Bits)];

    private static Tensor<double> Column(double[] values) => Tensor.Create(values, [values.Length, 1]);

    private static (Tensor<double> Dense, SparseMatrix<double> Sparse, double[] Targets) Data()
    {
        const int Rows = 31;
        const int Columns = 6;
        var random = new Pcg64Dxsm(505);
        double[] x = [.. Enumerable.Range(0, Rows * Columns).Select(
            _ => random.NextDouble() < 0.5 ? 4 * random.NextDouble() - 1 : 0)];
        double[] y = [.. Enumerable.Range(0, Rows).Select(
            row => 3 + x[row * Columns] - x[(row * Columns) + 1] + 2 * random.NextDouble())];
        return (Tensor.Create(x, [Rows, Columns]),
            SparseMatrix.FromDense(new ReadOnlyTensorSpan<double>(x, [Rows, Columns])), y);
    }

    // Always predicts the same number.
    private sealed class ConstantRegressor(double value, int failsOnRows = 0, bool acceptsMissing = false,
        Action? afterFit = null) : IRegressor<ConstantModel>
    {
        private int _fits;

        public int Fits => _fits;

        public bool AcceptsMissingFeatures => acceptsMissing;

        public ConstantModel Fit(Tensor<double> features, double[] targets, FitOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _fits);
            afterFit?.Invoke();
            return targets.Length == failsOnRows ? throw new NotSupportedException("Too many rows.")
                : new ConstantModel(value, acceptsMissing);
        }
    }

    private sealed class ConstantModel(double value, bool acceptsMissing) : RegressionModel(featureCount: 1)
    {
        public double Value => value;

        public override bool AcceptsMissingFeatures => acceptsMissing;

        protected override void PredictCore(in ReadOnlyTensorSpan<double> features, Span<double> destination) =>
            destination.Fill(value);
    }
}
