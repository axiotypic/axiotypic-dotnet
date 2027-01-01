// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.MachineLearning.Modeling;

public sealed class FrameThresholdTests
{
    private const double FalseAlarmCost = 1;
    private const double MissCost = 4;
    private static readonly ColumnRef<double> Hours = Col.Named<double>("hours");
    private static readonly ColumnRef<string> Site = Col.Named<string>("site");
    private static readonly ColumnRef<int> Person = Col.Named<int>("person");
    private static readonly ColumnRef<double> Outcome = Col.Named<double>("missed");
    private static readonly FitOptions s_options = new() { Seed = 1729, MaxDegreeOfParallelism = 3 };
    private static readonly ThresholdSearch s_cost = Cost(new LabelRule());

    // Eight people with three visits each.
    private static readonly int[] s_people = [.. Enumerable.Range(0, 24).Select(row => row % 8)];
    private static readonly double[] s_hours =
        [2, 5, 8, 8, 1, 3, double.NaN, double.NaN, 1, 0, 2, 0, 7, 6, 7, 0, double.NaN, 2, 3, 1, 1, 3, 8, 4];
    private static readonly string[] s_sites =
        ["A", "A", "B", "B", "B", "B", "B", "A", "B", "A", "A", "A", "A", "A", "B", "B", "A", "A", "A", "A", "A", "A", "B", "B"];
    private static readonly double[] s_labels = [0, 0, 1, 1, 1, 0, 1, 1, 0, 0, 0, 0, 1, 1, 1, 0, 1, 0, 0, 0, 0, 0, 1, 1];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static ThresholdSearch Cost(LabelRule rule) =>
        new(ValidationScore.TotalCost(rule, FalseAlarmCost, MissCost));

    private static ReadOnlyDataFrame Frame(double[] hours, string[] sites, double[] labels) =>
    [
        ReadOnlySeries.Create(hours, "hours"),
        ReadOnlySeries.Create(sites, "site"),
        ReadOnlySeries.Create(s_people, "person"),
        ReadOnlySeries.Create(labels, "missed"),
    ];

    private static FrameLogisticPlan Plan(double penalty, LabelRule? rule = null, string? unknownLevel = "Other") =>
        Features.Combine(Hours.ImputeMean().Standardize(), Site.Trim().Treatment("A", unknownLevel: unknownLevel))
            .Then(Classifiers.Logistic(penalty, rule));

    // Without a shuffle, each draw is the same for every seed.
    private static ValidationSplit Inner(IReadOnlyList<int> rows) =>
        Splits.GroupKFold(3, rows.Select(row => s_people[row]).ToArray(), shuffle: false);

    [Theory]
    [InlineData(1, 0, true)]
    [InlineData(0, 1, false)]
    public void NestedChoicesMatchAManualLoopOnTheSameGroups(double positive, double negative, bool tieIsPositive)
    {
        // The search must replace the threshold of 0.9.
        var rule = new LabelRule(positive, negative, 0.9, tieIsPositive);
        var data = Frame(s_hours, s_sites, s_labels);
        FrameLogisticPlan[] plans = [Plan(0.1, rule), Plan(10, rule)];
        var outer = Splits.GroupKFold(4, s_people);

        // With this seed each plan wins some fold, and both kinds of mistake occur.
        var options = new FitOptions { Seed = 3, MaxDegreeOfParallelism = 3 };
        var result = FrameValidation.EvaluateThreshold(plans, data, Outcome, outer, Inner, Cost(rule), options,
            Person, Token);
        var serial = FrameValidation.EvaluateThreshold(plans, data, Outcome, outer, Inner, Cost(rule),
            options with { MaxDegreeOfParallelism = 1 }, Person, Token);
        Assert.Equal(serial.Outer.Predictions, result.Outer.Predictions);
        Assert.Equal(serial.Decisions, result.Decisions);
        Assert.Equal((positive, negative), (result.Outer.PositiveLabel, result.Outer.NegativeLabel));

        var folds = Splits.Repeat(outer, 1).Draw(data.RowCount, options.Seed!.Value);
        var probabilities = new double[data.RowCount];
        var (falseAlarms, misses) = (0, 0);
        var winners = new HashSet<int>();
        for (var fold = 0; fold < folds.Count; fold++)
        {
            var train = folds[fold].TrainingRows.ToArray();
            var test = folds[fold].TestRows.ToArray();
            Assert.Empty(People(train).Intersect(People(test)));
            var choice = result.Selections[fold];
            Assert.Equal(test, choice.TestRows);

            var training = data.TakeRows(train);
            var actual = train.Select(row => s_labels[row] == positive).ToArray();
            var (bestPlan, bestCost, best) = (-1, double.PositiveInfinity, (Threshold: 0.0, TieIsPositive: false));
            for (var plan = 0; plan < plans.Length; plan++)
            {
                var pooled = new double[train.Length];
                foreach (var inner in Splits.Repeat(Inner(train), 1).Draw(train.Length, seed: 0))
                {
                    var innerTest = inner.TestRows.ToArray();
                    var innerTrain = inner.TrainingRows.ToArray();
                    Assert.Empty(People(innerTrain.Select(row => train[row])).Intersect(
                        People(innerTest.Select(row => train[row]))));
                    var predicted = plans[plan].Fit(training.TakeRows(innerTrain), Outcome, cancellationToken: Token)
                        .PredictProbabilities(training.TakeRows(innerTest));
                    for (var i = 0; i < innerTest.Length; i++)
                    {
                        pooled[innerTest[i]] = predicted[i];
                    }
                }

                var (cost, cutoff, tried) = CheapestCutoff(actual, pooled, tieIsPositive);
                Assert.Equal(cost, choice.Scores[plan].PooledScore);
                Assert.Equal(tried, choice.Scores[plan].Thresholds!.Points.Count);
                if (cost < bestCost)
                {
                    (bestPlan, bestCost, best) = (plan, cost, cutoff);
                }
            }

            Assert.Equal(bestPlan, choice.BestIndex);
            Assert.Equal(new LabelRule(positive, negative, best.Threshold, best.TieIsPositive), choice.LabelRule);
            winners.Add(bestPlan);

            var refit = plans[bestPlan].Fit(training, Outcome, cancellationToken: Token);
            var held = refit.PredictProbabilities(data.TakeRows(test));
            Assert.Equal(refit.Model.Slopes, result.ProbabilityModels[fold].Model.Slopes);
            Assert.Equal(refit.Model.Intercept, result.ProbabilityModels[fold].Model.Intercept);
            Assert.Equal(plans[bestPlan].Classifier.Penalty, result.ProbabilityModels[fold].Model.Penalty);
            for (var i = 0; i < test.Length; i++)
            {
                var row = test[i];
                probabilities[row] = held[i];
                var flagged = IsFlagged(held[i], best);
                Assert.Equal(flagged ? positive : negative, result.Decisions[row]);
                falseAlarms += flagged && s_labels[row] != positive ? 1 : 0;
                misses += !flagged && s_labels[row] == positive ? 1 : 0;
            }
        }

        Assert.Equal(2, winners.Count);
        Assert.True(falseAlarms > 0 && misses > 0);
        Assert.Equal(probabilities, result.Outer.Predictions);
        var counts = Metrics.DecisionsFromLabels(s_labels, result.Decisions.ToArray(), rule);
        Assert.Equal((falseAlarms, misses), (counts.FalsePositives, counts.FalseNegatives));
        Assert.Equal((falseAlarms * FalseAlarmCost) + (misses * MissCost), result.Outer.PooledScore);

        static IEnumerable<int> People(IEnumerable<int> rows) => rows.Select(row => s_people[row]);
    }

    // Counts the mistakes of every rule from scratch, in the order that the search documents.
    private static (double Cost, (double Threshold, bool TieIsPositive) Cutoff, int Tried) CheapestCutoff(
        bool[] actual, double[] probabilities, bool tieIsPositive)
    {
        (double Threshold, bool TieIsPositive)[] cutoffs =
            [(1, false), .. probabilities.Distinct().OrderDescending().Select(p => (p, tieIsPositive)), (0, true)];
        var costs = cutoffs.Select(cutoff => actual.Zip(probabilities, (positive, probability) =>
            positive == IsFlagged(probability, cutoff) ? 0 : positive ? MissCost : FalseAlarmCost).Sum()).ToArray();
        var best = Array.IndexOf(costs, costs.Min());
        return (costs[best], cutoffs[best], cutoffs.Length);
    }

    private static bool IsFlagged(double probability, (double Threshold, bool TieIsPositive) cutoff) =>
        probability > cutoff.Threshold || (cutoff.TieIsPositive && probability == cutoff.Threshold);

    [Fact]
    public void OuterTestRowsCannotChangeTheirFoldsChoiceOrFit()
    {
        FrameLogisticPlan[] plans = [Plan(0.1), Plan(10)];
        var outer = Splits.GroupKFold(4, s_people, shuffle: false);
        FrameThresholdResult Evaluate(double[] hours, string[] sites, double[] labels) =>
            FrameValidation.EvaluateThreshold(plans, Frame(hours, sites, labels), Outcome, outer, Inner, s_cost,
                s_options, Person, Token);

        var original = Evaluate(s_hours, s_sites, s_labels);
        for (var fold = 0; fold < outer.Folds; fold++)
        {
            var test = original.Selections[fold].TestRows;
            var labels = s_labels.ToArray();
            foreach (var row in test)
            {
                labels[row] = 1 - labels[row];
            }

            var relabeled = Evaluate(s_hours, s_sites, labels);
            AssertSameChoiceAndFit(original, relabeled, fold);
            Assert.All(test, row =>
            {
                Assert.Equal(original.Outer.Predictions[row], relabeled.Outer.Predictions[row]);
                Assert.Equal(original.Decisions[row], relabeled.Decisions[row]);
            });
            Assert.NotEqual(original.Outer.FoldScores[fold], relabeled.Outer.FoldScores[fold]);

            // The other folds train on these rows, so the change must reach them.
            var other = (fold + 1) % outer.Folds;
            Assert.NotEqual(original.ProbabilityModels[other].Model.Intercept,
                relabeled.ProbabilityModels[other].Model.Intercept);

            var hours = s_hours.ToArray();
            var sites = s_sites.ToArray();
            (hours[test[0]], sites[test[0]]) = (1e6, "C");
            var extreme = Evaluate(hours, sites, labels);
            AssertSameChoiceAndFit(original, extreme, fold);
            Assert.NotEqual(original.Outer.Predictions[test[0]], extreme.Outer.Predictions[test[0]]);
            Assert.All(test.Skip(1), row =>
                Assert.Equal(original.Outer.Predictions[row], extreme.Outer.Predictions[row]));
            var changed = Assert.IsType<FittedNumericFeature>(extreme.ProbabilityModels[other].Encoder.Features[0]);
            Assert.True(changed.FillValue > 1e4);
        }
    }

    private static void AssertSameChoiceAndFit(FrameThresholdResult expected, FrameThresholdResult actual, int fold)
    {
        var (first, second) = (expected.Selections[fold], actual.Selections[fold]);
        Assert.Equal(first.Seed, second.Seed);
        Assert.Equal(first.BestIndex, second.BestIndex);
        Assert.Equal(first.LabelRule, second.LabelRule);
        for (var plan = 0; plan < first.Scores.Count; plan++)
        {
            Assert.Equal(first.Scores[plan].FoldScores, second.Scores[plan].FoldScores);
            Assert.Equal(first.Scores[plan].Thresholds!.Points, second.Scores[plan].Thresholds!.Points);
        }

        var (before, after) = (expected.ProbabilityModels[fold], actual.ProbabilityModels[fold]);
        var (hours, sameHours) = ((FittedNumericFeature)before.Encoder.Features[0], (FittedNumericFeature)after.Encoder.Features[0]);
        Assert.Equal(hours.FillValue, sameHours.FillValue);
        Assert.Equal(hours.Standardizer!.Means, sameHours.Standardizer!.Means);
        Assert.Equal(hours.Standardizer.Scales, sameHours.Standardizer.Scales);
        Assert.Equal(((FittedTreatmentFeature)before.Encoder.Features[1]).Levels.Keys,
            ((FittedTreatmentFeature)after.Encoder.Features[1]).Levels.Keys);
        Assert.Equal(before.Model.Penalty, after.Model.Penalty);
        Assert.Equal(before.Model.Intercept, after.Model.Intercept);
        Assert.Equal(before.Model.Slopes, after.Model.Slopes);
    }

    [Fact]
    public void CountingTiesPositiveAtTheLowerProbabilityCostsOneWithoutAnotherFit()
    {
        // Twenty training visits per site give shares of 0.1, 0.4, 0.35 and 0.8. With almost no penalty, those
        // shares are the fitted probabilities. The last four rows are the held-out visits.
        string[] sites = ["A", "B", "C", "D"];
        int[] missed = [2, 8, 7, 16];
        double[] observed = [0, 0, 1, 1];
        double[] labels = [.. missed.SelectMany(count => Enumerable.Range(0, 20).Select(i => i < count ? 1d : 0)), .. observed];
        var plan = Features.Combine(Site.Trim().Treatment("A")).Then(Classifiers.Logistic(1e-7, tolerance: 1e-10));
        var split = Splits.FromAssignments([.. Enumerable.Repeat(-1, 80), 0, 0, 0, 0]);

        var selected = Select(sites, cutoffs: 6);
        var probabilities = selected.Probabilities.Skip(80).ToArray();
        Assert.All(selected.Probabilities.Take(80), probability => Assert.True(double.IsNaN(probability)));
        double[] expected = [0.1, 0.4, 0.35, 0.8];
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], probabilities[i], 1e-6);
        }

        Assert.Equal(new LabelRule(threshold: probabilities[2]), selected.LabelRule);
        Assert.Equal(1, selected.Scores[0].PooledScore);
        Assert.Equal([8, 4, 5, 1, 2, 2], selected.Scores[0].Thresholds!.Points.Select(point => point.Score));
        Assert.Equal(4, Metrics.DecisionsFromProbabilities(observed, probabilities, new LabelRule())
            .TotalCost(FalseAlarmCost, MissCost));

        // One site gives one probability, so the search has only three cutoffs to try.
        Select(["B", "B", "B", "B"], cutoffs: 3);

        ThresholdSelection<FittedFrameLogistic> Select(string[] heldOut, int cutoffs)
        {
            // Fitting looks up every declared site, including one that no row has. Prediction looks up only the
            // sites in its rows. A search must therefore cost the same lookups as one fold and one refit.
            var comparer = new UnusedSiteComparer();
            ReadOnlyDataFrame data =
            [
                ReadOnlySeries.Create([.. sites.SelectMany(site => Enumerable.Repeat(site, 20)), .. heldOut], "site",
                    ReadOnlyCategorySet.Create(new HashSet<string>([.. sites, UnusedSiteComparer.Unused], comparer))),
                ReadOnlySeries.Create(labels, "missed"),
            ];
            var start = comparer.Lookups;
            _ = plan.Fit(data, Outcome, cancellationToken: Token);
            var perFit = comparer.Lookups - start;
            Assert.True(perFit > 0);

            start = comparer.Lookups;
            _ = plan.Fit(data.TakeRows([.. Enumerable.Range(0, 80)]), Outcome, cancellationToken: Token)
                .PredictProbabilities(data.TakeRows([80, 81, 82, 83]));
            _ = plan.Fit(data, Outcome, cancellationToken: Token);
            var twoFits = comparer.Lookups - start;

            start = comparer.Lookups;
            var selection = FrameValidation.SelectThreshold([plan], data, Outcome, split, s_cost, cancellationToken: Token);
            Assert.Equal(twoFits, comparer.Lookups - start);
            Assert.Equal(cutoffs, selection.Scores[0].Thresholds!.Points.Count);
            return selection;
        }
    }

    private sealed class UnusedSiteComparer : IEqualityComparer<string>
    {
        internal const string Unused = "Z";
        private int _lookups;

        internal int Lookups => _lookups;

        public bool Equals(string? x, string? y) => string.Equals(x, y, StringComparison.Ordinal);

        public int GetHashCode(string obj)
        {
            if (obj == Unused)
            {
                Interlocked.Increment(ref _lookups);
            }

            return string.GetHashCode(obj, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TheWinnerMatchesASeparateValidationAndAFitOnEveryRow()
    {
        // The plans use different columns, and the first one ignores the site.
        FrameLogisticPlan[] plans = [Features.Combine(Hours.ImputeMean()).Then(Classifiers.Logistic(100)), Plan(0.1)];
        var data = Frame(s_hours, s_sites, s_labels);
        var split = Splits.GroupKFold(4, s_people);

        // The winner depends on how the seed shuffles the people. With this seed the costs are 12 and 7.
        var options = new FitOptions { Seed = 3 };
        var selected = FrameValidation.SelectThreshold(plans, data, Outcome, split, s_cost, options, Person, Token);
        Assert.Equal(options.Seed, selected.Seed);
        Assert.Equal(1, selected.BestIndex);
        Assert.True(selected.Scores[1].PooledScore < selected.Scores[0].PooledScore);
        Assert.Equal(["hours", "site"], selected.ProbabilityModel.Inputs.Select(input => input.Name));

        for (var i = 0; i < plans.Length; i++)
        {
            var report = FrameValidation.CrossValidate(new ValidationScores(ValidationScore.LogLoss), plans[i], data,
                Outcome, split, options, Person, Token);
            var probabilities = report.Predictions.ToArray();
            Assert.Equal(report.FoldAssignments, selected.FoldAssignments);
            Assert.Equal(s_cost.Find(s_labels, probabilities).Points, selected.Scores[i].Thresholds!.Points);
            Assert.Equal(i == selected.BestIndex, probabilities.SequenceEqual(selected.Probabilities));
        }

        var direct = plans[1].Fit(data, Outcome, cancellationToken: Token);
        Assert.Equal(direct.Model.Intercept, selected.ProbabilityModel.Model.Intercept);
        Assert.Equal(direct.Model.Slopes, selected.ProbabilityModel.Model.Slopes);
        var threshold = selected.LabelRule.Threshold;
        Assert.Equal(direct.PredictProbabilities(data).Select(p => p >= threshold ? 1d : 0), selected.PredictLabels(data));

        var same = FrameValidation.SelectThreshold([plans[1], plans[1]], data, Outcome, split, s_cost, options, Person, Token);
        Assert.Equal(0, same.BestIndex);
    }

    [Fact]
    public void ASearchWithoutASeedCanBeReplayedFromTheSeedItReports()
    {
        FrameLogisticPlan[] plans = [Plan(0.1), Plan(10)];
        var data = Frame(s_hours, s_sites, s_labels);
        var split = Splits.GroupKFold(4, s_people);
        var first = FrameValidation.SelectThreshold(plans, data, Outcome, split, s_cost, splitKey: Person,
            cancellationToken: Token);
        var replay = FrameValidation.SelectThreshold(plans, data, Outcome, split, s_cost,
            new FitOptions { Seed = first.Seed }, Person, Token);
        Assert.Equal(first.FoldAssignments, replay.FoldAssignments);
        Assert.Equal(first.Probabilities, replay.Probabilities);
        Assert.Equal(first.BestIndex, replay.BestIndex);
        Assert.Equal(first.LabelRule, replay.LabelRule);
    }

    [Fact]
    public void SavingTheSelectionKeepsTheChosenRuleAndItsDecisionAtATie()
    {
        // Both outcomes are equally common at each duration in every training set, so each probability is one half.
        ReadOnlyDataFrame data =
        [
            ReadOnlySeries.Create([1d, 1, 3, 3, 1, 1, 3, 3], "hours"),
            ReadOnlySeries.Create([0d, 1, 0, 1, 0, 1, 0, 1], "missed"),
        ];
        var original = new LabelRule(threshold: 0.9, tieIsPositive: false);
        var plan = Features.Combine(Hours.ImputeMean()).Then(Classifiers.Logistic(1, original));
        var selected = FrameValidation.SelectThreshold([plan], data, Outcome,
            Splits.FromAssignments([0, 0, 0, 0, 1, 1, 1, 1]), s_cost, s_options, cancellationToken: Token);
        Assert.Equal(new LabelRule(threshold: 0.5, tieIsPositive: true), selected.LabelRule);
        Assert.Equal(original, selected.ProbabilityModel.LabelRule);

        ReadOnlyDataFrame next = [ReadOnlySeries.Create([3d, double.NaN], "hours")];
        Assert.Equal([0.5, 0.5], selected.ProbabilityModel.PredictProbabilities(next));
        Assert.Equal([0, 0], selected.ProbabilityModel.PredictLabels(next));
        Assert.Equal([0.5, 0.5], selected.PredictProbabilities(next));
        Assert.Equal([1, 1], selected.PredictLabels(next));

        using var file = new MemoryStream();
        selected.Save(file);
        file.Position = 0;
        var loaded = FittedFrameLogistic.Load(file);
        Assert.Equal(selected.LabelRule, loaded.LabelRule);
        Assert.Equal([0.5, 0.5], loaded.PredictProbabilities(next));
        Assert.Equal([1, 1], loaded.PredictLabels(next));

        using var modelFile = new MemoryStream();
        selected.ProbabilityModel.Save(modelFile);
        modelFile.Position = 0;
        Assert.Equal(original, FittedFrameLogistic.Load(modelFile).LabelRule);
    }

    [Fact]
    public void ASelectionWithOtherLabelsGivesProbabilitiesAndLabelsBeforeAndAfterSaving()
    {
        // Short visits have label 2 and long ones have label 7. Visits of two hours have both, so their probability is one
        // half. The plan and the chosen rule share that threshold and differ only in what happens at a tie.
        ReadOnlyDataFrame data =
        [
            ReadOnlySeries.Create([1d, 3, 2, 2, 1, 3, 2, 2], "hours"),
            ReadOnlySeries.Create([2d, 7, 2, 7, 2, 7, 2, 7], "missed"),
        ];
        var original = new LabelRule(7, 2, threshold: 0.5, tieIsPositive: false);
        var plan = Features.Combine(Hours.ImputeMean().Standardize()).Then(Classifiers.Logistic(0.3, original));
        var selected = FrameValidation.SelectThreshold([plan], data, Outcome,
            Splits.FromAssignments([0, 0, 0, 0, 1, 1, 1, 1]), Cost(new LabelRule(7, 2)), s_options, cancellationToken: Token);
        Assert.Equal(new LabelRule(7, 2, threshold: 0.5, tieIsPositive: true), selected.LabelRule);

        // A missing duration becomes the mean of two hours.
        ReadOnlyDataFrame next = [ReadOnlySeries.Create([2d, 3, 1, double.NaN], "hours")];
        var fit = plan.Fit(data, Outcome, cancellationToken: Token);
        var probabilities = selected.PredictProbabilities(next);
        Assert.Equal(fit.PredictProbabilities(next), probabilities);
        Assert.Equal((0.5, 0.5), (probabilities[0], probabilities[3]));
        Assert.Equal([7, 7, 2, 7], selected.PredictLabels(next));
        Assert.Equal([2, 7, 2, 2], selected.ProbabilityModel.PredictLabels(next));

        using var file = new MemoryStream();
        selected.Save(file);
        file.Position = 0;
        var loaded = FittedFrameLogistic.Load(file);
        Assert.Equal(probabilities, loaded.PredictProbabilities(next));
        Assert.Equal([7, 7, 2, 7], loaded.PredictLabels(next));

        using var modelFile = new MemoryStream();
        selected.ProbabilityModel.Save(modelFile);
        modelFile.Position = 0;
        Assert.Equal([2, 7, 2, 2], FittedFrameLogistic.Load(modelFile).PredictLabels(next));
    }

    [Fact]
    public void SavingTheSelectionKeepsANegativeTie()
    {
        // Two hours mean a missed visit and none mean a kept one. One hour has both outcomes, so its probability is one
        // half. A false alarm costs more than a miss, so the best rule includes only the visits above one half.
        ReadOnlyDataFrame data =
        [
            ReadOnlySeries.Create([2d, 0, 1, 1, 2, 0, 1, 1], "hours"),
            ReadOnlySeries.Create([1d, 0, 0, 1, 1, 0, 0, 1], "missed"),
        ];
        var search = new ThresholdSearch(ValidationScore.TotalCost(new LabelRule(tieIsPositive: false), 4, 1));
        var plan = Features.Combine(Hours.ImputeMean()).Then(Classifiers.Logistic(0.3, new LabelRule()));
        var selected = FrameValidation.SelectThreshold([plan], data, Outcome,
            Splits.FromAssignments([0, 0, 0, 0, 1, 1, 1, 1]), search, s_options, cancellationToken: Token);
        Assert.Equal(new LabelRule(threshold: 0.5, tieIsPositive: false), selected.LabelRule);

        using var file = new MemoryStream();
        selected.Save(file);
        file.Position = 0;
        var loaded = FittedFrameLogistic.Load(file);
        Assert.Equal(selected.LabelRule, loaded.LabelRule);

        // The plan makes a tie positive, so only the chosen rule gives label 0 to one hour and to missing hours.
        ReadOnlyDataFrame next = [ReadOnlySeries.Create([1d, 2, 0, double.NaN], "hours")];
        var probabilities = loaded.PredictProbabilities(next);
        Assert.Equal((0.5, 0.5), (probabilities[0], probabilities[3]));
        Assert.Equal([0, 1, 0, 0], loaded.PredictLabels(next));
        Assert.Equal([1, 1, 0, 1], selected.ProbabilityModel.PredictLabels(next));
    }

    [Fact]
    public void ScoreWeightsChangeTheRuleAndLeaveTheFitsAlone()
    {
        var data = Frame(s_hours, s_sites, s_labels);
        var outer = Splits.GroupKFold(4, s_people, shuffle: false);
        double[] weights = [.. s_labels.Select(label => label == 1 ? 1d : 20)];
        FrameThresholdResult Evaluate(ThresholdSearch search) => FrameValidation.EvaluateThreshold([Plan(1)], data, Outcome,
            outer, Inner, search, s_options, Person, Token);
        var plain = Evaluate(s_cost);
        var weighted = Evaluate(s_cost.WithWeights(weights, WeightUse.ScoreOnly));
        Assert.Equal(plain.Outer.Predictions, weighted.Outer.Predictions);
        Assert.NotEqual(plain.Selections.Select(fold => fold.LabelRule), weighted.Selections.Select(fold => fold.LabelRule));
        Assert.Equal(Metrics.DecisionsFromLabels(s_labels, weighted.Decisions.ToArray(), new LabelRule(), weights)
            .TotalCost(FalseAlarmCost, MissCost), weighted.Outer.PooledScore);

        foreach (var use in new[] { WeightUse.FitOnly, WeightUse.FitAndScore })
        {
            var search = s_cost.WithWeights(weights, use);
            Assert.Throws<NotSupportedException>(() => Evaluate(search));
            Assert.Throws<NotSupportedException>(() => FrameValidation.SelectThreshold([Plan(1)], data, Outcome, outer,
                search, s_options, Person, Token));
        }
    }

    [Fact]
    public void RowsUsedOnlyForTrainingHaveNoDecision()
    {
        var data = Frame(s_hours, s_sites, s_labels);
        int[] assignments = [.. s_people.Select(person => person < 2 ? person : -1)];
        var result = FrameValidation.EvaluateThreshold([Plan(1)], data, Outcome, Splits.FromAssignments(assignments), Inner,
            s_cost, s_options, Person, Token);
        Assert.Equal(2, result.ProbabilityModels.Count);
        Assert.Equal(assignments, result.Outer.FoldAssignments);
        Assert.Equal(assignments.Select(fold => fold < 0), result.Decisions.Select(double.IsNaN));
        Assert.Equal(assignments.Select(fold => fold < 0), result.Outer.Predictions.Select(double.IsNaN));
        Assert.Contains("Threshold", result.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void AFailedSearchNamesTheFoldsThePlanAndTheSourceRow()
    {
        // Only row 21 has site C. The second plan rejects a site that its training rows lack.
        var sites = s_sites.ToArray();
        sites[21] = "C";
        var data = Frame(s_hours, sites, s_labels);
        FrameLogisticPlan[] plans = [Plan(1), Plan(1, unknownLevel: null)];
        var outer = Splits.GroupKFold(4, s_people, shuffle: false);
        var fold = Splits.Repeat(outer, 1).Draw(24, seed: 0).ToList().FindIndex(split => split.TestRows.Contains(21));
        foreach (var workers in new[] { 1, 3 })
        {
            var error = Assert.Throws<InvalidOperationException>(() => FrameValidation.EvaluateThreshold(plans, data, Outcome,
                outer, Inner, s_cost, s_options with { MaxDegreeOfParallelism = workers }, Person, Token));

            // The first outer fold that trains on row 21 fails in an inner fold.
            Assert.Contains($"outer fold {(fold == 0 ? 1 : 0)}", error.Message, StringComparison.Ordinal);
            Assert.Contains("plan at index 1", error.Message, StringComparison.Ordinal);
            Assert.Contains("on fold", error.Message, StringComparison.Ordinal);
            Assert.Contains("row 21", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void InvalidRequestsFailBeforeAnyFit()
    {
        // No duration is recorded, so fitting any plan would fail with another exception.
        var data = Frame([.. Enumerable.Repeat(double.NaN, 24)], s_sites, s_labels);
        var split = Splits.GroupKFold(4, s_people, shuffle: false);
        FrameLogisticPlan[] plans = [Plan(1)];

        Throws<ArgumentNullException>("plans", plans: null!);
        Throws<ArgumentException>("plans", plans: []);
        var missing = Throws<ArgumentException>("plans", plans: [Plan(1), null!]);
        Assert.Contains("index 1", missing.Message, StringComparison.Ordinal);
        var labels = Throws<ArgumentException>("plans", plans: [Plan(1), Plan(1, new LabelRule(0, 1))]);
        Assert.Contains("index 1", labels.Message, StringComparison.Ordinal);
        Throws<ArgumentException>("search", plans, search: Cost(new LabelRule(0, 1)));
        Throws<ArgumentException>("data", plans, target: Hours);
        Throws<ArgumentException>("data", plans, splitKey: Site);
        Throws<ArgumentException>("data", plans, target: Col.Named<double>("absent"));
        Throws<ArgumentException>("splitKey", plans, splitKey: Outcome);
        Assert.Throws<ArgumentNullException>("search", () => FrameValidation.SelectThreshold(plans, data, Outcome, split,
            null!, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("split", () => FrameValidation.SelectThreshold(plans, data, Outcome, null!,
            s_cost, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("outerSplit", () => FrameValidation.EvaluateThreshold(plans, data, Outcome,
            null!, Inner, s_cost, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("innerSplit", () => FrameValidation.EvaluateThreshold(plans, data, Outcome,
            split, null!, s_cost, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("data", () => FrameValidation.SelectThreshold(plans, null!, Outcome, split,
            s_cost, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("target", () => FrameValidation.SelectThreshold(plans, data, null!, split,
            s_cost, cancellationToken: Token));
        var weights = s_cost.WithWeights([1, 2], WeightUse.ScoreOnly);
        Assert.Throws<ArgumentException>(() => FrameValidation.SelectThreshold(plans, data, Outcome, split, weights,
            cancellationToken: Token));

        var unknown = s_labels.ToArray();
        unknown[13] = 7;
        var badLabel = Assert.Throws<ArgumentException>("data", () => FrameValidation.SelectThreshold(plans,
            Frame(s_hours, s_sites, unknown), Outcome, split, s_cost, cancellationToken: Token));
        Assert.Contains("row 13", badLabel.Message, StringComparison.Ordinal);

        // Holding out rows 2 to 23 leaves two visits, and nobody missed either one.
        var oneClass = Splits.FromAssignments([1, 1, .. Enumerable.Repeat(0, 22)]);
        Assert.Contains("fold 0", Assert.Throws<ArgumentException>("split", () => FrameValidation.SelectThreshold(plans,
            data, Outcome, oneClass, s_cost, cancellationToken: Token)).Message, StringComparison.Ordinal);
        Assert.Contains("fold 0", Assert.Throws<ArgumentException>("outerSplit", () => FrameValidation.EvaluateThreshold(
            plans, data, Outcome, oneClass, Inner, s_cost, cancellationToken: Token)).Message, StringComparison.Ordinal);
        var inner = Assert.Throws<InvalidOperationException>(() => FrameValidation.EvaluateThreshold(plans, data, Outcome,
            split, _ => null!, s_cost, cancellationToken: Token));
        Assert.Contains("outer fold 0", inner.Message, StringComparison.Ordinal);

        T Throws<T>(string parameter, FrameLogisticPlan[] plans, ColumnRef<double>? target = null,
            ThresholdSearch? search = null, ColumnRef? splitKey = null) where T : ArgumentException
        {
            var nested = Assert.Throws<T>(parameter, () => FrameValidation.EvaluateThreshold(plans, data, target ?? Outcome,
                split, Inner, search ?? s_cost, s_options, splitKey, Token));
            var single = Assert.Throws<T>(parameter, () => FrameValidation.SelectThreshold(plans, data, target ?? Outcome,
                split, search ?? s_cost, s_options, splitKey, Token));
            Assert.Equal(nested.Message, single.Message);
            return single;
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void CancellationStopsBeforeAndDuringTheSearch(int workers)
    {
        var data = Frame(s_hours, s_sites, s_labels);
        var split = Splits.GroupKFold(4, s_people, shuffle: false);
        var options = s_options with { MaxDegreeOfParallelism = workers };
        using var before = new CancellationTokenSource();
        before.Cancel();
        var select = Assert.Throws<OperationCanceledException>(() => FrameValidation.SelectThreshold([Plan(1)], data, Outcome,
            split, s_cost, options, Person, before.Token));
        Assert.Equal(before.Token, select.CancellationToken);

        using var during = new CancellationTokenSource();
        var evaluate = Assert.Throws<OperationCanceledException>(() => FrameValidation.EvaluateThreshold([Plan(1)], data,
            Outcome, split, rows =>
            {
                during.Cancel();
                return Inner(rows);
            }, s_cost, options, Person, during.Token));
        Assert.Equal(during.Token, evaluate.CancellationToken);
    }

    [Fact]
    public void PredictingFromASelectionChecksItsArguments()
    {
        var data = Frame(s_hours, s_sites, s_labels);
        var selected = FrameValidation.SelectThreshold([Plan(1)], data, Outcome,
            Splits.GroupKFold(4, s_people, shuffle: false), s_cost, s_options, Person, Token);
        Assert.Throws<ArgumentNullException>("selection", () =>
            ((ThresholdSelection<FittedFrameLogistic>)null!).PredictLabels(data));
        Assert.Throws<ArgumentNullException>("data", () => selected.PredictLabels((IReadOnlyDataFrame)null!));
        Assert.Throws<ArgumentException>("data", () => selected.PredictLabels(data.SelectColumns(Hours)));
        Assert.Empty(selected.PredictLabels(data.SliceRows(0, 0)));
        Assert.Throws<ArgumentNullException>("selection", () =>
            ((ThresholdSelection<FittedFrameLogistic>)null!).PredictProbabilities(data));
        Assert.Throws<ArgumentNullException>("data", () => selected.PredictProbabilities((IReadOnlyDataFrame)null!));
        Assert.Throws<ArgumentException>("data", () => selected.PredictProbabilities(data.SelectColumns(Hours)));
        Assert.Empty(selected.PredictProbabilities(data.SliceRows(0, 0)));
    }
}
