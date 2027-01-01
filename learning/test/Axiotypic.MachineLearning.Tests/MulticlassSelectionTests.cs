// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

// PlanSelectionTests covers the rules that do not depend on the kind of plan. MulticlassValidationTests covers the folds of
// one plan with several classes.
public sealed class MulticlassSelectionTests
{
    private static readonly ClassLabels s_classes = new("A", "B", "C");

    // Two visits of each of eight people. A person can change class. The last person is far from the others, so a mean or a
    // scale that included a held-out row would differ clearly.
    private static readonly double[] s_x =
    [
        0.1, 20, 0.5, 23, 1.2, 31, 1.9, 28, 2.1, 45, 2.0, 39, 0.4, 41, 1.1, 22,
        2.6, 27, 1.6, 36, 0.2, 30, 0.9, 44, 1.4, 25, 2.8, 33, 9.0, 80, 7.5, 95,
    ];

    private static readonly string[] s_y =
        ["A", "A", "B", "C", "C", "C", "A", "B", "C", "B", "A", "B", "B", "C", "C", "C"];

    // Both visits of a person are in one fold. Fold 2 holds out the fifth and the last person, who are never in class A.
    private static readonly int[] s_folds = [0, 0, 1, 1, 0, 0, 1, 1, 2, 2, 0, 0, 1, 1, 2, 2];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static ValidationScores Loss => new(ValidationScore.LogLoss);

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void ComparingTwoPenaltiesEqualsALoopWrittenByHand(int workers)
    {
        Assert.DoesNotContain("A", s_y.Where((_, row) => s_folds[row] == 2));
        double[] penalties = [30, 0.5];
        var scores = new ValidationScores(ValidationScore.LogLoss, ValidationScore.MulticlassAccuracy) { KeepModels = true };
        var selection = Validation.SelectBest(scores, Plans(s_classes, penalties), Matrix(s_x), s_y,
            Splits.FromAssignments(s_folds), new FitOptions { MaxDegreeOfParallelism = workers }, Token);

        // The loop uses neither a pipeline nor the validation code.
        var losses = new double[2];
        var probabilities = new double[2][];
        for (var plan = 0; plan < 2; plan++)
        {
            probabilities[plan] = new double[s_y.Length * 3];
            for (var fold = 0; fold < 3; fold++)
            {
                int[] training = Rows(row => s_folds[row] != fold);
                int[] test = Rows(row => s_folds[row] == fold);
                var (scaler, model) = FitByHand(training, penalties[plan]);
                var predicted = model.PredictProbabilities(scaler.Transform(Select(test)));
                var foldLoss = 0.0;
                for (var i = 0; i < test.Length; i++)
                {
                    for (var k = 0; k < 3; k++)
                    {
                        probabilities[plan][(test[i] * 3) + k] = predicted[i, k];
                    }

                    foldLoss -= Math.Log(predicted[i, "ABC".IndexOf(s_y[test[i]][0], StringComparison.Ordinal)]);
                }

                losses[plan] += foldLoss / s_y.Length;
                Assert.Equal(foldLoss / test.Length, selection.Scores[plan].FoldScores[fold], 1e-14);
                if (plan == 1)
                {
                    Assert.Equal(scaler.Means.ToArray(), selection.Best.FoldModels[fold].Standardizer.Means.ToArray());
                    AssertEqual(model, selection.Best.FoldModels[fold].Model);
                }
            }

            Assert.Equal(losses[plan], selection.Scores[plan].PooledScore, 1e-14);
        }

        Assert.True(losses[1] < losses[0]);
        Assert.Equal(1, selection.BestIndex);
        Assert.Equal(probabilities[1], Flatten(selection.Best));
        Assert.Equal(selection.Scores[1].PooledScore, selection.Best.PooledScore);
        Assert.Equal(s_folds, selection.Best.FoldAssignments);
        Assert.Equal(s_classes, selection.Best.Classes);

        // The column of A stays, although no test row of fold 2 has that class.
        var decisions = selection.Best.CountDecisions(2);
        Assert.Equal(0, s_classes.Labels.Sum(predicted => decisions.GetCount("A", predicted)));
        Assert.Equal(4, decisions.RowCount);

        var (finalScaler, winner) = FitByHand(Rows(_ => true), penalties[1]);
        AssertEqual(winner, selection.Model.Model);
        Assert.Equal(finalScaler.Scales.ToArray(), selection.Model.Standardizer.Scales.ToArray());
        var newRows = Matrix([1.5, 30, 0, 50, 20, 100]);
        Assert.Equal(winner.PredictProbabilities(finalScaler.Transform(newRows)).ToArray(),
            selection.Model.PredictProbabilities(newRows).ToArray());
    }

    [Fact]
    public void TheClassOrderMovesTheColumnsAndNotTheLoss()
    {
        double[] penalties = [30, 0.5];
        var split = Splits.FromAssignments(s_folds);
        var newRows = Matrix([1.5, 30, 0, 50, 20, 100]);
        var expected = Validation.SelectBest(Loss, Plans(s_classes, penalties), Matrix(s_x), s_y, split, null, Token);
        var predicted = expected.Model.PredictProbabilities(newRows);
        foreach (var order in new[] { "ACB", "BAC", "BCA", "CAB", "CBA" })
        {
            var classes = new ClassLabels([.. order.Select(label => label.ToString())]);
            var actual = Validation.SelectBest(Loss, Plans(classes, penalties), Matrix(s_x), s_y, split, null, Token);
            Assert.Equal(expected.BestIndex, actual.BestIndex);
            Assert.Equal(expected.Best.PredictedLabels, actual.Best.PredictedLabels);
            for (var plan = 0; plan < 2; plan++)
            {
                Assert.Equal(expected.Scores[plan].PooledScore, actual.Scores[plan].PooledScore, 1e-8);
            }

            var moved = actual.Model.PredictProbabilities(newRows);
            Assert.Equal(expected.Model.PredictLabels(newRows), actual.Model.PredictLabels(newRows));
            foreach (var label in s_classes.Labels)
            {
                var (from, to) = (s_classes.IndexOf(label), classes.IndexOf(label));
                for (var row = 0; row < s_y.Length; row++)
                {
                    Assert.Equal(expected.Best.Probabilities[row, from], actual.Best.Probabilities[row, to], 1e-7);
                }

                for (var row = 0; row < 3; row++)
                {
                    Assert.Equal(predicted[row, from], moved[row, to], 1e-7);
                }
            }
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void AFoldThatLosesAClassFailsBeforeAnyFit(int workers)
    {
        // Fold 1 holds out both rows of C.
        string[] y = ["A", "B", "C", "C", "A", "B"];
        var split = Splits.FromAssignments([0, 0, 1, 1, 2, 2]);
        var options = new FitOptions { MaxDegreeOfParallelism = workers };
        var plan = new DistanceClassifier(s_classes);
        var progress = new ValidationProgress();
        var scores = new ValidationScores(ValidationScore.LogLoss) { Progress = progress };
        Action[] calls =
        [
            () => Validation.SelectBest(scores, [plan, plan], Column(1, 2, 3, 4, 5, 6), y, split, options, Token),
            () => Validation.SelectBest(scores, SearchSpace.Grid([1, 2]), _ => plan, Column(1, 2, 3, 4, 5, 6), y, split,
                options, Token),
        ];
        foreach (var call in calls)
        {
            var error = Assert.Throws<ArgumentException>("split", call);
            Assert.StartsWith("The training rows of fold 1 have no example of class 'C'.", error.Message,
                StringComparison.Ordinal);
        }

        // With weights, a class also needs a training row with a weight above 0.
        string[] both = ["A", "B", "C", "A", "B", "C"];
        var weighted = Loss.WithWeights([1, 1, 1, 1, 0, 1]);
        var missing = Assert.Throws<ArgumentException>("scores", () => Validation.SelectBest(weighted, [plan],
            Column(1, 2, 3, 4, 5, 6), both, Splits.FromAssignments([0, 0, 0, 1, 1, 1]), options, Token));
        Assert.StartsWith("The training rows of fold 0 with a weight above 0 have no example of class 'B'.",
            missing.Message, StringComparison.Ordinal);
        Assert.Equal(0, plan.Fits);
    }

    [Fact]
    public void EveryPlanNeedsTheSameClassesInTheSameOrder()
    {
        var plan = new DistanceClassifier(s_classes);
        foreach (var classes in new[] { new ClassLabels("B", "A", "C"), new("A", "B", "C", "D"), new("A", "B", "c") })
        {
            var other = new DistanceClassifier(classes);
            var error = Assert.Throws<ArgumentException>("plans", () => Validation.SelectBest(Loss, [plan, plan, other],
                Matrix(s_x), s_y, Splits.KFold(2), null, Token));
            Assert.StartsWith("The plan at index 2 has other classes than the first plan, or has them in another order.",
                error.Message, StringComparison.Ordinal);
            error = Assert.Throws<ArgumentException>("plan", () => Validation.SelectBest(Loss, SearchSpace.Grid([10, 20]),
                size => size == 10 ? plan : other, Matrix(s_x), s_y, Splits.KFold(2), null, Token));
            Assert.StartsWith("The plan at index 1 (settings 20) has other classes", error.Message, StringComparison.Ordinal);
            Assert.Equal((0, 0), (plan.Fits, other.Fits));
        }

        // Another instance with the same labels in the same order is the same axis.
        var copy = new DistanceClassifier(new("A", "B", "C"));
        Assert.Equal(0, Validation.SelectBest(Loss, [plan, copy], Column(1, 5, 9, 2, 6, 10), ["A", "B", "C", "A", "B", "C"],
            Splits.KFold(2, shuffle: false), null, Token).BestIndex);
    }

    [Fact]
    public void ASearchOverSettingsEqualsTheListOfItsPlans()
    {
        double[] penalties = [30, 0.5, 0.5];
        var split = Splits.FromAssignments(s_folds);
        var options = new FitOptions { Seed = 7 };
        var list = Validation.SelectBest(Loss, Plans(s_classes, penalties), Matrix(s_x), s_y, split, options, Token);
        var search = Validation.SelectBest(Loss, SearchSpace.Grid(penalties), penalty => Plans(s_classes, [penalty])[0],
            Matrix(s_x), s_y, split, options, Token);
        Assert.Equal(7UL, search.Seed);
        Assert.Equal(7UL, search.Result.Best.Seed);
        Assert.Equal(penalties, search.Settings);

        // The last two plans are equal, so the first of them wins.
        Assert.Equal((1, 1), (list.BestIndex, search.Result.BestIndex));
        Assert.Equal(list.Scores.Select(scores => scores.PooledScore), search.Result.Scores.Select(scores => scores.PooledScore));
        Assert.Equal(Flatten(list.Best), Flatten(search.Result.Best));
        AssertEqual(list.Model.Model, search.Result.Model.Model);
    }

    [Fact]
    public void ABaselineAndAPipelineFitInOneList()
    {
        IMulticlassClassifier<IMulticlassClassificationModel>[] plans =
            [Classifiers.ClassShares(s_classes), Plans(s_classes, [0.5])[0], Classifiers.ClassShares(s_classes)];
        var selection = Validation.SelectBest(new ValidationScores(ValidationScore.MulticlassAccuracy, ValidationScore.LogLoss),
            plans, Matrix(s_x), s_y, Splits.FromAssignments(s_folds), null, Token);
        Assert.Equal(1, selection.BestIndex);
        Assert.IsType<FittedMulticlassClassificationPipeline<MultinomialLogisticClassificationModel>>(selection.Model);

        // The largest accuracy wins, and the report marks its plan.
        Assert.True(selection.Scores[1].PooledScore > selection.Scores[0].PooledScore);
        Assert.Contains("1 (best)", selection.ToString(), StringComparison.Ordinal);
        Assert.Contains("Accuracy", selection.ToString(), StringComparison.Ordinal);
        Assert.Contains("LogLoss", selection.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("fold mean", selection.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void WeightsReachTheFitsTheScoresAndTheRefit()
    {
        double[] x = [0, 10, 20, 2, 11, 22, 1, 14, 25];
        string[] y = ["A", "B", "C", "A", "B", "C", "A", "B", "C"];
        double[] weights = [1, 2, 0.5, 3, 1, 1, 0.25, 4, 2];
        var split = Splits.KFold(3, shuffle: false);
        var scores = Loss.WithWeights(weights);
        var plan = Pipeline.Start(Transforms.Standardize()).Then(new DistanceClassifier(s_classes));
        var selection = Validation.SelectBest(scores, [plan], Column(x), y, split, null, Token);
        var expected = Validation.CrossValidate(scores, plan, Column(x), y, split, null, Token);
        Assert.Equal(Flatten(expected), Flatten(selection.Best));
        Assert.Equal(expected.PooledScore, selection.Best.PooledScore);
        Assert.Equal(weights.Sum(), selection.Best.CountDecisions().TotalWeight);
        var refit = plan.FitWeighted(Column(x), y, weights, null, Token);
        Assert.Equal(refit.Model.Means, selection.Model.Model.Means);
        Assert.NotEqual(plan.Fit(Column(x), y, null, Token).Model.Means, selection.Model.Model.Means);

        // Multinomial logistic regression has no weighted fit. The error names the step inside the pipeline.
        IMulticlassClassifier<IMulticlassClassificationModel>[] mixed = [plan, Plans(s_classes, [1])[0]];
        var error = Assert.Throws<NotSupportedException>(() =>
            Validation.SelectBest(scores, mixed, Column(x), y, split, null, Token));
        Assert.Equal("The classifier 'MultinomialLogisticClassifier' does not support row weights.", error.Message);
        error = Assert.Throws<NotSupportedException>(() => Validation.SelectBest(scores, SearchSpace.Grid([0, 1]),
            index => mixed[index], Column(x), y, split, null, Token));
        Assert.StartsWith("The plan at index 1 (settings 1) cannot use weights: The classifier 'MultinomialLogistic",
            error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AFailedFitNamesThePlanAndThePlace()
    {
        double[] x = [0, 10, 20, 2, 11, 22];
        string[] y = ["A", "B", "C", "A", "B", "C"];
        var split = Splits.KFold(2, shuffle: false);
        var good = new DistanceClassifier(s_classes);
        var bad = new DistanceClassifier(s_classes) { OnFit = _ => throw new InvalidOperationException("No fit.") };
        var error = Assert.Throws<InvalidOperationException>(() =>
            Validation.SelectBest(Loss, [good, bad], Column(x), y, split, null, Token));
        Assert.Equal("The plan at index 1 failed on fold 0: No fit.", error.Message);

        // The two folds take two fits, so only the fit to all rows fails.
        DistanceClassifier? late = null;
        late = new DistanceClassifier(s_classes)
        {
            OnFit = _ =>
            {
                if (late!.Fits == 3)
                {
                    throw new InvalidOperationException("No fit.");
                }
            },
        };
        error = Assert.Throws<InvalidOperationException>(() =>
            Validation.SelectBest(Loss, [late], Column(x), y, split, null, Token));
        Assert.Equal("The plan at index 0 failed on all rows, after it had the best score: No fit.", error.Message);
    }

    [Fact]
    public void AModelWithClassesInAnotherOrderIsRefusedAfterTheLastFitToo()
    {
        double[] x = [0, 10, 20, 2, 11, 22];
        string[] y = ["A", "B", "C", "A", "B", "C"];
        var split = Splits.KFold(2, shuffle: false);
        foreach (var (wrongFrom, place) in new[] { (1, "on fold 0"), (3, "on all rows, after it had the best score") })
        {
            var error = Assert.Throws<InvalidOperationException>(() =>
                Validation.SelectBest(Loss, [new Reordering(wrongFrom)], Column(x), y, split, null, Token));
            Assert.Equal($"The plan at index 0 failed {place}: The fitted model must have the classes of its plan, in the "
                + "same order.", error.Message);
        }
    }

    [Fact]
    public void InvalidArgumentsFailBeforeAFit()
    {
        var plan = new DistanceClassifier(s_classes);
        DistanceClassifier[] plans = [plan];
        var x = Column(0, 10, 20, 2, 11, 22);
        string[] y = ["A", "B", "C", "A", "B", "C"];
        var split = Splits.KFold(2, shuffle: false);
        Assert.Throws<ArgumentNullException>("scores", () => Validation.SelectBest(null!, plans, x, y, split, null, Token));
        Assert.Throws<ArgumentNullException>("plans", () => Validation.SelectBest(Loss,
            (IReadOnlyList<IMulticlassClassifier<DistanceModel>>)null!, x, y, split, null, Token));
        Assert.Throws<ArgumentNullException>("features", () => Validation.SelectBest(Loss, plans, null!, y, split, null, Token));
        Assert.Throws<ArgumentNullException>("targets", () => Validation.SelectBest(Loss, plans, x, null!, split, null, Token));
        Assert.Throws<ArgumentNullException>("split", () => Validation.SelectBest(Loss, plans, x, y, null!, null, Token));
        Assert.Throws<ArgumentNullException>("space", () => Validation.SelectBest(Loss, (SearchSpace<int>)null!, _ => plan,
            x, y, split, null, Token));
        Assert.Throws<ArgumentNullException>("plan", () => Validation.SelectBest(Loss, SearchSpace.Grid([1]),
            (Func<int, IMulticlassClassifier<DistanceModel>>)null!, x, y, split, null, Token));
        Assert.Throws<ArgumentException>("plans", () =>
            Validation.SelectBest(Loss, Array.Empty<DistanceClassifier>(), x, y, split, null, Token));
        var error = Assert.Throws<ArgumentException>("plans", () =>
            Validation.SelectBest(Loss, [plan, null!], x, y, split, null, Token));
        Assert.StartsWith("The plan at index 1 is null.", error.Message, StringComparison.Ordinal);

        Assert.Throws<ArgumentException>("targets", () =>
            Validation.SelectBest(Loss, plans, x, ["A", "B", "C", "A", "B", "D"], split, null, Token));
        Assert.Throws<ArgumentException>("targets", () => Validation.SelectBest(Loss, plans, x, ["A", "B", "C"], split, null, Token));
        Assert.Throws<ArgumentException>("features", () =>
            Validation.SelectBest(Loss, plans, Column(0, 10, 20, double.NaN, 11, 22), y, split, null, Token));
        Assert.Throws<ArgumentException>("split", () =>
            Validation.SelectBest(Loss, plans, x, y, Splits.FromAssignments([0, 1]), null, Token));

        // A score for one number per row cannot read a matrix, and the search checks it before it draws any settings.
        error = Assert.Throws<ArgumentException>("scores", () => Validation.SelectBest(
            new ValidationScores(ValidationScore.BrierScore), plans, x, y, split, null, Token));
        Assert.Contains("does not support several declared classes", error.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>("scores", () => Validation.SelectBest(
            new ValidationScores(ValidationScore.BrierScore), SearchSpace.Sample<int>(1, _ => throw new InvalidOperationException()),
            _ => plan, x, y, split, null, Token));
        Assert.Throws<OperationCanceledException>(() => Validation.SelectBest(Loss, plans, x, y, split, null, new(true)));
        Assert.Equal(0, plan.Fits);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(3, 1)]
    [InlineData(1, 5)]
    public void CancellationDuringAFitStopsTheSearch(int workers, int cancelAt)
    {
        // The two plans take two fits each, so the fifth is the fit to all rows.
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        DistanceClassifier? plan = null;
        plan = new DistanceClassifier(s_classes)
        {
            OnFit = _ =>
            {
                // Two workers can both count their fits before either reads the count, so it can pass this number unseen.
                if (plan!.Fits >= cancelAt)
                {
                    source.Cancel();
                }
            },
        };
        var error = Assert.ThrowsAny<OperationCanceledException>(() => Validation.SelectBest(Loss, [plan, plan],
            Column(0, 10, 20, 2, 11, 22), ["A", "B", "C", "A", "B", "C"], Splits.KFold(2, shuffle: false),
            new FitOptions { MaxDegreeOfParallelism = workers }, source.Token));
        Assert.Equal(source.Token, error.CancellationToken);
    }

    private static MulticlassClassificationPipeline<MultinomialLogisticClassificationModel>[] Plans(ClassLabels classes,
        double[] penalties) => [.. penalties.Select(penalty =>
            Pipeline.Start(Transforms.Standardize()).Then(Classifiers.MultinomialLogistic(classes, penalty)))];

    private static (FittedStandardizer Scaler, MultinomialLogisticClassificationModel Model) FitByHand(int[] rows, double penalty)
    {
        var training = Select(rows);
        var scaler = Transforms.Standardize().Fit(training);
        var model = Classifiers.MultinomialLogistic(s_classes, penalty).Fit(scaler.Transform(training),
            [.. rows.Select(row => s_y[row])], cancellationToken: Token);
        return (scaler, model);
    }

    private static int[] Rows(Func<int, bool> includes) => [.. Enumerable.Range(0, s_y.Length).Where(includes)];

    private static Tensor<double> Select(int[] rows) => Matrix([.. rows.SelectMany(row => s_x[(2 * row)..][..2])]);

    private static Tensor<double> Matrix(double[] values) => Tensor.Create(values, [values.Length / 2, 2]);

    private static Tensor<double> Column(params double[] values) => Tensor.Create(values, [values.Length, 1]);

    private static double[] Flatten<TModel>(MulticlassValidationResult<TModel> result)
    {
        var values = new double[result.Probabilities.FlattenedLength];
        result.Probabilities.FlattenTo(values);
        return values;
    }

    private static void AssertEqual(MultinomialLogisticClassificationModel expected,
        MultinomialLogisticClassificationModel actual)
    {
        Assert.Equal(expected.Intercepts, actual.Intercepts);
        var (slopes, others) = (new double[expected.Slopes.FlattenedLength], new double[actual.Slopes.FlattenedLength]);
        expected.Slopes.FlattenTo(slopes);
        actual.Slopes.FlattenTo(others);
        Assert.Equal(slopes, others);
    }

    // Swaps the first two classes of the model, from a certain fit on.
    private sealed class Reordering(int wrongFrom) : MulticlassClassifier<DistanceModel>(s_classes)
    {
        private int _fits;

        protected override DistanceModel FitCore(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<int> targets,
            FitOptions options, CancellationToken cancellationToken) =>
            new(++_fits < wrongFrom ? Classes : new("B", "A", "C"), [1, 11, 21]);
    }
}
