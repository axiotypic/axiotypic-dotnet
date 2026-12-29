// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

public sealed class TextSelectionTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static readonly FitOptions s_options = new() { Seed = 47, MaxDegreeOfParallelism = 3 };
    private static readonly string[] s_documents =
    [
        "fruit red apple", "fruit green fig", "fruit plum pear", "fruit green apple",
        "fruit plum apple", "fruit red pear", "fruit red plum plum", "fruit pear",
        "fruit apple apple", "fruit yellow apple", "fruit green pear", "fruit yellow plum",
    ];
    private static readonly double[] s_targets = [3, 0, 1, 2, 4, 6, 1, 7, 3, 9, 7, 5];
    private static readonly int[] s_folds = [1, 2, 0, 2, 0, 1, 0, 1, 2, 1, 2, 0];
    private static readonly ValidationSplit s_split = Splits.FromAssignments(s_folds);
    private static readonly int[] s_minimums = [1, 2];
    private static readonly double[] s_penalties = [0.25, 5];
    private static readonly bool[] s_scaling = [false, true];
    private static readonly ValidationScores s_scores = new(ValidationScore.RootMeanSquaredError,
        ValidationScore.MeanAbsoluteError)
    {
        KeepModels = true,
        IncludeTrainingScores = true,
        IncludeTimings = true,
    };

    private static TextRegressionPipeline<SparseRidgeRegressionModel> Plan(int minimum, double penalty, bool scale)
    {
        var start = TextPipeline.Start(Transforms.CountWords(minimum));
        return (scale ? start.Then(Transforms.ScaleSparse()) : start).Then(Regressors.SparseRidge(penalty));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EachSearchMatchesFittingTheTrainingDocumentsByHand(bool weighted)
    {
        var plans = (from minimum in s_minimums
                     from penalty in s_penalties
                     from scale in s_scaling
                     select Plan(minimum, penalty, scale)).ToArray();
        double[] weights = [3, 1, 2, 6, 1, 4, 8, 2, 3, 1, 5, 7];
        var scores = weighted ? s_scores.WithWeights(weights, WeightUse.ScoreOnly) : s_scores;
        int[] all = [.. Enumerable.Range(0, s_documents.Length)];
        var selection = Validation.SelectBest(scores, plans, s_documents, s_targets, s_split, s_options, Token);
        var expected = Compare(all, s_folds, selection.Scores, selection.Seed);
        Assert.Equal(expected, selection.BestIndex);
        AssertModel(Fit(expected, all, selection.Seed), selection.Model);

        int[] inner = [1, 0, 0, 1, 1, 0, 1, 0];
        var result = Validation.EvaluateSelection(scores, plans, s_documents, s_targets, s_split,
            _ => Splits.FromAssignments(inner), s_options, Token);
        Assert.Equal(s_folds, result.Outer.FoldAssignments);
        Assert.Equal(3, result.Outer.Timings.Count);
        var predictions = new double[all.Length];
        foreach (var (fold, choice) in result.Selections.Index())
        {
            int[] train = [.. all.Where(i => s_folds[i] != fold)];
            int[] test = [.. all.Where(i => s_folds[i] == fold)];
            Assert.Equal(test, choice.TestRows);
            var best = Compare(train, inner, choice.Scores, choice.Seed);
            Assert.Equal(best, choice.BestIndex);
            var refit = Fit(best, train, choice.Seed);
            AssertModel(refit, result.Outer.FoldModels[fold]);
            var estimates = refit.Predict(Documents(test));
            for (var i = 0; i < test.Length; i++)
            {
                predictions[test[i]] = estimates[i];
            }

            Assert.Equal(Error(test, estimates), result.Outer.FoldScores[fold]);
            Assert.Equal(Error(train, refit.Predict(Documents(train))),
                result.Outer.Metrics[0].TrainingScores[fold].Value);
        }

        Assert.Equal(predictions, result.Outer.Predictions);
        Assert.Equal(Error(all, predictions), result.Outer.PooledScore);

        static string[] Documents(int[] rows) => Array.ConvertAll(rows, row => s_documents[row]);
        static double[] Targets(int[] rows) => Array.ConvertAll(rows, row => s_targets[row]);
        double[] Weights(int[] rows) => Array.ConvertAll(rows, row => weights[row]);

        FittedTextPipeline<SparseRidgeRegressionModel> Fit(int plan, int[] rows, ulong seed) =>
            plans[plan].Fit(Documents(rows), Targets(rows), new FitOptions { Seed = seed }, Token);

        double Error(int[] rows, double[] estimates) => weighted
            ? Metrics.RootMeanSquaredError(Targets(rows), estimates, Weights(rows))
            : Metrics.RootMeanSquaredError(Targets(rows), estimates);

        int Compare(int[] rows, int[] assignments, IReadOnlyList<PlanScores> reports, ulong seed)
        {
            var errors = new double[plans.Length];
            for (var plan = 0; plan < plans.Length; plan++)
            {
                var pooled = new double[rows.Length];
                var report = reports[plan];
                var folds = assignments.Max() + 1;
                Assert.Equal(folds, report.Timings.Count);
                for (var fold = 0; fold < folds; fold++)
                {
                    int[] train = [.. rows.Where((_, i) => assignments[i] != fold)];
                    int[] test = [.. rows.Where((_, i) => assignments[i] == fold)];
                    var fitted = Fit(plan, train, seed);
                    var estimates = fitted.Predict(Documents(test));
                    Assert.Equal(Error(test, estimates), report.FoldScores[fold]);
                    Assert.Equal(Error(train, fitted.Predict(Documents(train))),
                        report.Metrics[0].TrainingScores[fold].Value);
                    for (int i = 0, j = 0; i < rows.Length; i++)
                    {
                        if (assignments[i] == fold)
                        {
                            pooled[i] = estimates[j++];
                        }
                    }
                }

                errors[plan] = Error(rows, pooled);
                Assert.Equal(errors[plan], report.PooledScore);
                var absolute = weighted ? Metrics.MeanAbsoluteError(Targets(rows), pooled, Weights(rows))
                    : Metrics.MeanAbsoluteError(Targets(rows), pooled);
                Assert.Equal(absolute, report.Metrics[1].PooledScore.Value);
            }

            return Array.IndexOf(errors, errors.Min());
        }

        static void AssertModel(FittedTextPipeline<SparseRidgeRegressionModel> manual,
            FittedTextPipeline<SparseRidgeRegressionModel> actual)
        {
            Assert.Equal(manual.WordCounter.Words, actual.WordCounter.Words);
            Assert.Equal(manual.Scaler?.Scales.ToArray(), actual.Scaler?.Scales.ToArray());
            Assert.Equal(manual.Model.Penalty, actual.Model.Penalty);
            Assert.Equal(manual.Model.Intercept, actual.Model.Intercept);
            Assert.Equal(manual.Model.Slopes.ToArray(), actual.Model.Slopes.ToArray());
        }
    }

    [Fact]
    public void TheFinalFitLearnsWordsFromAllDocumentsAndCanBeSaved()
    {
        var plan = Plan(1, 0.5, true);
        var selection = Validation.SelectBest(s_scores, [plan, plan], s_documents, s_targets, s_split, s_options, Token);
        Assert.Equal(0, selection.BestIndex);
        Assert.DoesNotContain("plum", selection.FoldModels[0].WordCounter.Words);
        var final = selection.Model;
        Assert.Contains("plum", final.WordCounter.Words);
        Assert.Equal(0.5, final.Model.Penalty);
        string[] future = ["plum", "red pear", "", "kiwi"];
        var prediction = final.Predict(future);
        Assert.Equal(plan.Fit(s_documents, s_targets, s_options, Token).Predict(future), prediction);

        using var stream = new MemoryStream();
        final.Save(stream);
        stream.Position = 0;
        var restored = TextPipeline.Load<SparseRidgeRegressionModel>(stream);
        Assert.Equal(final.WordCounter.Words, restored.WordCounter.Words);
        Assert.Equal(final.Scaler!.Scales.ToArray(), restored.Scaler!.Scales.ToArray());
        Assert.Equal(final.Model.Slopes.ToArray(), restored.Model.Slopes.ToArray());
        Assert.Equal(prediction, restored.Predict(future));
    }

    [Fact]
    public void ASeedReplaysTheSameSearchWithOneOrSeveralWorkers()
    {
        var plans = new[] { Plan(1, 0.25, true), Plan(2, 5, false) };
        var split = Splits.KFold(3);
        var byMetric = Validation.EvaluateSelection(plans, s_documents, s_targets, split, _ => Splits.KFold(2),
            Metrics.MeanAbsoluteError, BestScore.Smallest, ComparedScore.MeanOfFolds, s_options, Token);
        var scores = new ValidationScores(new ValidationScore("error", Metrics.MeanAbsoluteError, BestScore.Smallest,
            ComparedScore.MeanOfFolds));
        var replay = Validation.EvaluateSelection(scores, plans, s_documents, s_targets, split, _ => Splits.KFold(2),
            new FitOptions { Seed = byMetric.Outer.Seed }, Token);
        Assert.Empty(replay.Outer.FoldModels);
        Assert.Equal(byMetric.Outer.FoldAssignments, replay.Outer.FoldAssignments);
        Assert.Equal(byMetric.Outer.Predictions, replay.Outer.Predictions);
        foreach (var (first, second) in byMetric.Selections.Zip(replay.Selections))
        {
            Assert.Equal(first.Seed, second.Seed);
            Assert.Equal(first.BestIndex, second.BestIndex);
            Assert.Equal(first.Scores.Min(plan => plan.MeanFoldScore), second.Scores[second.BestIndex].MeanFoldScore);
            foreach (var (a, b) in first.Scores.Zip(second.Scores))
            {
                Assert.Equal(a.FoldScores, b.FoldScores);
            }
        }
    }

    [Fact]
    public void AnEmptyVocabularyNamesThePlanAndFold()
    {
        // All twelve documents contain fruit, but a fit has eight documents or just four in an inner fold.
        var valid = Plan(1, 1, false);
        var error = Assert.Throws<InvalidOperationException>(() =>
            Validation.SelectBest([valid, Plan(9, 1, true)], s_documents, s_targets, s_split,
                Metrics.RootMeanSquaredError, BestScore.Smallest, options: s_options, cancellationToken: Token));
        Assert.Contains("plan at index 1", error.Message, StringComparison.Ordinal);
        Assert.Contains("on fold 0", error.Message, StringComparison.Ordinal);
        Assert.Equal("documents", Assert.IsType<ArgumentException>(error.InnerException).ParamName);

        error = Assert.Throws<InvalidOperationException>(() =>
            Validation.EvaluateSelection(s_scores, [valid, Plan(5, 1, false)], s_documents, s_targets, s_split,
                _ => Splits.KFold(2), s_options, Token));
        Assert.Contains("outer fold 0", error.Message, StringComparison.Ordinal);
        Assert.Contains("plan at index 1", error.Message, StringComparison.Ordinal);
        Assert.Contains("on fold 0", error.Message, StringComparison.Ordinal);
        Assert.Contains("No word occurs in 5 documents", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void OnlyScoringCanUseWeights()
    {
        var plan = Plan(2, 1, true);
        double[] weights = [.. s_folds.Select(fold => fold == 0 ? 0.0 : 1.0)];
        var both = s_scores.WithWeights(weights);
        var fit = s_scores.WithWeights(weights, WeightUse.FitOnly);
        var error = Assert.Throws<NotSupportedException>(() =>
            Validation.CrossValidate(both, plan, s_documents, s_targets, s_split, s_options, Token));
        Assert.Contains(nameof(WordCounter), error.Message, StringComparison.Ordinal);
        Assert.Throws<NotSupportedException>(() =>
            Validation.SelectBest(fit, [plan], s_documents, s_targets, s_split, s_options, Token));
        Assert.Throws<NotSupportedException>(() =>
            Validation.EvaluateSelection(both, [plan], s_documents, s_targets, s_split,
                _ => throw new InvalidOperationException(), s_options, Token));

        var scoreOnly = s_scores.WithWeights(weights, WeightUse.ScoreOnly);
        var report = Validation.CrossValidate(scoreOnly, plan, s_documents, s_targets, s_split, s_options, Token);
        Assert.Equal(3, report.FoldModels.Count);
        Assert.DoesNotContain("plum", report.FoldModels[0].WordCounter.Words);
        Assert.Contains("plum", report.FoldModels[1].WordCounter.Words);
        Assert.True(double.IsNaN(report.FoldScores[0]));
        Assert.True(double.IsFinite(report.PooledScore));
        var failure = Assert.Throws<InvalidOperationException>(() =>
            Validation.SelectBest(scoreOnly, [plan], s_documents, s_targets, s_split, s_options, Token));
        Assert.Contains("RootMeanSquaredError", failure.Message, StringComparison.Ordinal);
        Assert.Contains("fold 0", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void InvalidDocumentsAndCancellationStopBeforeTheSearch()
    {
        var plans = new[] { Plan(1, 1, false) };
        var documents = (string[])s_documents.Clone();
        documents[4] = null!;
        var error = Assert.Throws<ArgumentException>("documents", () =>
            Validation.EvaluateSelection(s_scores, plans, documents, s_targets, s_split,
                _ => throw new InvalidOperationException(), s_options, Token));
        Assert.Contains("Document 4", error.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentNullException>("documents", () =>
            Validation.CrossValidate(s_scores, plans[0], null!, s_targets, s_split, s_options, Token));
        Assert.Throws<ArgumentException>("targets", () =>
            Validation.SelectBest(s_scores, plans, s_documents, s_targets[..^1], s_split, s_options, Token));
        Assert.Throws<ArgumentException>("scores", () => Validation.SelectBest(
            new ValidationScores(ValidationScore.LogLoss), plans, s_documents, s_targets, s_split, s_options, Token));
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.Throws<OperationCanceledException>(() =>
            Validation.SelectBest(s_scores, plans, s_documents, s_targets, s_split, s_options, stop.Token));
    }

    [Fact]
    public void ATestDocumentCannotMakeATrainingWordReachTheMinimum()
    {
        // Fig occurs in one training document and three times in a single test document.
        string[] documents = ["fig fig fig", "fig apple", "pear apple", "pear"];
        double[] targets = [1, 4, 2, 3];
        var split = Splits.FromAssignments([0, -1, -1, -1]);
        var choice = Validation.SelectBest(s_scores, [Plan(2, 1, true)], documents, targets, split, s_options, Token);
        Assert.Equal(["apple", "pear"], choice.FoldModels[0].WordCounter.Words);
        Assert.Equal(choice.FoldModels[0].Model.Intercept, choice.Predictions[0]);
        Assert.Equal(["apple", "fig", "pear"], choice.Model.WordCounter.Words);
    }

    [Fact]
    public void AnOuterTestWordCannotChangeTheSearchOrTheRefit()
    {
        // Only the four test documents contain plum.
        var split = Splits.FromAssignments(Array.ConvertAll(s_folds, fold => fold == 0 ? 0 : -1));
        var plans = new[] { Plan(1, 1, true), Plan(2, 0.5, true) };
        var original = Run(s_documents);
        var changed = Run(Array.ConvertAll(s_documents, text => text.Replace("plum", "kiwi", StringComparison.Ordinal)));
        var model = Assert.Single(original.Outer.FoldModels);
        var other = Assert.Single(changed.Outer.FoldModels);
        Assert.DoesNotContain("plum", model.WordCounter.Words);
        Assert.DoesNotContain("kiwi", other.WordCounter.Words);
        Assert.Equal(model.WordCounter.Words, other.WordCounter.Words);
        Assert.Equal(model.Scaler!.Scales.ToArray(), other.Scaler!.Scales.ToArray());
        Assert.Equal(model.Model.Slopes.ToArray(), other.Model.Slopes.ToArray());
        Assert.Equal(original.Outer.Predictions, changed.Outer.Predictions);
        var choice = Assert.Single(original.Selections);
        var again = Assert.Single(changed.Selections);
        Assert.Equal(choice.BestIndex, again.BestIndex);
        Assert.Equal(choice.Seed, again.Seed);
        foreach (var (first, second) in choice.Scores.Zip(again.Scores))
        {
            Assert.Equal(first.FoldScores, second.FoldScores);
            Assert.Equal(first.PooledScore, second.PooledScore);
        }

        NestedValidationResult<FittedTextPipeline<SparseRidgeRegressionModel>> Run(string[] documents) =>
            Validation.EvaluateSelection(s_scores, plans, documents, s_targets, split, _ => Splits.KFold(2), s_options, Token);
    }
}
