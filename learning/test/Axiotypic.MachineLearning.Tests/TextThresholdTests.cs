// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Concurrent;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.MachineLearning;

public sealed class TextThresholdTests
{
    private const double FalseAlarm = 1;
    private const double Miss = 4;

    // Six authors wrote three messages each. Only that author signs with the name at the end.
    private static readonly int[] s_authors = [0, 1, 2, 3, 4, 5, 0, 1, 2, 3, 4, 5, 0, 1, 2, 3, 4, 5];
    private static readonly string[] s_documents =
    [
        "parcel refund thanks ann", "thanks thanks thanks bob", "parcel refund thanks cat",
        "thanks thanks parcel dan", "broken parcel eve", "parcel thanks fay",
        "broken late ann", "parcel bob", "late parcel refund cat", "parcel dan", "late eve", "parcel thanks fay",
        "thanks ann", "thanks thanks parcel bob", "thanks cat", "broken refund broken dan", "refund eve", "thanks thanks late fay",
    ];
    private static readonly double[] s_labels = [2, 2, 2, 2, 2, 2, 7, 7, 7, 2, 7, 2, 2, 2, 7, 7, 7, 2];

    // Whole numbers keep the weighted costs exact.
    private static readonly double[] s_weights = [1, 2, 1, 3, 1, 1, 2, 1, 5, 1, 0, 2, 1, 1, 2, 4, 1, 3];
    private static readonly int[] s_rows = [.. Enumerable.Range(0, s_documents.Length)];
    private static readonly FitOptions s_options = new() { Seed = 1485, MaxDegreeOfParallelism = 3 };
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false, false, true)]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    [InlineData(true, true, true)]
    public void EachChoiceMatchesANestedLoopWrittenByHand(bool scale, bool weighted, bool tieIsPositive)
    {
        double[] penalties = [3, 0.03, 0.3];
        var rule = new LabelRule(7, 2);
        var search = new ThresholdSearch(ValidationScore.TotalCost(new LabelRule(7, 2, 0.5, tieIsPositive), FalseAlarm, Miss));
        search = weighted ? search.WithWeights(s_weights, WeightUse.ScoreOnly) : search;
        var plans = Array.ConvertAll(penalties, penalty => Plan(Classifiers.Logistic(penalty, rule), scale));

        // Authors 0 and 3 form the first outer fold. Inner fold 0 has the remaining authors below 3.
        int[] outer = Array.ConvertAll(s_authors, author => author % 3);
        var report = Validation.EvaluateThreshold(plans, s_documents, s_labels, Splits.FromAssignments(outer),
            rows => Splits.FromAssignments([.. rows.Select(row => s_authors[row] / 3)]), search, s_options, Token);
        Assert.Equal(outer, report.Outer.FoldAssignments);

        var probabilities = new double[s_rows.Length];
        var decisions = new double[s_rows.Length];
        foreach (var (fold, choice) in report.Selections.Index())
        {
            int[] train = [.. s_rows.Where(row => outer[row] != fold)];
            int[] test = [.. s_rows.Where(row => outer[row] == fold)];
            Assert.Empty(train.Select(row => s_authors[row]).Intersect(test.Select(row => s_authors[row])));
            Assert.Equal(test, choice.TestRows);
            var (best, cutoff, _) = Search(train, row => s_authors[row] / 3, choice.Scores);
            Assert.Equal(best, choice.BestIndex);
            Assert.Equal(cutoff, choice.LabelRule);

            var estimates = FitAndPredict(penalties[best], train, test).Probabilities;
            for (var i = 0; i < test.Length; i++)
            {
                probabilities[test[i]] = estimates[i];
                decisions[test[i]] = Decide(estimates[i], cutoff);
            }

            Assert.Equal(Count(test, decisions).Cost, report.Outer.FoldScores[fold]);

            // A search on this fold's training rows, with its seed and their weights, gives back its fitted pipeline.
            var own = weighted ? search.WithWeights([.. train.Select(row => s_weights[row])], WeightUse.ScoreOnly) : search;
            var alone = Validation.SelectThreshold(plans, Documents(train), Labels(train),
                Splits.FromAssignments([.. train.Select(row => s_authors[row] / 3)]), own,
                new FitOptions { Seed = choice.Seed }, Token);
            Assert.Equal((choice.BestIndex, choice.LabelRule), (alone.BestIndex, alone.LabelRule));
            Assert.Equal(estimates, alone.ProbabilityModel.PredictProbabilities(Documents(test)));
        }

        // The folds disagree, so a run that always used one plan or one cutoff would fail.
        Assert.True(report.Selections.Select(choice => choice.BestIndex).Distinct().Count() > 1);
        Assert.True(report.Selections.Select(choice => choice.LabelRule).Distinct().Count() > 1);
        Assert.Equal(probabilities, report.Outer.Predictions);
        Assert.Equal(decisions, report.Decisions);
        var expected = Count(s_rows, decisions);
        var table = Metrics.DecisionsFromLabels(s_labels, report.Decisions.ToArray(), rule);
        Assert.Equal((expected.FalseAlarms, expected.Misses), (table.FalsePositives, table.FalseNegatives));
        Assert.Equal(expected.Cost, report.Outer.PooledScore);

        // A separate search on every document uses the same rules, then learns words from all of them.
        var selected = Validation.SelectThreshold(plans, s_documents, s_labels, Splits.FromAssignments(outer), search,
            s_options, Token);
        var final = Search(s_rows, row => outer[row], selected.Scores);
        Assert.Equal(final.Best, selected.BestIndex);
        Assert.Equal(final.Rule, selected.LabelRule);
        Assert.Equal(final.Probabilities, selected.Probabilities);
        var (words, model, fitted) = FitAndPredict(penalties[final.Best], s_rows, s_rows);
        Assert.Equal(words, selected.ProbabilityModel.WordCounter.Words);
        Assert.Equal(model.Intercept, selected.ProbabilityModel.Model.Intercept);
        Assert.Equal(model.Slopes.ToArray(), selected.ProbabilityModel.Model.Slopes.ToArray());
        Assert.Equal(fitted.Select(p => Decide(p, final.Rule)), selected.PredictLabels(s_documents));

        (int Best, LabelRule Rule, double[] Probabilities) Search(int[] rows, Func<int, int> foldOf,
            IReadOnlyList<PlanScores> scores)
        {
            var best = (Index: -1, Rule: rule, Probabilities: (double[])[]);
            var lowest = double.PositiveInfinity;
            Assert.Equal(penalties.Length, scores.Count);
            for (var plan = 0; plan < penalties.Length; plan++)
            {
                var pooled = new double[s_rows.Length];
                foreach (var fold in rows.Select(foldOf).Distinct())
                {
                    int[] test = [.. rows.Where(row => foldOf(row) == fold)];
                    var estimates = FitAndPredict(penalties[plan], [.. rows.Where(row => foldOf(row) != fold)], test).Probabilities;
                    for (var i = 0; i < test.Length; i++)
                    {
                        pooled[test[i]] = estimates[i];
                    }
                }

                // Flag nobody, then each distinct probability from the top, then everybody.
                List<LabelRule> cutoffs = [new(7, 2, 1, false)];
                cutoffs.AddRange(rows.Where(row => !weighted || s_weights[row] > 0).Select(row => pooled[row]).Distinct()
                    .OrderDescending().Select(p => new LabelRule(7, 2, p, tieIsPositive)));
                cutoffs.Add(new(7, 2, 0, true));
                var costs = cutoffs.ConvertAll(cutoff =>
                    Count(rows, Array.ConvertAll(pooled, p => Decide(p, cutoff))).Cost);
                var points = scores[plan].Thresholds!.Points;
                Assert.Equal(cutoffs.Select(cutoff => (cutoff.Threshold, cutoff.TieIsPositive)),
                    points.Select(point => (point.Threshold, point.TieIsPositive)));
                Assert.Equal(costs, points.Select(point => point.Score));
                Assert.Equal(costs.Min(), scores[plan].PooledScore);
                if (costs.Min() < lowest)
                {
                    lowest = costs.Min();
                    best = (plan, cutoffs[costs.IndexOf(lowest)], pooled);
                }
            }

            return best;
        }

        (IReadOnlyList<string> Words, LogisticClassificationModel Model, double[] Probabilities) FitAndPredict(
            double penalty, int[] train, int[] test)
        {
            var words = Transforms.CountWords(2).Fit(Documents(train));
            var x = words.Transform(Documents(train));
            var z = words.Transform(Documents(test));
            if (scale)
            {
                var scaler = Transforms.ScaleSparse().Fit(x);
                (x, z) = (scaler.Transform(x), scaler.Transform(z));
            }

            var model = Classifiers.Logistic(penalty, rule).Fit(x, Labels(train), cancellationToken: Token);
            return (words.Words, model, model.PredictProbabilities(z));
        }

        (int FalseAlarms, int Misses, double Cost) Count(int[] rows, double[] chosen)
        {
            var (falseAlarms, misses, cost) = (0, 0, 0.0);
            foreach (var row in rows)
            {
                if (s_labels[row] == 2 && chosen[row] == 7)
                {
                    falseAlarms++;
                    cost += FalseAlarm * (weighted ? s_weights[row] : 1);
                }
                else if (s_labels[row] == 7 && chosen[row] == 2)
                {
                    misses++;
                    cost += Miss * (weighted ? s_weights[row] : 1);
                }
            }

            return (falseAlarms, misses, cost);
        }

        static double Decide(double probability, LabelRule rule) =>
            probability > rule.Threshold || (rule.TieIsPositive && probability == rule.Threshold) ? 7 : 2;
    }

    [Fact]
    public void OuterTestLabelsAndWordsCannotChangeTheSearchOrTheRefit()
    {
        // Hold out authors 1 and 4. The one outer fold trains on every other document.
        int[] outer = Array.ConvertAll(s_authors, author => author % 3 == 1 ? 0 : -1);
        int[] train = [.. s_rows.Where(row => outer[row] < 0)];
        var search = new ThresholdSearch(ValidationScore.TotalCost(new LabelRule(7, 2), FalseAlarm, Miss));
        var (original, fit) = Run(s_documents, s_labels);

        // The new word occurs twice in every test document, so counting all documents would add it to the vocabulary.
        var documents = Array.ConvertAll(s_rows, row => outer[row] == 0 ? s_documents[row] + " kiwi kiwi" : s_documents[row]);
        var labels = Array.ConvertAll(s_rows, row => outer[row] == 0 ? 9 - s_labels[row] : s_labels[row]);
        Assert.Contains("kiwi", Transforms.CountWords(2).Fit(documents).Words);
        var (changed, other) = Run(documents, labels);
        Assert.NotEqual(original.Outer.PooledScore, changed.Outer.PooledScore);
        Assert.Equal(original.Outer.Predictions, changed.Outer.Predictions);
        Assert.Equal(original.Decisions, changed.Decisions);
        AssertFit(fit, other);

        var choice = Assert.Single(original.Selections);
        var again = Assert.Single(changed.Selections);
        Assert.Equal(choice.Seed, again.Seed);
        Assert.Equal(1, choice.BestIndex);
        Assert.Equal(choice.BestIndex, again.BestIndex);
        Assert.Equal(choice.LabelRule, again.LabelRule);
        foreach (var (first, second) in choice.Scores.Zip(again.Scores))
        {
            Assert.Equal(first.Thresholds!.Points, second.Thresholds!.Points);
        }

        // A search on only the outer training documents, with that fold's seed, recovers its fitted pipeline.
        var (plans, _) = Plans();
        var alone = Validation.SelectThreshold(plans, Documents(train), Labels(train), Inner(train), search,
            new FitOptions { Seed = again.Seed }, Token);
        Assert.Equal(again.BestIndex, alone.BestIndex);
        Assert.Equal(again.LabelRule, alone.LabelRule);
        Assert.DoesNotContain("kiwi", alone.ProbabilityModel.WordCounter.Words);
        Assert.Equal(other.Features.ColumnCount, alone.ProbabilityModel.WordCounter.Words.Count);
        Assert.Equal(other.Model.Intercept, alone.ProbabilityModel.Model.Intercept);
        Assert.Equal(other.Model.Slopes.ToArray(), alone.ProbabilityModel.Model.Slopes.ToArray());
        int[] test = [.. s_rows.Where(row => outer[row] == 0)];
        Assert.Equal(test.Select(row => changed.Decisions[row]), alone.PredictLabels(Array.ConvertAll(test, row => documents[row])));

        (NestedValidationResult Report, Fit Refit) Run(string[] texts, double[] targets)
        {
            var (candidates, fits) = Plans();
            var report = Validation.EvaluateThreshold(candidates, texts, targets, Splits.FromAssignments(outer), Inner, search,
                s_options, Token);
            Assert.Equal(5, fits.Count);
            return (report, Assert.Single(fits, item => item.Features.RowCount == train.Length));
        }

        static (TextClassificationPipeline<LogisticClassificationModel>[] Plans, ConcurrentBag<Fit> Fits) Plans()
        {
            var fits = new ConcurrentBag<Fit>();
            return ([Plan(new Recorder(3, fits), true), Plan(new Recorder(0.03, fits), true)], fits);
        }

        static ValidationSplit Inner(IReadOnlyList<int> rows) =>
            Splits.FromAssignments([.. rows.Select(row => s_authors[row] / 3)]);

        static void AssertFit(Fit first, Fit second)
        {
            Assert.Equal(first.Targets, second.Targets);
            Assert.Equal(first.Features.ColumnCount, second.Features.ColumnCount);
            Assert.Equal(first.Features.RowOffsets.ToArray(), second.Features.RowOffsets.ToArray());
            Assert.Equal(first.Features.ColumnIndices.ToArray(), second.Features.ColumnIndices.ToArray());
            Assert.Equal(first.Features.Values.ToArray(), second.Features.Values.ToArray());
            Assert.Equal(first.Model.Intercept, second.Model.Intercept);
            Assert.Equal(first.Model.Slopes.ToArray(), second.Model.Slopes.ToArray());
        }
    }

    [Fact]
    public void ALowerCutoffCostsOneAndTryingMoreCutoffsAddsNoFits()
    {
        double[] labels = [0, 0, 1, 1];
        var split = Splits.FromAssignments([0, 1, 0, 1]);
        var search = new ThresholdSearch(ValidationScore.TotalCost(new LabelRule(), FalseAlarm, Miss));

        // Twenty copies of the word mean certainty, so these documents have probabilities 0.1, 0.4, 0.35 and 0.8.
        string[] documents = [Copies(2), Copies(8), Copies(7), Copies(16)];
        var plan = new CopiesPlan();
        var selected = Validation.SelectThreshold(Plan(plan), documents, labels, split, search, s_options, Token);
        Assert.Equal([0.1, 0.4, 0.35, 0.8], selected.Probabilities);
        Assert.Equal(new LabelRule(threshold: 0.35), selected.LabelRule);
        Assert.Equal(6, selected.Scores[0].Thresholds!.Points.Count);
        Assert.Equal(1, selected.Scores[0].PooledScore);
        var usual = Metrics.DecisionsFromProbabilities(labels, selected.Probabilities.ToArray(), new LabelRule());
        Assert.Equal(4, usual.TotalCost(FalseAlarm, Miss));
        Assert.Equal(3, plan.Fits);

        // The selection applies the chosen rule. The fitted pipeline keeps the rule of its plan.
        Assert.Equal([0, 1, 1, 1], selected.PredictLabels(documents));
        Assert.Equal([0, 0, 0, 1], selected.ProbabilityModel.PredictLabels(documents));
        Assert.Equal([0, 0], selected.PredictLabels(["", "unknown words"]));
        Assert.Empty(selected.PredictLabels([]));

        // One distinct probability leaves three cutoffs instead of six, for the same three fits.
        var same = new CopiesPlan();
        string[] equal = [Copies(10), Copies(10), Copies(10), Copies(10)];
        var tied = Validation.SelectThreshold(Plan(same), equal, labels, split, search, s_options, Token);
        Assert.Equal(3, tied.Scores[0].Thresholds!.Points.Count);
        Assert.Equal(3, same.Fits);

        // Each outer fold fits two plans on two inner folds and refits one of them.
        double[] eight = [0, 0, 1, 1, 0, 0, 1, 1];
        var (first, second) = (new CopiesPlan(), new CopiesPlan());
        var report = Validation.EvaluateThreshold([Plan(first), Plan(second)], [.. documents, .. documents], eight,
            Splits.KFold(2, shuffle: false), _ => split, search, s_options, Token);
        Assert.Equal((6, 4), (first.Fits, second.Fits));
        Assert.All(report.Selections, choice => Assert.Equal((0, 0.35), (choice.BestIndex, choice.LabelRule!.Threshold)));
        Assert.Equal([0, 1, 1, 1, 0, 1, 1, 1], report.Decisions);
        Assert.Equal(2, report.Outer.PooledScore);

        static string Copies(int count) => string.Join(' ', Enumerable.Repeat("late", count));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SavingTheSelectionKeepsTheChosenRuleAndItsDecisionAtATie(bool scale)
    {
        // Each word is equally common under both labels in every training set, so each probability is one half.
        string[] documents = ["late", "late", "broken", "broken", "late", "late", "broken", "broken"];
        double[] labels = [2, 7, 2, 7, 2, 7, 2, 7];
        // The plan and the chosen rule share this threshold and differ only in what happens at a tie.
        var original = new LabelRule(7, 2, threshold: 0.5, tieIsPositive: false);
        var search = new ThresholdSearch(ValidationScore.TotalCost(new LabelRule(7, 2), FalseAlarm, Miss));
        var selected = Validation.SelectThreshold(Plan(Classifiers.Logistic(0.3, original), scale), documents, labels,
            Splits.FromAssignments([0, 0, 0, 0, 1, 1, 1, 1]), search, s_options, Token);
        Assert.Equal(new LabelRule(7, 2, threshold: 0.5, tieIsPositive: true), selected.LabelRule);

        // The empty document and the unknown word have no counts.
        string[] next = ["Broken, LATE!", "", "unknown"];
        Assert.Equal([0.5, 0.5, 0.5], selected.ProbabilityModel.PredictProbabilities(next));
        Assert.Equal([2, 2, 2], selected.ProbabilityModel.PredictLabels(next));
        Assert.Equal([0.5, 0.5, 0.5], selected.PredictProbabilities(next));
        Assert.Equal([7, 7, 7], selected.PredictLabels(next));

        using var file = new MemoryStream();
        selected.Save(file);
        file.Position = 0;
        var loaded = TextPipeline.LoadClassifier<LogisticClassificationModel>(file);
        Assert.Equal(file.Length, file.Position);
        Assert.Equal(selected.LabelRule, loaded.LabelRule);
        Assert.Equal(selected.PredictProbabilities(next), loaded.PredictProbabilities(next));
        Assert.Equal([7, 7, 7], loaded.PredictLabels(next));

        // A plan that starts with the chosen rule writes the same file, so the search leaves nothing else in it.
        using var direct = new MemoryStream();
        Plan(Classifiers.Logistic(0.3, selected.LabelRule), scale).Fit(documents, labels, cancellationToken: Token).Save(direct);
        Assert.Equal(direct.ToArray(), file.ToArray());

        // The probability model still saves the rule of its plan.
        using var modelFile = new MemoryStream();
        selected.ProbabilityModel.Save(modelFile);
        modelFile.Position = 0;
        var loadedModel = TextPipeline.LoadClassifier<LogisticClassificationModel>(modelFile);
        Assert.Equal(original, loadedModel.LabelRule);
        Assert.Equal([2, 2, 2], loadedModel.PredictLabels(next));

        using var tooSmall = new MemoryStream();
        var error = Assert.Throws<NotSupportedException>(() =>
            selected.Save(tooSmall, new SavedFileLimits { MaxFileBytes = file.Length - 1 }));
        Assert.StartsWith("LimitExceeded.", error.Message, StringComparison.Ordinal);
        Assert.Equal(0, tooSmall.Length);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SavingTheSelectionKeepsANegativeTie(bool scale)
    {
        // Two copies of the word mean 7 and none mean 2. One copy has both labels, so its probability is one half.
        // A false alarm costs more than a miss, so the best rule includes only the documents above one half.
        string[] documents = ["late late", "", "late", "LATE", "late late", "", "late", "LATE"];
        double[] labels = [7, 2, 2, 7, 7, 2, 2, 7];
        var search = new ThresholdSearch(ValidationScore.TotalCost(new LabelRule(7, 2, tieIsPositive: false), 4, 1));
        var selected = Validation.SelectThreshold(Plan(Classifiers.Logistic(0.3, new LabelRule(7, 2)), scale), documents,
            labels, Splits.FromAssignments([0, 0, 0, 0, 1, 1, 1, 1]), search, s_options, Token);
        Assert.Equal(new LabelRule(7, 2, threshold: 0.5, tieIsPositive: false), selected.LabelRule);

        using var file = new MemoryStream();
        selected.Save(file);
        file.Position = 0;
        var loaded = TextPipeline.LoadClassifier<LogisticClassificationModel>(file);
        Assert.Equal(selected.LabelRule, loaded.LabelRule);

        // The plan makes a tie positive, so only the chosen rule gives label 2 to one copy of the word.
        string[] next = ["late", "late late", ""];
        Assert.Equal(0.5, loaded.PredictProbabilities(next)[0]);
        Assert.Equal([2, 7, 2], loaded.PredictLabels(next));
        Assert.Equal([7, 7, 2], selected.ProbabilityModel.PredictLabels(next));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void ASavedSelectionKeepsTheChosenRule(bool scale, bool tieIsPositive)
    {
        var original = new LabelRule(7, 2);
        var search = new ThresholdSearch(ValidationScore.TotalCost(new LabelRule(7, 2, 0.5, tieIsPositive), FalseAlarm, Miss));
        var selected = Validation.SelectThreshold(Plan(Classifiers.Logistic(0.3, original), scale), s_documents, s_labels,
            Splits.GroupKFold(3, s_authors, shuffle: false), search, s_options, Token);
        Assert.NotEqual(0.5, selected.LabelRule.Threshold);
        Assert.Equal(tieIsPositive, selected.LabelRule.TieIsPositive);

        // The chosen rule gives other decisions, so a file with the rule of the plan would fail here.
        var fitted = selected.ProbabilityModel;
        Assert.NotEqual(fitted.PredictLabels(s_documents), selected.PredictLabels(s_documents));
        var loaded = SaveAndLoad(selected.Save);
        Assert.Equal(selected.LabelRule, loaded.LabelRule);
        Assert.Equal(selected.PredictLabels(s_documents), loaded.PredictLabels(s_documents));
        Assert.Equal(fitted.PredictProbabilities(s_documents), selected.PredictProbabilities(s_documents));
        Assert.Equal(fitted.PredictProbabilities(s_documents), loaded.PredictProbabilities(s_documents));
        Assert.Equal(fitted.WordCounter.Words, loaded.WordCounter.Words);
        Assert.Equal(fitted.Scaler?.Scales.ToArray(), loaded.Scaler?.Scales.ToArray());

        // Saving the selection leaves the fitted pipeline as it was. Its own file still has the rule of the plan.
        Assert.Equal(original, fitted.LabelRule);
        Assert.Equal(original, SaveAndLoad(fitted.Save).LabelRule);

        static FittedTextClassificationPipeline<LogisticClassificationModel> SaveAndLoad(Action<Stream, SavedFileLimits?> save)
        {
            using var file = new MemoryStream();
            save(file, null);
            file.Position = 0;
            return TextPipeline.LoadClassifier<LogisticClassificationModel>(file);
        }
    }

    [Fact]
    public void ASelectionThatCannotBeSavedWritesNothing()
    {
        double[] labels = [0, 0, 1, 1];
        var split = Splits.FromAssignments([0, 1, 0, 1]);
        var search = new ThresholdSearch(ValidationScore.TotalCost(new LabelRule(), FalseAlarm, Miss));
        string[] documents = ["late", "late", "late late", "late late"];
        using var file = new MemoryStream();
        var custom = Validation.SelectThreshold(Plan(new CopiesPlan()), documents, labels, split, search, s_options, Token);
        var error = Assert.Throws<NotSupportedException>(() => custom.Save(file));
        Assert.StartsWith("UnknownStep. ", error.Message, StringComparison.Ordinal);
        Assert.Contains($"'{nameof(CopiesPlan.Model)}'", error.Message, StringComparison.Ordinal);

        var share = Validation.SelectThreshold(Plan(Classifiers.PositiveShare()), documents, labels, split, search, s_options,
            Token);
        Assert.Throws<NotSupportedException>(() => share.Save(file, new SavedFileLimits { MaxManifestBytes = 10 }));
        Assert.Throws<ArgumentNullException>("destination", () => share.Save(null!));
        Assert.Equal(0, file.Length);
        share.Save(file);
        Assert.True(file.CanWrite && file.Length > 0);
    }

    [Fact]
    public void TheWorkerCountCannotChangeAGroupedSearch()
    {
        var plans = Array.ConvertAll([3, 0.03], penalty => Plan(Classifiers.Logistic(penalty, new LabelRule(7, 2)), true));
        var search = new ThresholdSearch(ValidationScore.TotalCost(new LabelRule(7, 2), FalseAlarm, Miss));
        var one = Run(1);
        var several = Run(4);
        Assert.Equal(one.Outer.FoldAssignments, several.Outer.FoldAssignments);
        Assert.Equal(one.Outer.Predictions, several.Outer.Predictions);
        Assert.Equal(one.Decisions, several.Decisions);
        Assert.Equal(one.Outer.PooledScore, several.Outer.PooledScore);
        foreach (var (first, second) in one.Selections.Zip(several.Selections))
        {
            Assert.Equal((first.Seed, first.BestIndex, first.LabelRule), (second.Seed, second.BestIndex, second.LabelRule));
        }

        NestedValidationResult Run(int workers) => Validation.EvaluateThreshold(plans, s_documents, s_labels,
            Splits.GroupKFold(3, s_authors), rows => Splits.GroupKFold(2, rows.Select(row => s_authors[row]).ToArray()),
            search, s_options with { MaxDegreeOfParallelism = workers }, Token);
    }

    [Fact]
    public void InvalidInputsStopBeforeTheFirstFit()
    {
        var fits = new ConcurrentBag<Fit>();
        var plan = Plan(new Recorder(1, fits));
        TextClassificationPipeline<LogisticClassificationModel>[] plans = [plan, Plan(new Recorder(2, fits))];
        var split = Splits.GroupKFold(3, s_authors);
        var search = new ThresholdSearch(ValidationScore.TotalCost(new LabelRule(7, 2), FalseAlarm, Miss));
        var reversed = new ThresholdSearch(ValidationScore.TotalCost(new LabelRule(2, 7), FalseAlarm, Miss));

        Assert.Throws<ArgumentNullException>("plan", () => Select(plan: null!));
        Assert.Throws<ArgumentNullException>("plan", () => Evaluate(plan: null!));
        Assert.Throws<ArgumentNullException>("plans", () => SelectAll(null!));
        Assert.Throws<ArgumentException>("plans", () => SelectAll([]));
        Assert.Throws<ArgumentException>("plans", () => SelectAll([plan, null!]));
        var other = Assert.Throws<ArgumentException>("plans", () => SelectAll([plan, Plan(Classifiers.Logistic(1))]));
        Assert.Contains("index 1", other.Message, StringComparison.Ordinal);

        foreach (var run in new Action<string[], double[], ThresholdSearch>[]
        {
            (documents, targets, score) => Validation.SelectThreshold(plans, documents, targets, split, score, s_options, Token),
            (documents, targets, score) => Validation.EvaluateThreshold(plans, documents, targets, split,
                _ => throw new InvalidOperationException("The search started."), score, s_options, Token),
        })
        {
            Assert.Throws<ArgumentNullException>("documents", () => run(null!, s_labels, search));
            Assert.Throws<ArgumentNullException>("targets", () => run(s_documents, null!, search));
            Assert.Throws<ArgumentNullException>("search", () => run(s_documents, s_labels, null!));
            Assert.Throws<ArgumentException>("search", () => run(s_documents, s_labels, reversed));
            Assert.Throws<ArgumentException>("targets", () => run(s_documents, s_labels[1..], search));
            Assert.Throws<ArgumentException>("targets", () => run(s_documents, [.. s_labels[1..], 3], search));
            Assert.Throws<ArgumentException>("targets", () => run(s_documents, new double[18], search));
            Assert.Throws<ArgumentException>("weights", () =>
                run(s_documents, s_labels, search.WithWeights([1, 1], WeightUse.ScoreOnly)));
            var missing = Assert.Throws<ArgumentException>("documents", () => run([.. s_documents[1..], null!], s_labels, search));
            Assert.Contains("Document 17", missing.Message, StringComparison.Ordinal);
            foreach (var use in new[] { WeightUse.FitOnly, WeightUse.FitAndScore })
            {
                var weighted = Assert.Throws<NotSupportedException>(() =>
                    run(s_documents, s_labels, search.WithWeights(s_weights, use)));
                Assert.Contains(nameof(WordCounter), weighted.Message, StringComparison.Ordinal);
            }
        }

        Assert.Throws<ArgumentNullException>("split", () =>
            Validation.SelectThreshold(plans, s_documents, s_labels, null!, search, s_options, Token));
        Assert.Throws<ArgumentNullException>("outerSplit", () =>
            Validation.EvaluateThreshold(plans, s_documents, s_labels, null!, _ => split, search, s_options, Token));
        Assert.Throws<ArgumentNullException>("innerSplit", () =>
            Validation.EvaluateThreshold(plans, s_documents, s_labels, split, null!, search, s_options, Token));
        Assert.Empty(fits);

        var selection = Select(plan);
        Assert.Throws<ArgumentNullException>("documents", () => selection.PredictLabels(documents: null!));
        Assert.Throws<ArgumentException>("documents", () => selection.PredictLabels(["late", null!]));
        Assert.Throws<ArgumentNullException>("documents", () => selection.PredictProbabilities(documents: null!));
        Assert.Throws<ArgumentException>("documents", () => selection.PredictProbabilities(["late", null!]));
        selection = null!;
        Assert.Throws<ArgumentNullException>("selection", () => selection.PredictLabels(s_documents));
        Assert.Throws<ArgumentNullException>("selection", () => selection.PredictProbabilities(s_documents));

        ThresholdSelection<FittedTextClassificationPipeline<LogisticClassificationModel>> Select(
            TextClassificationPipeline<LogisticClassificationModel> plan) =>
            Validation.SelectThreshold(plan, s_documents, s_labels, split, search, s_options, Token);
        NestedValidationResult Evaluate(TextClassificationPipeline<LogisticClassificationModel> plan) =>
            Validation.EvaluateThreshold(plan, s_documents, s_labels, split, _ => split, search, s_options, Token);
        void SelectAll(TextClassificationPipeline<LogisticClassificationModel>[] plans) =>
            Validation.SelectThreshold(plans, s_documents, s_labels, split, search, s_options, Token);
    }

    [Fact]
    public void AnEmptyVocabularyNamesThePlanAndTheFolds()
    {
        var rule = new LabelRule(7, 2);
        var search = new ThresholdSearch(ValidationScore.TotalCost(rule, FalseAlarm, Miss));
        TextClassificationPipeline<LogisticClassificationModel>[] plans =
        [
            Plan(Classifiers.Logistic(1, rule)),
            TextPipeline.Start(Transforms.CountWords(12)).Then(Classifiers.Logistic(1, rule)),
        ];
        var error = Assert.Throws<InvalidOperationException>(() => Validation.SelectThreshold(plans, s_documents, s_labels,
            Splits.GroupKFold(3, s_authors, shuffle: false), search, s_options, Token));
        Assert.Contains("plan at index 1", error.Message, StringComparison.Ordinal);
        Assert.Contains("No word occurs in 12 documents", error.Message, StringComparison.Ordinal);
        Assert.Equal("documents", Assert.IsType<ArgumentException>(error.InnerException).ParamName);

        error = Assert.Throws<InvalidOperationException>(() => Validation.EvaluateThreshold(plans, s_documents, s_labels,
            Splits.GroupKFold(3, s_authors, shuffle: false),
            rows => Splits.GroupKFold(2, rows.Select(row => s_authors[row]).ToArray(), shuffle: false), search, s_options, Token));
        Assert.Contains("outer fold 0", error.Message, StringComparison.Ordinal);
        Assert.Contains("plan at index 1", error.Message, StringComparison.Ordinal);
        Assert.Contains("on fold 0", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void CancellationStopsBothSearchesWithoutAResult()
    {
        var search = new ThresholdSearch(ValidationScore.TotalCost(new LabelRule(7, 2), FalseAlarm, Miss));
        var split = Splits.GroupKFold(3, s_authors, shuffle: false);
        foreach (var run in new Action<TextClassificationPipeline<LogisticClassificationModel>, CancellationToken>[]
        {
            (plan, token) => Validation.SelectThreshold([plan, plan], s_documents, s_labels, split, search,
                s_options with { MaxDegreeOfParallelism = 1 }, token),
            (plan, token) => Validation.EvaluateThreshold([plan, plan], s_documents, s_labels, split,
                rows => Splits.GroupKFold(2, rows.Select(row => s_authors[row]).ToArray(), shuffle: false), search,
                s_options with { MaxDegreeOfParallelism = 1 }, token),
        })
        {
            var fits = new ConcurrentBag<Fit>();
            var error = Assert.ThrowsAny<OperationCanceledException>(() => run(Plan(new Recorder(1, fits)), new(true)));
            Assert.True(error.CancellationToken.IsCancellationRequested);
            Assert.Empty(fits);

            // The caller cancels while the first plan fits its second inner fold.
            using var source = new CancellationTokenSource();
            var recorder = new Recorder(1, fits) { AfterFit = () => { if (fits.Count == 2) { source.Cancel(); } } };
            error = Assert.ThrowsAny<OperationCanceledException>(() => run(Plan(recorder), source.Token));
            Assert.Equal(source.Token, error.CancellationToken);
            Assert.Equal(2, fits.Count);
        }
    }

    private static string[] Documents(int[] rows) => Array.ConvertAll(rows, row => s_documents[row]);

    private static double[] Labels(int[] rows) => Array.ConvertAll(rows, row => s_labels[row]);

    private static TextClassificationPipeline<TModel> Plan<TModel>(ISparseBinaryClassifier<TModel> classifier, bool scale = false)
        where TModel : ISparseBinaryClassificationModel
    {
        var start = TextPipeline.Start(Transforms.CountWords(2));
        return (scale ? start.Then(Transforms.ScaleSparse()) : start).Then(classifier);
    }

    private sealed record Fit(SparseMatrix<double> Features, double[] Targets, LogisticClassificationModel Model);

    // Keeps the inputs and the result of each logistic fit.
    private sealed class Recorder(double penalty, ConcurrentBag<Fit> fits) : ISparseBinaryClassifier<LogisticClassificationModel>
    {
        private readonly LogisticClassifier _classifier = Classifiers.Logistic(penalty, new LabelRule(7, 2));

        internal Action AfterFit { get; init; } = () => { };

        public LabelRule LabelRule => _classifier.LabelRule;

        public LogisticClassificationModel Fit(SparseMatrix<double> features, ReadOnlySpan<double> targets,
            FitOptions? options = null, CancellationToken cancellationToken = default)
        {
            var model = _classifier.Fit(features, targets, options, cancellationToken);
            fits.Add(new Fit(features, targets.ToArray(), model));
            AfterFit();
            return model;
        }
    }

    // Gives a document with n known words the probability n / 20.
    private sealed class CopiesPlan : ISparseBinaryClassifier<CopiesPlan.Model>
    {
        private int _fits;

        internal int Fits => _fits;

        public LabelRule LabelRule { get; } = new();

        public Model Fit(SparseMatrix<double> features, ReadOnlySpan<double> targets, FitOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _fits);
            return new Model(features.ColumnCount, LabelRule);
        }

        internal sealed class Model(int columns, LabelRule rule) : ISparseBinaryClassificationModel
        {
            public int FeatureCount => columns;

            public LabelRule LabelRule => rule;

            public double[] PredictProbabilities(SparseMatrix<double> features)
            {
                var probabilities = new double[features.RowCount];
                for (var row = 0; row < probabilities.Length; row++)
                {
                    foreach (var count in features.RowValues(row))
                    {
                        probabilities[row] += count;
                    }

                    probabilities[row] /= 20;
                }

                return probabilities;
            }

            public double[] PredictLabels(SparseMatrix<double> features) =>
                Array.ConvertAll(PredictProbabilities(features), p => p >= rule.Threshold ? rule.PositiveLabel : rule.NegativeLabel);

            public double[] PredictLogOdds(SparseMatrix<double> features) => throw new NotSupportedException();

            public void PredictLogOddsInto(SparseMatrix<double> features, Span<double> destination) =>
                throw new NotSupportedException();

            public void PredictProbabilitiesInto(SparseMatrix<double> features, Span<double> destination) =>
                PredictProbabilities(features).CopyTo(destination);

            public void PredictLabelsInto(SparseMatrix<double> features, Span<double> destination) =>
                PredictLabels(features).CopyTo(destination);
        }
    }
}
