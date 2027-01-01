// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

// ValidationTests covers what does not depend on the kind of plan, such as which failure a run reports.
public sealed class MulticlassValidationTests
{
    private static readonly ClassLabels s_classes = new("A", "B", "C");
    private static readonly double[] s_x = [0, 10, 20, 2, 11, 22, 1, 14, 25];
    private static readonly string[] s_y = ["A", "B", "C", "A", "B", "C", "A", "B", "C"];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static ValidationScores Scores => new(ValidationScore.LogLoss, ValidationScore.MulticlassAccuracy);

    [Fact]
    public void TooManyProbabilitiesAreRejectedBeforeValidationStarts()
    {
        // Each fold has one row of every class. The probabilities of all the rows need one element more than 2^31 - 1.
        const int Classes = 32_768;
        string[] labels = [.. Enumerable.Range(0, Classes).Select(position => $"class {position}")];
        string[] y = [.. labels, .. labels];
        var plan = Classifiers.MultinomialLogistic(new ClassLabels(labels), penalty: 1);
        var text = TextPipeline.Start(Transforms.CountWords()).Then(plan);
        var x = Column(new double[2 * Classes]);
        var words = SparseMatrix.FromCoordinates<double>(2 * Classes, 1, [0], [0], [1]);
        var documents = Enumerable.Repeat("word", 2 * Classes).ToArray();
        var split = Splits.FromAssignments([.. new int[Classes], .. Enumerable.Repeat(1, Classes)]);
        var progress = new ValidationProgress();
        var scores = new ValidationScores(ValidationScore.LogLoss) { Progress = progress };
        Action[] calls =
        [
            () => Validation.CrossValidate(scores, plan, x, y, split, cancellationToken: Token),
            () => Validation.CrossValidate(scores, plan, words, y, split, cancellationToken: Token),
            () => Validation.CrossValidate(scores, text, documents, y, split, cancellationToken: Token),
            () => Validation.SelectBest(scores, [plan, plan], x, y, split, cancellationToken: Token),
            () => Validation.SelectBest(scores, [text, text], documents, y, split, cancellationToken: Token),
        ];
        foreach (var call in calls)
        {
            var error = Assert.Throws<ArgumentException>("targets", call);
            Assert.Contains("The classes times the rows", error.Message, StringComparison.Ordinal);
            Assert.Equal(0, progress.Read().FoldCount);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void EachFoldPredictsWithAModelFittedToTheOtherRows(int workers)
    {
        var plan = new DistanceClassifier(s_classes);
        var options = new FitOptions { Seed = 42, MaxDegreeOfParallelism = workers };
        var scores = new ValidationScores(ValidationScore.LogLoss, ValidationScore.MulticlassAccuracy)
        {
            KeepModels = true,
            IncludeTimings = true,
            IncludeTrainingScores = true,
        };
        var report = Validation.CrossValidate(scores, plan, Column(s_x), s_y, Splits.KFold(3, shuffle: false),
            options, Token);
        Assert.Equal(3, plan.Fits);
        Assert.Equal(42UL, report.Seed);
        Assert.Equal([0, 0, 0, 1, 1, 1, 2, 2, 2], report.FoldAssignments);
        Assert.Equal([9, 3], report.Probabilities.Lengths.ToArray());
        Assert.Equal(3, report.Timings.Count);

        // The means of the first feature in A, B and C, without the rows of the fold.
        double[][] means = [[1.5, 12.5, 23.5], [0.5, 12, 22.5], [1, 10.5, 21]];
        for (var fold = 0; fold < 3; fold++)
        {
            Assert.Equal(means[fold], report.FoldModels[fold].Means);
            var expected = new DistanceModel(s_classes, means[fold]).PredictProbabilities(Column(s_x[(3 * fold)..][..3]));
            string[] y = s_y[(3 * fold)..][..3];
            for (var row = 0; row < 3; row++)
            {
                for (var k = 0; k < 3; k++)
                {
                    Assert.Equal(expected[row, k], report.Probabilities[(3 * fold) + row, k]);
                }
            }

            var loss = Metrics.MulticlassLogLoss(y, expected, s_classes);
            Assert.Equal(loss, report.FoldScores[fold]);
            Assert.Equal(loss, report.Metrics[0].FoldScores[fold].Value);

            // The model also scores the six rows that it was fitted on.
            int[] others = [.. Enumerable.Range(0, 9).Where(row => row / 3 != fold)];
            var training = report.FoldModels[fold].PredictProbabilities(Column([.. others.Select(row => s_x[row])]));
            Assert.Equal(Metrics.MulticlassLogLoss([.. others.Select(row => s_y[row])], training, s_classes),
                report.Metrics[0].TrainingScores[fold].Value);
        }

        var all = new double[27];
        report.Probabilities.FlattenTo(all);
        Assert.Equal(Metrics.MulticlassLogLoss(s_y, Tensor.Create(all, [9, 3]), s_classes), report.PooledScore);
        Assert.Equal(report.FoldScores.Average(), report.MeanFoldScore, 1e-15);
        Assert.Equal(s_y, report.PredictedLabels);
        Assert.Equal(1, report.Metrics[1].PooledScore.Value);
        Assert.Equal("Accuracy", report.Metrics[1].Score.Name);
        Assert.Equal(1, report.CountDecisions().Accuracy);
        Assert.Contains("LogLoss", report.ToString(), StringComparison.Ordinal);
        Assert.Contains("Accuracy", report.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void ReorderingTheClassesMovesOnlyTheColumns()
    {
        var reordered = new ClassLabels("C", "A", "B");
        var split = Splits.KFold(3, shuffle: false);
        var before = Validation.CrossValidate(Scores, new DistanceClassifier(s_classes), Column(s_x), s_y, split,
            cancellationToken: Token);
        var after = Validation.CrossValidate(Scores, new DistanceClassifier(reordered), Column(s_x), s_y, split,
            cancellationToken: Token);

        // The sum that scales a row to 1 adds the classes in another order.
        Assert.Equal(before.PooledScore, after.PooledScore, 1e-15);
        Assert.Equal(before.PredictedLabels, after.PredictedLabels);
        foreach (var label in s_classes.Labels)
        {
            for (var row = 0; row < s_y.Length; row++)
            {
                Assert.Equal(before.Probabilities[row, s_classes.IndexOf(label)],
                    after.Probabilities[row, reordered.IndexOf(label)], 1e-15);
            }
        }
    }

    [Fact]
    public void ATestFoldWithoutAClassKeepsItsColumn()
    {
        // No test row has the class C. Its two rows are only trained on.
        string[] y = ["A", "B", "A", "B", "C", "C"];
        var report = Validation.CrossValidate(Scores, Classifiers.ClassShares(s_classes), Column([1, 2, 3, 4, 5, 6]), y,
            Splits.FromAssignments([0, 0, 1, 1, -1, -1]), cancellationToken: Token);
        for (var row = 0; row < 4; row++)
        {
            Assert.Equal([0.25, 0.25, 0.5], Row(report, row));
        }

        Assert.Equal([double.NaN, double.NaN, double.NaN], Row(report, 5));
        Assert.Equal(["C", "C", "C", "C", null, null], report.PredictedLabels);
        Assert.Equal(Math.Log(4), report.PooledScore, 1e-15);

        foreach (var (table, rows) in new[] { (report.CountDecisions(0), 1), (report.CountDecisions(), 2) })
        {
            Assert.Equal(s_classes, table.Classes);
            Assert.Equal(2 * rows, table.RowCount);
            Assert.Equal([rows, rows, 0], s_classes.Labels.Select(actual => table.GetCount(actual, "C")));
            Assert.All(s_classes.Labels, predicted => Assert.Equal(0, table.GetCount("C", predicted)));
            Assert.Equal(0, table.Accuracy);
        }

        Assert.Throws<ArgumentOutOfRangeException>("fold", () => report.CountDecisions(2));
        Assert.Throws<ArgumentOutOfRangeException>("fold", () => report.CountDecisions(-1));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void AFoldThatLacksAClassIsNamedBeforeAnyFit(int workers)
    {
        // Fold 1 holds out both rows of C, and fold 2 the only row of A. The lower fold is reported.
        string[] y = ["B", "B", "C", "C", "A", "B"];
        var plan = new DistanceClassifier(s_classes);
        var progress = new ValidationProgress();
        var scores = new ValidationScores(ValidationScore.LogLoss) { Progress = progress };
        var options = new FitOptions { MaxDegreeOfParallelism = workers };
        var error = Assert.Throws<ArgumentException>("split", () => Validation.CrossValidate(scores, plan,
            Column([1, 2, 3, 4, 5, 6]), y, Splits.KFold(3, shuffle: false), options, Token));
        Assert.StartsWith("The training rows of fold 1 have no example of class 'C'.", error.Message,
            StringComparison.Ordinal);
        Assert.Contains("Splits.StratifiedKFold", error.Message, StringComparison.Ordinal);
        Assert.Equal(0, plan.Fits);

        // One fold can lack several classes. They are named in declared order.
        error = Assert.Throws<ArgumentException>("split", () => Validation.CrossValidate(scores, plan,
            Column([1, 2, 3, 4, 5, 6]), ["C", "A", "B", "B", "B", "B"], Splits.KFold(3, shuffle: false), options, Token));
        Assert.StartsWith("The training rows of fold 0 have no example of classes 'A', 'C'.", error.Message,
            StringComparison.Ordinal);
        Assert.Equal(0, plan.Fits);
    }

    [Fact]
    public void AClassWithoutWeightInATrainingFoldIsNamedBeforeAnyFit()
    {
        // Each fold trains on a row of C. Without row 2, which has no weight, fold 1 does not.
        string[] y = ["A", "B", "C", "A", "B", "C"];
        double[] weights = [1, 1, 0, 1, 1, 1];
        var x = Column([1, 2, 3, 4, 5, 6]);
        var plan = new DistanceClassifier(s_classes);
        var split = Splits.KFold(2, shuffle: false);
        var scores = new ValidationScores(ValidationScore.LogLoss);
        var error = Assert.Throws<ArgumentException>("scores",
            () => Validation.CrossValidate(scores.WithWeights(weights), plan, x, y, split, cancellationToken: Token));
        Assert.StartsWith("The training rows of fold 1 with a weight above 0 have no example of class 'C'.", error.Message,
            StringComparison.Ordinal);
        Assert.Equal(0, plan.Fits);

        // Weights for the scores alone do not affect which rows train.
        var report = Validation.CrossValidate(scores.WithWeights(weights, WeightUse.ScoreOnly), plan, x, y, split,
            cancellationToken: Token);
        Assert.Equal(2, plan.Fits);
        Assert.Equal(5, report.CountDecisions().TotalWeight);
    }

    [Fact]
    public void AClassWithoutAnyTrainingRowIsNamedBeforeTheFolds()
    {
        var plan = new DistanceClassifier(new("A", "B", "C", "D"));
        var split = Splits.KFold(3, shuffle: false);
        var error = Assert.Throws<ArgumentException>("targets",
            () => Validation.CrossValidate(Scores, plan, Column(s_x), s_y, split, cancellationToken: Token));
        Assert.StartsWith("The training rows have no example of class 'D'.", error.Message, StringComparison.Ordinal);

        error = Assert.Throws<ArgumentException>("scores", () => Validation.CrossValidate(
            Scores.WithWeights([1, 1, 0, 1, 1, 0, 1, 1, 0]), new DistanceClassifier(s_classes), Column(s_x), s_y, split,
            cancellationToken: Token));
        Assert.StartsWith("The training rows with a weight above 0 have no example of class 'C'.", error.Message,
            StringComparison.Ordinal);
        Assert.Equal(0, plan.Fits);
    }

    [Fact]
    public void GroupsThatHoldAWholeClassAreExplained()
    {
        string[] y = ["A", "A", "B", "C", "A", "B"];
        int[] groups = [1, 1, 1, 2, 2, 3];
        var error = Assert.Throws<ArgumentException>("split", () => Validation.CrossValidate(Scores,
            Classifiers.ClassShares(s_classes), Column([1, 2, 3, 4, 5, 6]), y, Splits.StratifiedGroupKFold(3, groups, y),
            cancellationToken: Token));
        Assert.Contains("no example of class 'C'.", error.Message, StringComparison.Ordinal);
        Assert.Contains("Keeping groups together", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void WeightsApplyToTheFitsAndTheScores()
    {
        string[] y = ["A", "B", "C", "A", "B", "C"];
        double[] weights = [1, 2, 1, 2, 1, 5];
        var x = Column([1, 2, 3, 4, 5, 6]);
        var plan = Classifiers.ClassShares(s_classes);
        var split = Splits.KFold(2, shuffle: false);

        // Fold 0 trains on weights 2, 1 and 5. Fold 1 trains on 1, 2 and 1.
        var both = Validation.CrossValidate(Scores.WithWeights(weights), plan, x, y, split, cancellationToken: Token);
        Assert.Equal([0.25, 0.125, 0.625], Row(both, 0));
        Assert.Equal([0.25, 0.5, 0.25], Row(both, 3));
        Assert.Equal(["C", "C", "C", "B", "B", "B"], both.PredictedLabels);

        // The losses of fold 0 are ln(4), ln(8) and ln(1.6), and those of fold 1 are ln(4), ln(2) and ln(4).
        var first = (Math.Log(4) + (2 * Math.Log(8)) + Math.Log(1.6)) / 4;
        var second = ((2 * Math.Log(4)) + Math.Log(2) + (5 * Math.Log(4))) / 8;
        Assert.Equal(first, both.FoldScores[0], 1e-15);
        Assert.Equal(second, both.FoldScores[1], 1e-15);
        Assert.Equal(((4 * first) + (8 * second)) / 12, both.PooledScore, 1e-15);
        Assert.Equal(0.25, both.Metrics[1].FoldScores[0].Value);
        Assert.Equal(0.125, both.Metrics[1].FoldScores[1].Value);
        Assert.Equal(1.0 / 6, both.Metrics[1].PooledScore.Value);
        Assert.Equal(1, both.CountDecisions().GetWeight("C", "C"));
        Assert.Equal(5, both.CountDecisions(1).GetWeight("C", "B"));

        // Without scoring weights, two of the six decisions are correct.
        var fits = Validation.CrossValidate(Scores.WithWeights(weights, WeightUse.FitOnly), plan, x, y, split,
            cancellationToken: Token);
        Assert.Equal(1.0 / 3, fits.Metrics[1].PooledScore.Value);
        Assert.Equal(6, fits.CountDecisions().TotalWeight);
        var scores = Validation.CrossValidate(Scores.WithWeights(weights, WeightUse.ScoreOnly), plan, x, y, split,
            cancellationToken: Token);
        Assert.Equal(1.0 / 3, scores.Probabilities[0, 2]);
        Assert.Equal(12, scores.CountDecisions().TotalWeight);
    }

    [Fact]
    public void ATestFoldWithoutWeightHasNoScore()
    {
        var report = Validation.CrossValidate(Scores.WithWeights([1, 1, 1, 0, 0, 0, 1, 1, 1]),
            Classifiers.ClassShares(s_classes), Column(s_x), s_y, Splits.KFold(3, shuffle: false), cancellationToken: Token);
        Assert.Equal([Math.Log(3), double.NaN, Math.Log(3)], report.FoldScores);
        Assert.Equal("Every row being scored has weight 0.", report.Metrics[1].FoldScores[1].UndefinedReason);
        Assert.Equal(double.NaN, report.CountDecisions(1).Accuracy);
        Assert.Equal(1, report.CountDecisions(1).GetCount("C", "A"));
        Assert.Equal(double.NaN, report.MeanFoldScore);
        Assert.Equal(Math.Log(3), report.PooledScore, 1e-15);
    }

    [Fact]
    public void AScoreForAnotherKindOfPlanIsRejectedBeforeAnyFit()
    {
        var plan = new DistanceClassifier(s_classes);
        var split = Splits.KFold(3, shuffle: false);
        ValidationScore[] others =
        [
            ValidationScore.BrierScore, ValidationScore.RootMeanSquaredError, ValidationScore.AreaUnderRocCurve,
            ValidationScore.Accuracy(new LabelRule()),
        ];
        foreach (var other in others)
        {
            // It is rejected as a secondary score too.
            var scores = new ValidationScores(ValidationScore.LogLoss, other);
            var error = Assert.Throws<ArgumentException>("scores",
                () => Validation.CrossValidate(scores, plan, Column(s_x), s_y, split, cancellationToken: Token));
            Assert.StartsWith($"The score '{other.Name}' does not support several declared classes.", error.Message,
                StringComparison.Ordinal);
        }

        Assert.Equal(0, plan.Fits);

        double[] y = [1, 0, 1, 0, 1, 0, 1, 0, 1];
        var accuracy = new ValidationScores(ValidationScore.LogLoss, ValidationScore.MulticlassAccuracy);
        var binary = Assert.Throws<ArgumentException>("scores", () => Validation.CrossValidate(accuracy,
            Classifiers.PositiveShare(), Column(s_x), y, split, cancellationToken: Token));
        Assert.StartsWith("The score 'Accuracy' needs a classifier with several declared classes.", binary.Message,
            StringComparison.Ordinal);
        Assert.Throws<ArgumentException>("scores", () => Validation.CrossValidate(
            new ValidationScores(ValidationScore.MulticlassAccuracy), Regressors.Mean(), Column(s_x), y, split,
            cancellationToken: Token));
        Assert.Throws<ArgumentException>("objective", () => new ThresholdSearch(ValidationScore.MulticlassAccuracy));
    }

    [Fact]
    public void AModelThatBreaksTheContractStopsTheRun()
    {
        var split = Splits.KFold(3, shuffle: false);
        var swapped = new FixedClassifier(s_classes, new("B", "A", "C"), [0.5, 0.25, 0.25]);
        var order = Assert.Throws<InvalidOperationException>(
            () => Validation.CrossValidate(Scores, swapped, Column(s_x), s_y, split, cancellationToken: Token));
        Assert.StartsWith("The fitted model must have the classes of its plan", order.Message, StringComparison.Ordinal);

        var invalid = new FixedClassifier(s_classes, s_classes, [0.5, 0.25, 0.5]);
        var sum = Assert.Throws<InvalidOperationException>(
            () => Validation.CrossValidate(Scores, invalid, Column(s_x), s_y, split, cancellationToken: Token));
        Assert.Contains("must add up to 1, but their sum is 1.25", sum.Message, StringComparison.Ordinal);

        var valid = new FixedClassifier(s_classes, s_classes, [0.5, 0.25, 0.25]);
        Assert.Equal(1.0 / 3, Validation.CrossValidate(Scores, valid, Column(s_x), s_y, split, cancellationToken: Token)
            .CountDecisions().Accuracy);

        // This plan has no weighted fit at all.
        Assert.Throws<NotSupportedException>(() => Validation.CrossValidate(Scores.WithWeights([1, 1, 1, 1, 1, 1, 1, 1, 2]),
            valid, Column(s_x), s_y, split, cancellationToken: Token));
        var unweighted = new DistanceClassifier(s_classes, acceptsWeights: false);
        Assert.Throws<NotSupportedException>(() => Validation.CrossValidate(Scores.WithWeights([1, 1, 1, 1, 1, 1, 1, 1, 2]),
            unweighted, Column(s_x), s_y, split, cancellationToken: Token));
        Assert.Equal(0, unweighted.Fits);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void ACanceledRunStops(int workers)
    {
        var plan = new DistanceClassifier(s_classes);
        var split = Splits.KFold(3, shuffle: false);
        Assert.Throws<OperationCanceledException>(
            () => Validation.CrossValidate(Scores, plan, Column(s_x), s_y, split, null, new CancellationToken(true)));
        Assert.Equal(0, plan.Fits);

        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        plan = new DistanceClassifier(s_classes) { OnFit = _ => source.Cancel() };
        var options = new FitOptions { MaxDegreeOfParallelism = workers };
        Assert.ThrowsAny<OperationCanceledException>(
            () => Validation.CrossValidate(Scores, plan, Column(s_x), s_y, split, options, source.Token));
        Assert.InRange(plan.Fits, 1, workers);
    }

    [Fact]
    public void InvalidDataNameTheirParameter()
    {
        var plan = new DistanceClassifier(s_classes);
        var x = Column(s_x);
        var split = Splits.KFold(3, shuffle: false);
        IMulticlassClassifier<DistanceModel> none = null!;
        Assert.Throws<ArgumentNullException>("scores",
            () => Validation.CrossValidate(null!, plan, x, s_y, split, null, Token));
        Assert.Throws<ArgumentNullException>("plan",
            () => Validation.CrossValidate(Scores, none, x, s_y, split, null, Token));
        Assert.Throws<ArgumentNullException>("features",
            () => Validation.CrossValidate(Scores, plan, null!, s_y, split, null, Token));
        Assert.Throws<ArgumentNullException>("targets",
            () => Validation.CrossValidate(Scores, plan, x, (string[])null!, split, null, Token));
        Assert.Throws<ArgumentNullException>("split",
            () => Validation.CrossValidate(Scores, plan, x, s_y, null!, null, Token));
        Assert.Throws<ArgumentException>("targets",
            () => Validation.CrossValidate(Scores, plan, x, s_y[1..], split, null, Token));
        Assert.Throws<ArgumentException>("weights",
            () => Validation.CrossValidate(Scores.WithWeights([1, 1]), plan, x, s_y, split, null, Token));
        Assert.Throws<ArgumentException>("features", () => Validation.CrossValidate(Scores, plan,
            Column([.. s_x[1..], double.NaN]), s_y, split, null, Token));
        Assert.Throws<ArgumentException>("split", () => Validation.CrossValidate(Scores, plan, x, s_y,
            Splits.FromAssignments([0, 1]), null, Token));
        var unknown = Assert.Throws<ArgumentException>("targets",
            () => Validation.CrossValidate(Scores, plan, x, ["D", .. s_y[1..]], split, null, Token));
        Assert.StartsWith("The label at row 0 is not one of the declared classes.", unknown.Message,
            StringComparison.Ordinal);
        Assert.Equal(0, plan.Fits);
    }

    private static double[] Row<TModel>(MulticlassValidationResult<TModel> report, int row) =>
        [report.Probabilities[row, 0], report.Probabilities[row, 1], report.Probabilities[row, 2]];

    private static Tensor<double> Column(double[] values) => Tensor.Create(values, [values.Length, 1]);

    // Implements only the interface. Its model can have other classes than the plan.
    private sealed class FixedClassifier(ClassLabels classes, ClassLabels fitted, double[] probabilities)
        : IMulticlassClassifier<FixedModel>
    {
        public ClassLabels Classes => classes;

        public FixedModel Fit(Tensor<double> features, string[] targets, FitOptions? options = null,
            CancellationToken cancellationToken = default) => new(fitted, probabilities);
    }

    private sealed class FixedModel(ClassLabels classes, double[] probabilities) : MulticlassClassificationModel(1, classes)
    {
        protected override void PredictProbabilitiesCore(in ReadOnlyTensorSpan<double> features, Span<double> destination)
        {
            for (var row = 0; row < features.Lengths[0]; row++)
            {
                probabilities.CopyTo(destination[(row * probabilities.Length)..]);
            }
        }
    }
}
