// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

// MulticlassSelectionTests and MulticlassValidationTests cover the rules that do not depend on the kind of features.
public sealed class TextMulticlassTests
{
    private static readonly ClassLabels s_classes = new("billing", "delivery", "returns");

    // Two messages of each of six people. A person can write about two topics. Each name occurs in one person's messages.
    private static readonly string[] s_messages =
    [
        "invoice invoice ada", "parcel invoice ada", "refund parcel ben", "invoice card ben", "parcel parcel late cat",
        "refund refund cat", "card invoice card dov", "late parcel dov", "refund late eve", "refund card refund eve",
        "invoice late fay", "parcel fay",
    ];

    private static readonly string[] s_topics =
    [
        "billing", "delivery", "returns", "billing", "delivery", "returns",
        "billing", "delivery", "returns", "returns", "billing", "delivery",
    ];

    // Both messages of a person are in one fold. Fold 2 holds out Ada and Fay, who never write about returns.
    private static readonly int[] s_folds = [2, 2, 0, 0, 1, 1, 0, 0, 1, 1, 2, 2];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static ValidationScores Loss => new(ValidationScore.LogLoss);

    private const string None = "counts";
    private const string Scale = "scaled counts";
    private const string Weight = "weighted words";

    [Theory]
    [InlineData(None, 1)]
    [InlineData(None, 3)]
    [InlineData(Scale, 3)]
    [InlineData(Weight, 3)]
    public void ComparingTwoPenaltiesEqualsALoopWrittenByHand(string change, int workers)
    {
        Assert.DoesNotContain("returns", s_topics.Where((_, row) => s_folds[row] == 2));
        double[] penalties = [20, 0.2];
        var scores = new ValidationScores(ValidationScore.LogLoss, ValidationScore.MulticlassAccuracy) { KeepModels = true };
        var split = Splits.FromAssignments(s_folds);
        var options = new FitOptions { MaxDegreeOfParallelism = workers };
        var plans = Array.ConvertAll(penalties, penalty => Plan(change, penalty));
        var selection = Validation.SelectBest(scores, plans, s_messages, s_topics, split, options, Token);

        // The loop uses neither a pipeline nor the validation code.
        var losses = new double[2];
        var probabilities = new double[2][];
        for (var plan = 0; plan < 2; plan++)
        {
            probabilities[plan] = new double[s_topics.Length * 3];
            var correct = 0;
            for (var fold = 0; fold < 3; fold++)
            {
                int[] training = Rows(row => s_folds[row] != fold);
                int[] test = Rows(row => s_folds[row] == fold);
                var steps = FitByHand(change, penalties[plan], training);
                var predicted = steps.Model.PredictProbabilities(steps.Features(Select(s_messages, test)));
                var foldLoss = 0.0;
                for (var i = 0; i < test.Length; i++)
                {
                    double[] row = [predicted[i, 0], predicted[i, 1], predicted[i, 2]];
                    row.CopyTo(probabilities[plan], test[i] * 3);
                    var actual = Array.IndexOf(["billing", "delivery", "returns"], s_topics[test[i]]);
                    foldLoss -= Math.Log(row[actual]);
                    correct += Array.IndexOf(row, row.Max()) == actual ? 1 : 0;
                }

                losses[plan] += foldLoss / s_topics.Length;
                Assert.Equal(foldLoss / test.Length, selection.Scores[plan].FoldScores[fold], 1e-14);
                if (plan == 1)
                {
                    AssertSteps(steps, selection.Best.FoldModels[fold]);
                }
            }

            Assert.Equal(losses[plan], selection.Scores[plan].PooledScore, 1e-14);
            var single = Validation.CrossValidate(scores, plans[plan], s_messages, s_topics, split, options, Token);
            Assert.Equal(probabilities[plan], Flatten(single.Probabilities));
            Assert.Equal(selection.Scores[plan].PooledScore, single.PooledScore);
            Assert.Equal((double)correct / s_topics.Length, single.Metrics[1].PooledScore.Value, 1e-14);
        }

        Assert.True(losses[1] < losses[0]);
        Assert.Equal(1, selection.BestIndex);
        Assert.Equal(probabilities[1], Flatten(selection.Best.Probabilities));
        Assert.Equal(s_folds, selection.Best.FoldAssignments);
        Assert.Equal(s_classes, selection.Best.Classes);

        // The column of returns stays, although no test message of fold 2 is about them.
        var decisions = selection.Best.CountDecisions(2);
        Assert.Equal(0, s_classes.Labels.Sum(predicted => decisions.GetCount("returns", predicted)));
        Assert.Equal(4, decisions.RowCount);
        Assert.All(Rows(row => s_folds[row] == 2), row => Assert.InRange(selection.Best.Probabilities[row, 2], 1e-6, 1));

        AssertSteps(FitByHand(change, penalties[1], Rows(_ => true)), selection.Model);
    }

    [Theory]
    [InlineData(None)]
    [InlineData(Scale)]
    public void SparseAndDenseFitsGiveTheSameProbabilities(string change)
    {
        string[] test = ["parcel parcel refund", "unseen", ""];
        var fitted = Plan(change, 0.2, tolerance: 1e-12).Fit(s_messages, s_topics, cancellationToken: Token);
        var counts = Dense(fitted.WordCounter.Transform(s_messages), fitted.Scaler);
        var dense = Classifiers.MultinomialLogistic(s_classes, 0.2, 1e-12).Fit(counts, s_topics, cancellationToken: Token);
        var expected = dense.PredictProbabilities(Dense(fitted.WordCounter.Transform(test), fitted.Scaler));
        var actual = fitted.PredictProbabilities(test);
        Assert.Equal([3, 3], actual.Lengths);
        for (var row = 0; row < 3; row++)
        {
            for (var k = 0; k < 3; k++)
            {
                Assert.Equal(expected[row, k], actual[row, k], 1e-9);
            }
        }
    }

    [Fact]
    public void AHeldOutWordAndAnEmptyDocumentDoNotChangeTheWordsOrTheScales()
    {
        var plan = Plan(Scale, 0.2);
        var scores = new ValidationScores(ValidationScore.LogLoss) { KeepModels = true };

        // Two held-out messages have the same text, so its words would reach the minimum of two documents.
        var split = Splits.FromAssignments([.. s_messages.Select(_ => -1), 0, 0, 0]);
        var direct = plan.Fit(s_messages, s_topics, cancellationToken: Token);
        foreach (var heldOut in new[] { "unseen", "", "invoice invoice invoice unseen unseen" })
        {
            var report = Validation.CrossValidate(scores, plan, [.. s_messages, heldOut, heldOut, ""],
                [.. s_topics, "billing", "delivery", "returns"], split, cancellationToken: Token);
            var fold = Assert.Single(report.FoldModels);
            Assert.Equal(["ada", "ben", "card", "cat", "dov", "eve", "fay", "invoice", "late", "parcel", "refund"],
                fold.WordCounter.Words);
            Assert.Equal(direct.Scaler!.Scales.ToArray(), fold.Scaler!.Scales.ToArray());
            Assert.Equal(Flatten(direct.Model.Slopes), Flatten(fold.Model.Slopes));
            var expected = Flatten(direct.PredictProbabilities([heldOut, heldOut, ""]));
            Assert.Equal(expected, Flatten(report.Probabilities)[^9..]);
            Assert.Equal([null, null], report.PredictedLabels.Take(2));

            // Without a known word, a row has only the intercepts.
            if (heldOut is "unseen" or "")
            {
                Assert.Equal(expected[..3], expected[6..]);
            }
        }
    }

    [Fact]
    public void TheClassOrderMovesTheColumnsAndNotTheLoss()
    {
        double[] penalties = [20, 0.2];
        var split = Splits.FromAssignments(s_folds);
        var expected = Search(s_classes);
        foreach (var classes in new ClassLabels[] { new("returns", "billing", "delivery"), new("delivery", "billing", "returns") })
        {
            var actual = Search(classes);
            Assert.Equal(classes, actual.Model.Classes);
            Assert.Equal(expected.BestIndex, actual.BestIndex);
            Assert.Equal(expected.Best.PredictedLabels, actual.Best.PredictedLabels);
            Assert.Equal(expected.Best.PooledScore, actual.Best.PooledScore, 1e-8);
            foreach (var label in s_classes.Labels)
            {
                for (var row = 0; row < s_topics.Length; row++)
                {
                    Assert.Equal(expected.Best.Probabilities[row, s_classes.IndexOf(label)],
                        actual.Best.Probabilities[row, classes.IndexOf(label)], 1e-7);
                }
            }
        }

        MulticlassPlanSelection<FittedTextMulticlassClassificationPipeline<MultinomialLogisticClassificationModel>> Search(
            ClassLabels classes) => Validation.SelectBest(Loss,
                Array.ConvertAll(penalties, penalty => Plan(None, penalty, classes: classes)), s_messages, s_topics,
                split, null, Token);
    }

    [Fact]
    public void ATieGoesToTheClassDeclaredFirst()
    {
        // Validation decides from the probabilities, which are all equal here.
        foreach (var classes in new ClassLabels[] { s_classes, new("returns", "billing", "delivery") })
        {
            var plan = TextPipeline.Start(Transforms.CountWords()).Then(new EvenClassifier(classes));
            var report = Validation.CrossValidate(Loss, plan, s_messages, s_topics, Splits.FromAssignments(s_folds), null, Token);
            Assert.All(report.PredictedLabels, label => Assert.Equal(classes.Labels[0], label));
        }

        // Swapping the two words swaps the two classes, so a document without either gives each of them the same chance.
        var model = TextPipeline.Start(Transforms.CountWords()).Then(Classifiers.MultinomialLogistic(new("b", "a"), 1))
            .Fit(["x", "y"], ["a", "b"], cancellationToken: Token);
        Assert.Equal([0.5, 0.5], Flatten(model.PredictProbabilities(["z"])));
        Assert.Equal(["b", "b"], model.PredictLabels(["z", ""]));
    }

    [Fact]
    public void ASearchOverSettingsEqualsTheListOfItsPlans()
    {
        double[] penalties = [20, 0.2, 0.2];
        var split = Splits.FromAssignments(s_folds);
        var options = new FitOptions { Seed = 7 };
        var list = Validation.SelectBest(Loss, Array.ConvertAll(penalties, penalty => Plan(Weight, penalty)),
            s_messages, s_topics, split, options, Token);
        var search = Validation.SelectBest(Loss, SearchSpace.Grid(penalties), penalty => Plan(Weight, penalty),
            s_messages, s_topics, split, options, Token);
        Assert.Equal(7UL, search.Seed);
        Assert.Equal(penalties, search.Settings);

        // The last two plans are equal, so the first of them wins.
        Assert.Equal((1, 1), (list.BestIndex, search.Result.BestIndex));
        Assert.Equal(list.Scores.Select(scores => scores.PooledScore), search.Result.Scores.Select(scores => scores.PooledScore));
        Assert.Equal(Flatten(list.Best.Probabilities), Flatten(search.Result.Best.Probabilities));
    }

    [Fact]
    public void OnlyTheScoresCanUseWeights()
    {
        var plan = Plan(None, 0.2);
        var split = Splits.FromAssignments(s_folds);
        double[] weights = [1, 0, 2, 4, 1, 3, 1, 1, 0, 2, 5, 1];
        var plain = Validation.CrossValidate(Loss, plan, s_messages, s_topics, split, null, Token);
        var weighted = Validation.CrossValidate(Loss.WithWeights(weights, WeightUse.ScoreOnly), plan, s_messages, s_topics,
            split, null, Token);
        Assert.Equal(Flatten(plain.Probabilities), Flatten(weighted.Probabilities));
        var sum = 0.0;
        for (var row = 0; row < weights.Length; row++)
        {
            sum -= weights[row] * Math.Log(plain.Probabilities[row, s_classes.IndexOf(s_topics[row])]);
        }

        Assert.Equal(sum / weights.Sum(), weighted.PooledScore, 1e-14);

        foreach (var use in new[] { WeightUse.FitAndScore, WeightUse.FitOnly })
        {
            var scores = Loss.WithWeights(weights, use);
            Action[] calls =
            [
                () => Validation.CrossValidate(scores, plan, s_messages, s_topics, split, null, Token),
                () => Validation.SelectBest(scores, [plan], s_messages, s_topics, split, null, Token),
                () => Validation.SelectBest(scores, SearchSpace.Grid([1]), _ => plan, s_messages, s_topics, split, null, Token),
            ];
            Assert.All(calls, call => Assert.Contains("WordCounter",
                Assert.Throws<NotSupportedException>(call).Message, StringComparison.Ordinal));
        }
    }

    [Fact]
    public void InvalidInputsFailBeforeAFit()
    {
        var classifier = new EvenClassifier(s_classes);
        var plan = TextPipeline.Start(Transforms.CountWords()).Then(classifier);
        var other = TextPipeline.Start(Transforms.CountWords()).Then(new EvenClassifier(new("delivery", "billing", "returns")));
        var split = Splits.FromAssignments(s_folds);
        string[] missing = [.. s_messages[..^1], null!];
        string[] unknown = [.. s_topics[..^1], "private label"];

        Assert.Throws<ArgumentNullException>("documents", () => plan.Fit(null!, s_topics, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("targets", () => plan.Fit(s_messages, null!, cancellationToken: Token));
        Assert.Throws<ArgumentException>("documents", () => plan.Fit([], [], cancellationToken: Token));
        Assert.Throws<ArgumentException>("targets", () => plan.Fit(s_messages, s_topics[1..], cancellationToken: Token));
        Assert.Throws<ArgumentException>("documents", () => plan.Fit(missing, s_topics, cancellationToken: Token));
        Assert.Throws<ArgumentException>("targets", () => plan.Fit(["a", "b"], ["billing", "returns"], cancellationToken: Token));
        AssertUnknown(() => plan.Fit(s_messages, unknown, cancellationToken: Token));

        // Each of these calls gets one invalid argument.
        Action<string[], string[], ValidationSplit>[] calls =
        [
            (documents, targets, folds) => Validation.CrossValidate(Loss, plan, documents, targets, folds, null, Token),
            (documents, targets, folds) => Validation.SelectBest(Loss, [plan], documents, targets, folds, null, Token),
            (documents, targets, folds) =>
                Validation.SelectBest(Loss, SearchSpace.Grid([1]), _ => plan, documents, targets, folds, null, Token),
        ];
        foreach (var call in calls)
        {
            Assert.Throws<ArgumentNullException>("documents", () => call(null!, s_topics, split));
            Assert.Throws<ArgumentNullException>("targets", () => call(s_messages, null!, split));
            Assert.Throws<ArgumentNullException>("split", () => call(s_messages, s_topics, null!));
            Assert.Throws<ArgumentException>("documents", () => call(missing, s_topics, split));
            Assert.Throws<ArgumentException>("targets", () => call(s_messages[1..], s_topics, split));
            AssertUnknown(() => call(s_messages, unknown, split));

            // Fold 0 holds out every message about returns.
            var error = Assert.Throws<ArgumentException>("split", () => call(s_messages, s_topics,
                Splits.FromAssignments([1, 1, 0, 1, 1, 0, 1, 1, 0, 0, 1, 1])));
            Assert.StartsWith("The training rows of fold 0 have no example of class 'returns'.", error.Message,
                StringComparison.Ordinal);
        }

        Assert.StartsWith("The plan at index 1 has other classes than the first plan, or has them in another order.",
            Assert.Throws<ArgumentException>("plans", () => Validation.SelectBest(Loss, [plan, other], s_messages, s_topics,
                split, null, Token)).Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentNullException>("scores", () =>
            Validation.CrossValidate(null!, plan, s_messages, s_topics, split, null, Token));
        Assert.Throws<ArgumentNullException>("plan", () => Validation.CrossValidate(Loss,
            (TextMulticlassClassificationPipeline<EvenModel>)null!, s_messages, s_topics, split, null, Token));
        Assert.Throws<ArgumentNullException>("pipeline", () => ((TextPipeline)null!).Then(classifier));
        Assert.Throws<ArgumentNullException>("multiclassClassifier", () => TextPipeline.Start(Transforms.CountWords())
            .Then((ISparseMulticlassClassifier<EvenModel>)null!));
        Assert.Equal(0, classifier.Fits);

        // The message must not repeat the label, which can be personal data.
        static void AssertUnknown(Action call) => Assert.DoesNotContain("private label",
            Assert.Throws<ArgumentException>("targets", call).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void PredictionChecksTheDocumentsAndTheDestination()
    {
        var model = Plan(None, 0.2).Fit(s_messages, s_topics, cancellationToken: Token);
        Assert.Throws<ArgumentNullException>("documents", () => model.PredictProbabilities(null!));
        Assert.Throws<ArgumentNullException>("documents", () => model.PredictLabels(null!));
        Assert.Throws<ArgumentNullException>("documents", () => model.PredictProbabilitiesInto(null!, new double[3]));
        Assert.Throws<ArgumentException>("documents", () => model.PredictLabels(["parcel", null!]));
        foreach (var length in new[] { 0, 2, 5, 7 })
        {
            Assert.Throws<ArgumentException>("destination", () =>
                model.PredictProbabilitiesInto(["parcel", "card"], new double[length]));
        }

        // This model does not check the length itself.
        var even = TextPipeline.Start(Transforms.CountWords()).Then(new EvenClassifier(s_classes))
            .Fit(s_messages, s_topics, cancellationToken: Token);
        Assert.Throws<ArgumentException>("destination", () => even.PredictProbabilitiesInto(["parcel"], new double[4]));

        var buffer = new double[6];
        model.PredictProbabilitiesInto(["parcel", "card"], buffer);
        Assert.Equal(Flatten(model.PredictProbabilities(["parcel", "card"])), buffer);
        Assert.Empty(model.PredictLabels([]));
        Assert.Equal([0, 3], model.PredictProbabilities([]).Lengths);
    }

    [Fact]
    public void AFoldWithoutAWordNamesThePlanAndTheFold()
    {
        // Each training set has every word once, so no word reaches the minimum of two documents.
        string[] documents = ["a", "b", "c", "a", "b", "c"];
        string[] topics = [.. s_classes.Labels, .. s_classes.Labels];
        var start = TextPipeline.Start(Transforms.CountWords(minDocuments: 2));
        var classifier = new EvenClassifier(s_classes);
        var error = Assert.Throws<InvalidOperationException>(() => Validation.SelectBest(Loss,
            [TextPipeline.Start(Transforms.CountWords()).Then(classifier), start.Then(classifier)], documents, topics,
            Splits.FromAssignments([0, 0, 0, 1, 1, 1]), null, Token));
        Assert.Contains("index 1", error.Message, StringComparison.Ordinal);
        Assert.Contains("fold 0", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ACancellationThatTheClassifierIgnoresStopsThePipeline()
    {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var classifier = new EvenClassifier(s_classes) { OnFit = source.Cancel };
        var plan = TextPipeline.Start(Transforms.CountWords()).Then(classifier);
        Assert.Throws<OperationCanceledException>(() => plan.Fit(s_messages, s_topics, cancellationToken: source.Token));
        Assert.Equal(1, classifier.Fits);
    }

    [Fact]
    public void AModelWithClassesInAnotherOrderIsRefused()
    {
        var plan = TextPipeline.Start(Transforms.CountWords())
            .Then(new EvenClassifier(s_classes) { ModelClasses = new("delivery", "billing", "returns") });
        Assert.Contains("in the same order", Assert.Throws<InvalidOperationException>(() =>
            plan.Fit(s_messages, s_topics, cancellationToken: Token)).Message, StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() => Validation.CrossValidate(Loss, plan, s_messages, s_topics,
            Splits.FromAssignments(s_folds), null, Token));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void CancellationStopsTheFitAndTheSearch(int workers)
    {
        var split = Splits.FromAssignments(s_folds);
        var options = new FitOptions { MaxDegreeOfParallelism = workers };
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        var plan = TextPipeline.Start(Transforms.CountWords()).Then(new EvenClassifier(s_classes));
        Assert.ThrowsAny<OperationCanceledException>(() => plan.Fit(s_messages, s_topics, options, canceled.Token));
        Assert.ThrowsAny<OperationCanceledException>(() =>
            Validation.CrossValidate(Loss, plan, s_messages, s_topics, split, options, canceled.Token));

        using var source = new CancellationTokenSource();
        var classifier = new EvenClassifier(s_classes) { OnFit = source.Cancel };
        var stopping = TextPipeline.Start(Transforms.CountWords()).Then(classifier);
        Assert.ThrowsAny<OperationCanceledException>(() =>
            Validation.SelectBest(Loss, [stopping, stopping], s_messages, s_topics, split, options, source.Token));
        Assert.InRange(classifier.Fits, 1, workers);
    }

    private static TextMulticlassClassificationPipeline<MultinomialLogisticClassificationModel> Plan(string change,
        double penalty, double tolerance = 1e-8, ClassLabels? classes = null)
    {
        var start = TextPipeline.Start(Transforms.CountWords(minDocuments: 2));
        var changed = change switch
        {
            Scale => start.Then(Transforms.ScaleSparse()),
            Weight => start.Then(Transforms.WeightWords()),
            _ => start,
        };
        return changed.Then(Classifiers.MultinomialLogistic(classes ?? s_classes, penalty, tolerance));
    }

    private sealed record Steps(FittedWordCounter Words, FittedWordWeighter? Weighter, FittedSparseScaler? Scaler,
        MultinomialLogisticClassificationModel Model)
    {
        public SparseMatrix<double> Features(string[] documents) => Changed(Words.Transform(documents), Weighter, Scaler);
    }

    private static SparseMatrix<double> Changed(SparseMatrix<double> counts, FittedWordWeighter? weighter,
        FittedSparseScaler? scaler) => weighter?.Transform(counts) ?? scaler?.Transform(counts) ?? counts;

    private static Steps FitByHand(string change, double penalty, int[] rows)
    {
        var training = Select(s_messages, rows);
        var words = Transforms.CountWords(minDocuments: 2).Fit(training);
        var counts = words.Transform(training);
        var weighter = change == Weight ? Transforms.WeightWords().Fit(counts) : null;
        var scaler = change == Scale ? Transforms.ScaleSparse().Fit(counts) : null;
        var model = Classifiers.MultinomialLogistic(s_classes, penalty, 1e-8).Fit(Changed(counts, weighter, scaler),
            Select(s_topics, rows), cancellationToken: Token);
        return new(words, weighter, scaler, model);
    }

    private static void AssertSteps(Steps expected,
        FittedTextMulticlassClassificationPipeline<MultinomialLogisticClassificationModel> actual)
    {
        Assert.Equal(expected.Words.Words, actual.WordCounter.Words);
        Assert.Equal(expected.Weighter?.Weights.ToArray(), actual.Weighter?.Weights.ToArray());
        Assert.Equal(expected.Scaler?.Scales.ToArray(), actual.Scaler?.Scales.ToArray());
        Assert.Equal(Flatten(expected.Model.Slopes), Flatten(actual.Model.Slopes));
        Assert.Equal(expected.Model.Intercepts, actual.Model.Intercepts);
        string[] later = ["late refund parcel", "unseen", ""];
        Assert.Equal(Flatten(expected.Model.PredictProbabilities(expected.Features(later))),
            Flatten(actual.PredictProbabilities(later)));
        Assert.Equal(expected.Model.PredictLabels(expected.Features(later)), actual.PredictLabels(later));
    }

    private static int[] Rows(Func<int, bool> include) => [.. Enumerable.Range(0, s_topics.Length).Where(include)];

    private static string[] Select(string[] values, int[] rows) => Array.ConvertAll(rows, row => values[row]);

    private static double[] Flatten(ReadOnlyTensorSpan<double> values)
    {
        var flat = new double[values.FlattenedLength];
        values.FlattenTo(flat);
        return flat;
    }

    private static Tensor<double> Dense(SparseMatrix<double> counts, FittedSparseScaler? scaler)
    {
        var values = new double[counts.RowCount * counts.ColumnCount];
        for (var row = 0; row < counts.RowCount; row++)
        {
            var columns = counts.RowColumns(row);
            for (var i = 0; i < columns.Length; i++)
            {
                values[(row * counts.ColumnCount) + columns[i]] =
                    counts.RowValues(row)[i] / (scaler is null ? 1 : scaler.Scales[columns[i]]);
            }
        }

        return Tensor.Create(values, [counts.RowCount, counts.ColumnCount]);
    }

    // Gives every class the same probability.
    private sealed class EvenClassifier(ClassLabels classes) : ISparseMulticlassClassifier<EvenModel>
    {
        private int _fits;

        public int Fits => _fits;

        public Action? OnFit { get; init; }

        public ClassLabels? ModelClasses { get; init; }

        public ClassLabels Classes => classes;

        public EvenModel Fit(SparseMatrix<double> features, string[] targets, FitOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _fits);
            OnFit?.Invoke();
            return new EvenModel(features.ColumnCount, ModelClasses ?? classes);
        }
    }

    private sealed class EvenModel(int features, ClassLabels classes) : ISparseMulticlassClassificationModel
    {
        public int FeatureCount => features;

        public ClassLabels Classes => classes;

        public Tensor<double> PredictProbabilities(SparseMatrix<double> features)
        {
            var values = new double[features.RowCount * classes.Count];
            PredictProbabilitiesInto(features, values);
            return Tensor.Create(values, [features.RowCount, classes.Count]);
        }

        public void PredictProbabilitiesInto(SparseMatrix<double> features, Span<double> destination) =>
            destination.Fill(1.0 / classes.Count);

        public string[] PredictLabels(SparseMatrix<double> features) =>
            [.. Enumerable.Repeat(classes.Labels[0], features.RowCount)];
    }
}
