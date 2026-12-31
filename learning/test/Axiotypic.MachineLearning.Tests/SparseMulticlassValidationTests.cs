// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Concurrent;
using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

// MulticlassValidationTests covers the rules in full, for dense features. SparseMultinomialLogisticTests covers held-out
// probabilities against exact fits, and memory.
public sealed class SparseMulticlassValidationTests
{
    private static readonly ClassLabels s_classes = new("A", "B", "C");
    private static readonly double[] s_x = [0, 10, 20, 2, 11, 22, 1, 14, 25];
    private static readonly string[] s_y = ["A", "B", "C", "A", "B", "C", "A", "B", "C"];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static ValidationScores Scores => new(ValidationScore.LogLoss, ValidationScore.MulticlassAccuracy);

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void TheReportEqualsTheOneForDenseFeatures(int workers)
    {
        var options = new FitOptions { Seed = 5, MaxDegreeOfParallelism = workers };
        var scores = new ValidationScores(ValidationScore.LogLoss, ValidationScore.MulticlassAccuracy)
        {
            KeepModels = true,
            IncludeTimings = true,
            IncludeTrainingScores = true,
        }.WithWeights([1, 2, 3, 4, 5, 6, 7, 8, 9], WeightUse.ScoreOnly);
        var split = Splits.StratifiedKFold(3, s_y);
        var dense = Validation.CrossValidate(scores, new DistanceClassifier(s_classes), Column(s_x), s_y, split, options, Token);
        var plan = new SparsePlan(s_classes);
        var report = Validation.CrossValidate(scores, plan, Sparse(s_x), s_y, split, options, Token);

        Assert.Equal(dense.FoldAssignments, report.FoldAssignments);
        Assert.NotEqual([0, 0, 0, 1, 1, 1, 2, 2, 2], report.FoldAssignments);
        Assert.Equal(Values(dense), Values(report));
        Assert.Equal(dense.PredictedLabels, report.PredictedLabels);
        Assert.Equal((dense.PooledScore, dense.MeanFoldScore, dense.Seed), (report.PooledScore, report.MeanFoldScore, report.Seed));
        Assert.Equal(dense.FoldScores, report.FoldScores);
        Assert.Equal(dense.Metrics[0].TrainingScores.Select(score => score.Value),
            report.Metrics[0].TrainingScores.Select(score => score.Value));
        Assert.Equal(dense.Metrics[1].PooledScore.Value, report.Metrics[1].PooledScore.Value);
        Assert.Equal(45, report.CountDecisions().TotalWeight);
        Assert.Equal(3, report.Timings.Count);
        Assert.Equal(dense.FoldModels.Select(model => model.Means), report.FoldModels.Select(model => model.Dense.Means));

        // Each fit gets only its training rows, in source order.
        Assert.Equal(3, plan.Fitted.Count);
        foreach (var training in plan.Fitted)
        {
            Assert.Equal(6, training.RowCount);
            Assert.Contains(Enumerable.Range(0, 3), fold => Enumerable.Range(0, 9)
                .Where(row => report.FoldAssignments[row] != fold).Select(row => s_x[row]).SequenceEqual(Dense(training)));
        }
    }

    [Theory]
    [InlineData(WeightUse.FitAndScore)]
    [InlineData(WeightUse.FitOnly)]
    public void WeightsForTheFitsAreRejectedBeforeAnyFit(WeightUse use)
    {
        var plan = new SparsePlan(s_classes);
        var progress = new ValidationProgress();
        var scores = new ValidationScores(ValidationScore.LogLoss) { Progress = progress }
            .WithWeights([1, 1, 1, 1, 1, 1, 1, 1, 2], use);
        var split = Splits.KFold(3, shuffle: false);
        var error = Assert.Throws<NotSupportedException>(
            () => Validation.CrossValidate(scores, plan, Sparse(s_x), s_y, split, cancellationToken: Token));
        Assert.Equal("The sparse step 'SparsePlan' does not support row weights.", error.Message);
        Assert.Empty(plan.Fitted);

        error = Assert.Throws<NotSupportedException>(() => Validation.CrossValidate(scores,
            Classifiers.MultinomialLogistic(s_classes, 1), Sparse(s_x), s_y, split, cancellationToken: Token));
        Assert.Equal("The sparse step 'MultinomialLogisticClassifier' does not support row weights.", error.Message);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void AFoldThatLacksAClassIsNamedBeforeAnyFit(int workers)
    {
        // Fold 1 holds out both rows of C, and fold 2 the only row of A. The lower fold is reported.
        var plan = new SparsePlan(s_classes);
        var options = new FitOptions { MaxDegreeOfParallelism = workers };
        var split = Splits.KFold(3, shuffle: false);
        var error = Assert.Throws<ArgumentException>("split", () => Validation.CrossValidate(Scores, plan,
            Sparse([1, 2, 3, 4, 5, 6]), ["B", "B", "C", "C", "A", "B"], split, options, Token));
        Assert.StartsWith("The training rows of fold 1 have no example of class 'C'.", error.Message,
            StringComparison.Ordinal);

        // No row at all has the class C.
        error = Assert.Throws<ArgumentException>("targets", () => Validation.CrossValidate(Scores, plan,
            Sparse([1, 2, 3, 4, 5, 6]), ["B", "B", "A", "A", "A", "B"], split, options, Token));
        Assert.StartsWith("The training rows have no example of class 'C'.", error.Message, StringComparison.Ordinal);
        Assert.Empty(plan.Fitted);
    }

    [Fact]
    public void AModelThatBreaksTheContractStopsTheRun()
    {
        var split = Splits.KFold(3, shuffle: false);
        var swapped = new SparsePlan(s_classes) { FittedClasses = new("B", "A", "C") };
        var order = Assert.Throws<InvalidOperationException>(
            () => Validation.CrossValidate(Scores, swapped, Sparse(s_x), s_y, split, cancellationToken: Token));
        Assert.StartsWith("The fitted model must have the classes of its plan", order.Message, StringComparison.Ordinal);

        var invalid = new SparsePlan(s_classes) { Change = probabilities => probabilities[1] += 0.25 };
        var sum = Assert.Throws<InvalidOperationException>(
            () => Validation.CrossValidate(Scores, invalid, Sparse(s_x), s_y, split, cancellationToken: Token));
        Assert.Contains("must add up to 1, but their sum is 1.25", sum.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void OnlyAPlanThatAcceptsMissingFeaturesGetsThem()
    {
        double[] x = [.. s_x[1..], double.NaN];
        var split = Splits.KFold(3, shuffle: false);
        var plan = new SparsePlan(s_classes);
        var error = Assert.Throws<ArgumentException>("features",
            () => Validation.CrossValidate(Scores, plan, Sparse(x), s_y, split, null, Token));
        Assert.Contains("row 8, column 0", error.Message, StringComparison.Ordinal);
        Assert.Empty(plan.Fitted);

        // The matrix for the last fold is the one without the missing value.
        var accepting = new SparsePlan(s_classes, acceptsMissingFeatures: true) { Change = row => row.Fill(1.0 / 3) };
        _ = Validation.CrossValidate(Scores, accepting, Sparse(x), s_y, split, null, Token);
        Assert.Equal(2, accepting.Fitted.Count(training => Dense(training).Contains(double.NaN)));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void ACanceledRunStops(int workers)
    {
        var plan = new SparsePlan(s_classes);
        var split = Splits.KFold(3, shuffle: false);
        Assert.Throws<OperationCanceledException>(
            () => Validation.CrossValidate(Scores, plan, Sparse(s_x), s_y, split, null, new CancellationToken(true)));
        Assert.Empty(plan.Fitted);

        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        plan = new SparsePlan(s_classes) { OnFit = source.Cancel };
        var options = new FitOptions { MaxDegreeOfParallelism = workers };
        Assert.ThrowsAny<OperationCanceledException>(
            () => Validation.CrossValidate(Scores, plan, Sparse(s_x), s_y, split, options, source.Token));
        Assert.InRange(plan.Fitted.Count, 1, workers);
    }

    [Fact]
    public void InvalidDataNameTheirParameter()
    {
        var plan = new SparsePlan(s_classes);
        var x = Sparse(s_x);
        var split = Splits.KFold(3, shuffle: false);
        SparsePlan none = null!;
        Assert.Throws<ArgumentNullException>("scores",
            () => Validation.CrossValidate(null!, plan, x, s_y, split, null, Token));
        Assert.Throws<ArgumentNullException>("plan",
            () => Validation.CrossValidate(Scores, none, x, s_y, split, null, Token));
        Assert.Throws<ArgumentNullException>("features",
            () => Validation.CrossValidate(Scores, plan, null!, s_y, split, null, Token));
        Assert.Throws<ArgumentNullException>("targets",
            () => Validation.CrossValidate(Scores, plan, x, null!, split, null, Token));
        Assert.Throws<ArgumentNullException>("split",
            () => Validation.CrossValidate(Scores, plan, x, s_y, null!, null, Token));
        Assert.Throws<ArgumentException>("targets",
            () => Validation.CrossValidate(Scores, plan, x, s_y[1..], split, null, Token));
        Assert.Throws<ArgumentException>("targets",
            () => Validation.CrossValidate(Scores, plan, x, ["D", .. s_y[1..]], split, null, Token));
        Assert.Throws<ArgumentException>("weights",
            () => Validation.CrossValidate(Scores.WithWeights([1, 1], WeightUse.ScoreOnly), plan, x, s_y, split, null, Token));
        Assert.Throws<ArgumentException>("features",
            () => Validation.CrossValidate(Scores, plan, Sparse([.. s_x[1..], double.PositiveInfinity]), s_y, split, null, Token));
        Assert.Throws<ArgumentException>("features", () => Validation.CrossValidate(Scores, plan,
            SparseMatrix.FromCoordinates<double>(9, 0, [], [], []), s_y, split, null, Token));
        Assert.Throws<ArgumentException>("split",
            () => Validation.CrossValidate(Scores, plan, x, s_y, Splits.FromAssignments([0, 1]), null, Token));
        var other = Assert.Throws<ArgumentException>("scores", () => Validation.CrossValidate(
            new ValidationScores(ValidationScore.LogLoss, ValidationScore.BrierScore), plan, x, s_y, split, null, Token));
        Assert.StartsWith("The score 'BrierScore' does not support several declared classes.", other.Message,
            StringComparison.Ordinal);
        Assert.Empty(plan.Fitted);
    }

    private static double[] Values<TModel>(MulticlassValidationResult<TModel> report) =>
        MultinomialProblem.Values(report.Probabilities);

    private static Tensor<double> Column(double[] values) => Tensor.Create(values, [values.Length, 1]);

    private static SparseMatrix<double> Sparse(double[] values) =>
        SparseMatrix.FromDense(new ReadOnlyTensorSpan<double>(values, [values.Length, 1]));

    // The one column of a matrix. A row without an entry has a zero.
    private static double[] Dense(SparseMatrix<double> matrix) =>
        [.. Enumerable.Range(0, matrix.RowCount).Select(row => matrix.RowValues(row) is [var value] ? value : 0)];

    // Fits a DistanceClassifier to a dense copy, so that a report can be compared with the one for dense features.
    private sealed class SparsePlan(ClassLabels classes, bool acceptsMissingFeatures = false)
        : ISparseMulticlassClassifier<SparseModel>
    {
        public ConcurrentQueue<SparseMatrix<double>> Fitted { get; } = [];

        public ClassLabels? FittedClasses { get; init; }

        public SpanAction? Change { get; init; }

        public Action? OnFit { get; init; }

        public bool AcceptsMissingFeatures => acceptsMissingFeatures;

        public ClassLabels Classes => classes;

        public SparseModel Fit(SparseMatrix<double> features, string[] targets, FitOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            Fitted.Enqueue(features);
            OnFit?.Invoke();
            double[] known = [.. Dense(features).Select(value => double.IsNaN(value) ? 0 : value)];
            var dense = new DistanceClassifier(classes).Fit(Column(known), targets, options, cancellationToken);
            return new(FittedClasses ?? classes, dense, Change);
        }
    }

    private delegate void SpanAction(Span<double> probabilities);

    private sealed class SparseModel(ClassLabels classes, DistanceModel dense, SpanAction? change)
        : ISparseMulticlassClassificationModel
    {
        public DistanceModel Dense => dense;

        public ClassLabels Classes => classes;

        public int FeatureCount => 1;

        public string[] PredictLabels(SparseMatrix<double> features) => throw new NotSupportedException();

        public Tensor<double> PredictProbabilities(SparseMatrix<double> features) => throw new NotSupportedException();

        public void PredictProbabilitiesInto(SparseMatrix<double> features, Span<double> destination)
        {
            double[] known = [.. SparseMulticlassValidationTests.Dense(features).Select(value => double.IsNaN(value) ? 0 : value)];
            dense.PredictProbabilitiesInto(Column(known).AsReadOnlyTensorSpan(), destination);
            for (var row = 0; change is not null && row < features.RowCount; row++)
            {
                change(destination.Slice(row * classes.Count, classes.Count));
            }
        }
    }
}
