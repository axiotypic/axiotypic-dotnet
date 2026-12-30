// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

public sealed class MulticlassValidationTests
{
    private static readonly ClassLabels s_classes = new("A", "B", "C");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void HeldOutRowsGetTheSharesOfTheirTrainingRows(int workers)
    {
        // Fold 0 trains on rows 3 to 7, with two A, one B and two C. Fold 1 trains on all but rows 3 to 5, with three A, one
        // B and one C. The last two rows are only trained on.
        string[] y = ["A", "A", "B", "B", "A", "C", "C", "A"];
        var split = Splits.FromAssignments([0, 0, 0, 1, 1, 1, -1, -1]);
        var options = new FitOptions { Seed = 42, MaxDegreeOfParallelism = workers };
        var report = Validation.CrossValidate(Classifiers.ClassShares(s_classes), Column(8), y, split, options, Token);
        Assert.Equal(42UL, report.Seed);
        Assert.Same(s_classes, report.Classes);
        Assert.Equal([0, 0, 0, 1, 1, 1, -1, -1], report.FoldAssignments);
        Assert.Equal([8, 3], report.Probabilities.Lengths);
        for (var row = 0; row < y.Length; row++)
        {
            double[] expected = row < 3 ? [0.4, 0.2, 0.4] : row < 6 ? [0.6, 0.2, 0.2] : [double.NaN, double.NaN, double.NaN];
            Assert.Equal(expected, report.GetProbabilities(row));
            Assert.Equal(expected[2], report.Probabilities[row, 2]);
        }

        Assert.Throws<ArgumentOutOfRangeException>("row", () => report.GetProbabilities(-1).Length);
        Assert.Throws<ArgumentOutOfRangeException>("row", () => report.GetProbabilities(8).Length);

        // Fold 0 ties A with C, and A is declared first.
        var first = -(2 * Math.Log(0.4) + Math.Log(0.2)) / 3;
        var second = -(Math.Log(0.6) + 2 * Math.Log(0.2)) / 3;
        Assert.Equal(first, report.FoldLogLosses[0], 1e-15);
        Assert.Equal(second, report.FoldLogLosses[1], 1e-15);
        Assert.Equal((first + second) / 2, report.MeanFoldLogLoss, 1e-15);
        Assert.Equal((first + second) / 2, report.PooledLogLoss, 1e-15);
        Assert.Equal([2, 0, 0, 1, 0, 0, 0, 0, 0], Counts(report.FoldDecisions[0]));
        Assert.Equal([1, 0, 0, 1, 0, 0, 1, 0, 0], Counts(report.FoldDecisions[1]));
        Assert.Equal([3, 0, 0, 2, 0, 0, 1, 0, 0], Counts(report.PooledDecisions));
        Assert.Equal(0.5, report.PooledDecisions.Accuracy);
        Assert.Equal(6, report.PooledDecisions.RowCount);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void AFoldThatTrainsWithoutAClassIsNamedBeforeAnyFit(int workers)
    {
        // The first split leaves every fold without a class, the second one folds 1 and 2, and the third one fold 2.
        string[] y = ["A", "A", "B", "B", "C", "C"];
        var plan = new FirstFeatureClassifier(s_classes);
        var options = new FitOptions { MaxDegreeOfParallelism = workers };
        var error = Assert.Throws<ArgumentException>("split", () =>
            Validation.CrossValidate(plan, Column(6), y, Splits.FromAssignments([0, 0, 1, 1, 2, 2]), options, Token));
        Assert.StartsWith("The training rows of fold 0 have no examples of class 'A'.", error.Message, StringComparison.Ordinal);
        error = Assert.Throws<ArgumentException>("split", () =>
            Validation.CrossValidate(plan, Column(6), y, Splits.FromAssignments([0, 1, 1, 1, 2, 2]), options, Token));
        Assert.StartsWith("The training rows of fold 1 have no examples of class 'B'.", error.Message, StringComparison.Ordinal);
        Assert.Contains("Splits.StratifiedKFold", error.Message, StringComparison.Ordinal);
        error = Assert.Throws<ArgumentException>("split", () =>
            Validation.CrossValidate(plan, Column(6), y, Splits.FromAssignments([0, 1, 0, 1, 2, 2]), options, Token));
        Assert.StartsWith("The training rows of fold 2 have no examples of class 'C'.", error.Message, StringComparison.Ordinal);
        Assert.Equal(0, plan.Fits);

        // One row of C is never held out, so every fold trains on it.
        Validation.CrossValidate(plan, Column(6), y, Splits.FromAssignments([0, 1, 0, 1, 2, -1]), options, Token);
        Assert.Equal(3, plan.Fits);
        Validation.CrossValidate(plan, Column(6), y, Splits.StratifiedKFold(2, y), options, Token);
        Assert.Equal(5, plan.Fits);
    }

    [Fact]
    public void AClassWithOneRowCannotBeHeldOut()
    {
        string[] y = ["A", "A", "B", "B", "C"];
        var plan = new FirstFeatureClassifier(s_classes);
        var error = Assert.Throws<ArgumentException>("split",
            () => Validation.CrossValidate(plan, Column(5), y, Splits.KFold(5, shuffle: false), cancellationToken: Token));
        Assert.StartsWith("The training rows of fold 4 have no examples of class 'C'.", error.Message, StringComparison.Ordinal);
        Assert.Contains("Only row 4 has it, so no fold can hold out that row.", error.Message, StringComparison.Ordinal);
        Assert.Equal(0, plan.Fits);
    }

    [Fact]
    public void AMissingClassCannotAddALineToAMessage()
    {
        string[] y = ["A", "A", "B\nC", "B\nC"];
        var error = Assert.Throws<ArgumentException>("split", () => Validation.CrossValidate(
            Classifiers.ClassShares(new("A", "B\nC")), Column(4), y, Splits.FromAssignments([0, 1, 1, 1]), cancellationToken: Token));
        Assert.StartsWith("The training rows of fold 1 have no examples of class 'B\\u000aC'.", error.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void ADeclaredClassWithoutRowsIsAFaultOfTheTargets()
    {
        string[] y = ["A", "B", "A", "B"];
        var plan = new FirstFeatureClassifier(s_classes);
        var error = Assert.Throws<ArgumentException>("targets",
            () => Validation.CrossValidate(plan, Column(4), y, Splits.KFold(2, shuffle: false), cancellationToken: Token));
        Assert.StartsWith("The training rows of fold 0 have no examples of class 'C'.", error.Message, StringComparison.Ordinal);
        Assert.Equal(0, plan.Fits);
    }

    [Fact]
    public void AHeldOutFoldCanLackAClass()
    {
        string[] y = ["C", "A", "B", "A", "B", "C"];
        var split = Splits.FromAssignments([-1, 0, 0, 1, 1, 1]);
        var report = Validation.CrossValidate(Classifiers.ClassShares(s_classes), Column(6), y, split, cancellationToken: Token);

        // Fold 0 trains on C, A, B, C and holds out A and B. C keeps its column and an empty row.
        Assert.Equal([0.25, 0.25, 0.5], report.GetProbabilities(1));
        Assert.Equal([0, 0, 1, 0, 0, 1, 0, 0, 0], Counts(report.FoldDecisions[0]));
        Assert.Equal(2 * Math.Log(2), report.FoldLogLosses[0], 1e-15);
        Assert.Equal(0, report.FoldDecisions[0].Accuracy);
        Assert.Same(s_classes, report.FoldDecisions[0].Classes);
    }

    [Fact]
    public void AnotherClassOrderMovesTheColumnsAndKeepsTheScores()
    {
        string[] y = ["A", "B", "C", "C", "B", "A", "A", "C", "A", "B", "B", "A"];
        var split = Splits.StratifiedKFold(3, y);
        var options = new FitOptions { Seed = 5 };
        var plan = new FirstFeatureClassifier(s_classes);
        var expected = Validation.CrossValidate(plan, Column(12), y, split, options, Token);
        var reordered = new ClassLabels("C", "A", "B");
        var report = Validation.CrossValidate(new FirstFeatureClassifier(reordered), Column(12), y, split, options, Token);
        Assert.Equal(expected.FoldAssignments, report.FoldAssignments);
        Assert.Equal(expected.FoldLogLosses, report.FoldLogLosses);
        Assert.Equal(expected.PooledLogLoss, report.PooledLogLoss);
        Assert.Equal(expected.PooledDecisions.Accuracy, report.PooledDecisions.Accuracy);
        foreach (var actual in s_classes)
        {
            for (var row = 0; row < y.Length; row++)
            {
                Assert.Equal(expected.Probabilities[row, s_classes.IndexOf(actual)],
                    report.Probabilities[row, reordered.IndexOf(actual)]);
            }

            foreach (var predicted in s_classes)
            {
                Assert.Equal(expected.PooledDecisions.GetCount(actual, predicted), report.PooledDecisions.GetCount(actual, predicted));
            }
        }
    }

    [Fact]
    public void DirectScoringAgreesWithTheReport()
    {
        string[] y = ["A", "B", "C", "C", "B", "A", "A", "C", "A", "B", "B", "A"];
        double[] weights = [1, 2, 0.5, 3, 1, 1, 0, 2, 4, 1, 0.25, 2];
        var report = Validation.CrossValidateWeighted(new FirstFeatureClassifier(s_classes), Column(12), y, weights,
            Splits.KFold(3, shuffle: false), WeightUse.ScoreOnly, cancellationToken: Token);
        Assert.Equal(MulticlassMetrics.LogLoss(y, report.Probabilities, s_classes, weights), report.PooledLogLoss);
        var second = report.Probabilities.Slice(4..8, ..);
        Assert.Equal(MulticlassMetrics.LogLoss(y.AsSpan(4, 4), second, s_classes, weights.AsSpan(4, 4)), report.FoldLogLosses[1]);
        var decisions = MulticlassMetrics.DecisionsFromProbabilities(y, report.Probabilities, s_classes, weights);
        Assert.Equal(Counts(decisions), Counts(report.PooledDecisions));
        Assert.Equal(decisions.Accuracy, report.PooledDecisions.Accuracy);
    }

    [Fact]
    public void WeightsCanApplyToTheFitTheScoresOrBoth()
    {
        // Each fold trains on the other three rows. Fold 0 trains on weights of 1, 1 and 2, and fold 1 on 3, 3 and 2.
        string[] y = ["A", "B", "C", "A", "B", "C"];
        double[] weights = [3, 3, 2, 1, 1, 2];
        var split = Splits.KFold(2, shuffle: false);
        var plan = Classifiers.ClassShares(s_classes);
        double[] equal = [1.0 / 3, 1.0 / 3, 1.0 / 3];

        var both = Validation.CrossValidateWeighted(plan, Column(6), y, weights, split, cancellationToken: Token);
        Assert.Equal([0.25, 0.25, 0.5], both.GetProbabilities(0));
        Assert.Equal([0.375, 0.375, 0.25], both.GetProbabilities(3));

        // The losses are 2 ln 2, 2 ln 2 and ln 2 with weights 3, 3 and 2.
        Assert.Equal(14 / 8.0 * Math.Log(2), both.FoldLogLosses[0], 1e-15);
        Assert.Equal(0.25, both.FoldDecisions[0].Accuracy);
        Assert.Equal((2 + 1) / 12.0, both.PooledDecisions.Accuracy);

        var fit = Validation.CrossValidateWeighted(plan, Column(6), y, weights, split, WeightUse.FitOnly, cancellationToken: Token);
        Assert.Equal([0.25, 0.25, 0.5], fit.GetProbabilities(0));
        Assert.Equal(5 / 3.0 * Math.Log(2), fit.FoldLogLosses[0], 1e-15);
        Assert.Equal(1 / 3.0, fit.FoldDecisions[0].Accuracy);

        var score = Validation.CrossValidateWeighted(plan, Column(6), y, weights, split, WeightUse.ScoreOnly, cancellationToken: Token);
        Assert.Equal(equal, score.GetProbabilities(0));
        Assert.Equal(Math.Log(3), score.FoldLogLosses[0], 1e-15);
        Assert.Equal(3 / 8.0, score.FoldDecisions[0].Accuracy);
    }

    [Fact]
    public void AFoldThatTrainsWithoutWeightOnAClassIsNamedBeforeAnyFit()
    {
        string[] y = ["A", "B", "C", "A", "B", "C"];
        var split = Splits.KFold(2, shuffle: false);
        var plan = new FirstFeatureClassifier(s_classes);
        foreach (var (weights, message, advice) in new (double[], string, string)[]
        {
            // Fold 0 trains on rows 3 to 5.
            ([1, 1, 1, 1, 1, 0], "The training rows of fold 0 have no examples of class 'C' with positive weight.",
                "Only row 2 has it with positive weight"),
            ([1, 0, 1, 1, 1, 1], "The training rows of fold 1 have no examples of class 'B' with positive weight.",
                "Only row 4 has it with positive weight"),
            ([1, 0, 1, 1, 0, 1], "The training rows of fold 0 have no examples of class 'B' with positive weight.",
                "No other row with positive weight has it"),
        })
        {
            foreach (var use in new[] { WeightUse.FitAndScore, WeightUse.FitOnly })
            {
                var error = Assert.Throws<ArgumentException>("weights", () =>
                    Validation.CrossValidateWeighted(plan, Column(6), y, weights, split, use, cancellationToken: Token));
                Assert.StartsWith(message, error.Message, StringComparison.Ordinal);
                Assert.Contains(advice, error.Message, StringComparison.Ordinal);
            }
        }

        Assert.Equal(0, plan.Fits);

        // The fit does not see weights that are only for the scores. A held-out fold without weight has no scores.
        var report = Validation.CrossValidateWeighted(plan, Column(6), y, [0, 0, 0, 1, 1, 1], split, WeightUse.ScoreOnly,
            cancellationToken: Token);
        Assert.True(double.IsNaN(report.FoldLogLosses[0]));
        Assert.True(double.IsNaN(report.FoldDecisions[0].Accuracy));
        Assert.True(double.IsNaN(report.MeanFoldLogLoss));
        Assert.Equal(3, report.FoldDecisions[0].RowCount);
        Assert.Equal(report.FoldLogLosses[1], report.PooledLogLoss);
        Assert.Equal(2, plan.Fits);
    }

    [Fact]
    public void AZeroProbabilityForTheClassThatOccurredShowsInEveryScore()
    {
        // The first feature is the row, and it names the column with probability 1, so rows 0 to 2 are right and 3 is wrong.
        string[] y = ["A", "B", "C", "A", "B", "C"];
        var split = Splits.FromAssignments([0, 0, 0, 1, -1, -1]);
        var report = Validation.CrossValidate(new CertainClassifier(s_classes), Column(6), y, split, cancellationToken: Token);
        Assert.Equal([0, double.PositiveInfinity], report.FoldLogLosses);
        Assert.Equal(double.PositiveInfinity, report.MeanFoldLogLoss);
        Assert.Equal(double.PositiveInfinity, report.PooledLogLoss);
        Assert.Equal(0.75, report.PooledDecisions.Accuracy);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void AModelMustKeepTheClassesOfItsPlan(int workers)
    {
        string[] y = ["A", "B", "C", "A", "B", "C"];
        var options = new FitOptions { MaxDegreeOfParallelism = workers };
        var plan = new FirstFeatureClassifier(s_classes, modelClasses: new("C", "B", "A"));
        var error = Assert.Throws<InvalidOperationException>(
            () => Validation.CrossValidate(plan, Column(6), y, Splits.KFold(2, shuffle: false), options, Token));
        Assert.StartsWith("The model of fold 0 does not have the classes of its plan", error.Message, StringComparison.Ordinal);
        error = Assert.Throws<InvalidOperationException>(() => Validation.CrossValidateWeighted(plan, Column(6), y,
            [1, 2, 1, 2, 1, 2], Splits.KFold(2, shuffle: false), options: options, cancellationToken: Token));
        Assert.StartsWith("The model of fold 0 does not have the classes of its plan", error.Message, StringComparison.Ordinal);

        // Fold 0 is right here. This plan implements the interface itself, so only the validation checks its models.
        var direct = new CertainClassifier(s_classes, fit => fit == 0 ? s_classes : new("C", "B", "A"));
        error = Assert.Throws<InvalidOperationException>(
            () => Validation.CrossValidate(direct, Column(6), y, Splits.KFold(2, shuffle: false), cancellationToken: Token));
        Assert.StartsWith("The model of fold 1 does not have the classes of its plan", error.Message, StringComparison.Ordinal);

        // An equal list is enough.
        var equal = new FirstFeatureClassifier(s_classes, modelClasses: new("A", "B", "C"));
        Validation.CrossValidate(equal, Column(6), y, Splits.KFold(2, shuffle: false), options, Token);
        Assert.Equal(2, equal.Fits);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void ACanceledRunStops(int workers)
    {
        string[] y = ["A", "B", "C", "A", "B", "C", "A", "B", "C"];
        double[] weights = [1, 1, 1, 1, 1, 1, 1, 1, 1];
        var options = new FitOptions { MaxDegreeOfParallelism = workers };
        var split = Splits.KFold(3, shuffle: false);
        var plan = new FirstFeatureClassifier(s_classes);
        Assert.Throws<OperationCanceledException>(
            () => Validation.CrossValidate(plan, Column(9), y, split, options, new CancellationToken(true)));
        Assert.Throws<OperationCanceledException>(() =>
            Validation.CrossValidateWeighted(plan, Column(9), y, weights, split, options: options, cancellationToken: new(true)));
        Assert.Equal(0, plan.Fits);

        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var canceling = new FirstFeatureClassifier(s_classes, onFit: source.Cancel);
        Assert.Throws<OperationCanceledException>(
            () => Validation.CrossValidate(canceling, Column(9), y, split, options, source.Token));
        Assert.InRange(canceling.Fits, 1, workers);
    }

    [Fact]
    public void TheNumberOfWorkersDoesNotChangeAResult()
    {
        string[] y = [.. Enumerable.Range(0, 60).Select(row => s_classes[row * row % 7 % 3])];
        var split = Splits.StratifiedKFold(5, y);
        var plan = new FirstFeatureClassifier(s_classes);
        var one = Validation.CrossValidate(plan, Column(60), y, split, new() { Seed = 3 }, Token);
        var four = Validation.CrossValidate(plan, Column(60), y, split, new() { Seed = 3, MaxDegreeOfParallelism = 4 }, Token);
        Assert.Equal(one.FoldLogLosses, four.FoldLogLosses);
        Assert.Equal(one.PooledLogLoss, four.PooledLogLoss);
        Assert.Equal(Counts(one.PooledDecisions), Counts(four.PooledDecisions));
        for (var row = 0; row < y.Length; row++)
        {
            Assert.Equal(one.GetProbabilities(row), four.GetProbabilities(row));
        }
    }

    [Fact]
    public void InvalidInputsAreRefusedBeforeAnyFit()
    {
        string[] y = ["A", "B", "C", "A", "B", "C"];
        double[] weights = [1, 1, 1, 1, 1, 1];
        var x = Column(6);
        var split = Splits.KFold(2, shuffle: false);
        var plan = new FirstFeatureClassifier(s_classes);
        IMulticlassClassifier<FirstFeatureModel> none = null!;
        Assert.Throws<ArgumentNullException>("plan", () => Validation.CrossValidate(none, x, y, split, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("features", () => Validation.CrossValidate(plan, null!, y, split, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("targets", () => Validation.CrossValidate(plan, x, null!, split, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("split", () => Validation.CrossValidate(plan, x, y, null!, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("plan",
            () => Validation.CrossValidateWeighted(none, x, y, weights, split, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("features",
            () => Validation.CrossValidateWeighted(plan, null!, y, weights, split, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("targets",
            () => Validation.CrossValidateWeighted(plan, x, null!, weights, split, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("weights",
            () => Validation.CrossValidateWeighted(plan, x, y, null!, split, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("split",
            () => Validation.CrossValidateWeighted(plan, x, y, weights, null!, cancellationToken: Token));
        Assert.Throws<ArgumentOutOfRangeException>("weightUse",
            () => Validation.CrossValidateWeighted(plan, x, y, weights, split, (WeightUse)9, cancellationToken: Token));

        foreach (var (features, targets, parameter) in new (Tensor<double>, string[], string)[]
        {
            (x, ["A", "B", "C", "A", "B"], "targets"),
            (x, ["A", "B", "C", "A", "B", "D"], "targets"),
            (x, ["A", "B", "C", "A", "B", null!], "targets"),
            (Tensor.Create([1, 2, 3, 4, 5, double.NaN], [6, 1]), y, "features"),
        })
        {
            Assert.Throws<ArgumentException>(parameter,
                () => Validation.CrossValidate(plan, features, targets, split, cancellationToken: Token));
            Assert.Throws<ArgumentException>(parameter,
                () => Validation.CrossValidateWeighted(plan, features, targets, weights, split, cancellationToken: Token));
        }

        foreach (var bad in new double[][] { [1, 1], [1, 1, 1, 1, 1, -1], [0, 0, 0, 0, 0, 0] })
        {
            Assert.Throws<ArgumentException>("weights",
                () => Validation.CrossValidateWeighted(plan, x, y, bad, split, WeightUse.ScoreOnly, cancellationToken: Token));
        }

        Assert.Equal(0, plan.Fits);

        // This plan cannot use weights, but its predictions can be scored with them.
        var unweighted = new CertainClassifier(s_classes);
        Assert.Throws<NotSupportedException>(
            () => Validation.CrossValidateWeighted(unweighted, x, y, weights, split, cancellationToken: Token));
        Validation.CrossValidateWeighted(unweighted, x, y, weights, split, WeightUse.ScoreOnly, cancellationToken: Token);
    }

    // The feature of a row is its position.
    private static Tensor<double> Column(int rows) =>
        Tensor.Create([.. Enumerable.Range(0, rows).Select(row => (double)row)], [rows, 1]);

    private static int[] Counts(MulticlassConfusionMatrix decisions)
    {
        var counts = new int[decisions.Counts.FlattenedLength];
        decisions.Counts.FlattenTo(counts);
        return counts;
    }

    // Weights each training row by how close its feature is, so that the probabilities depend on the row.
    private sealed class FirstFeatureClassifier(ClassLabels classes, ClassLabels? modelClasses = null, Action? onFit = null)
        : MulticlassClassifier<FirstFeatureModel>(classes)
    {
        private int _fits;

        public int Fits => _fits;

        public override bool AcceptsWeights => true;

        protected override FirstFeatureModel FitCore(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<int> targets,
            FitOptions options, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _fits);
            onFit?.Invoke();
            var positions = new double[targets.Length];
            features.FlattenTo(positions);
            string[] labels = [.. targets.ToArray().Select(column => Classes[column])];
            return new(modelClasses ?? Classes, positions, labels);
        }

        protected override FirstFeatureModel FitWeightedCore(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<int> targets,
            ReadOnlySpan<double> weights, FitOptions options, CancellationToken cancellationToken) =>
            FitCore(features, targets, options, cancellationToken);
    }

    private sealed class FirstFeatureModel(ClassLabels classes, double[] positions, string[] labels)
        : MulticlassClassificationModel(1, classes)
    {
        protected override void PredictProbabilitiesCore(in ReadOnlyTensorSpan<double> features, Span<double> destination)
        {
            destination.Clear();
            for (var row = 0; row < features.Lengths[0]; row++)
            {
                var at = features[row, 0];
                var distances = Array.ConvertAll(positions, position => 1 + Math.Abs(position - at));
                var output = destination.Slice(row * Classes.Count, Classes.Count);

                // Every share is a whole number of units, so the order of the classes cannot change how the sums round.
                var units = Array.ConvertAll(distances, distance => (int)(1000 / distance));
                for (var i = 0; i < units.Length; i++)
                {
                    output[Classes.IndexOf(labels[i])] += units[i];
                }

                for (var column = 0; column < output.Length; column++)
                {
                    output[column] /= units.Sum();
                }
            }
        }
    }

    // Is certain of the class whose column is the remainder of the row, except that it gives row 3 the class B.
    private sealed class CertainClassifier(ClassLabels classes, Func<int, ClassLabels>? classesOfFit = null)
        : IMulticlassClassifier<CertainModel>
    {
        private int _fits;

        public ClassLabels Classes => classes;

        public CertainModel Fit(Tensor<double> features, string[] targets, FitOptions? options = null,
            CancellationToken cancellationToken = default) => new(classesOfFit?.Invoke(_fits++) ?? classes);
    }

    private sealed class CertainModel(ClassLabels classes) : MulticlassClassificationModel(1, classes)
    {
        protected override void PredictProbabilitiesCore(in ReadOnlyTensorSpan<double> features, Span<double> destination)
        {
            destination.Clear();
            for (var row = 0; row < features.Lengths[0]; row++)
            {
                var position = (int)features[row, 0];
                destination[row * Classes.Count + (position == 3 ? 1 : position % Classes.Count)] = 1;
            }
        }
    }
}
