// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning.Modeling;

public sealed class FrameMulticlassValidationTests
{
    private static readonly ColumnRef<double> Hours = Col.Named<double>("hours");
    private static readonly ColumnRef<string> Site = Col.Named<string>("site");
    private static readonly ColumnRef<int> Person = Col.Named<int>("person");
    private static readonly ColumnRef<string> Outcome = Col.Named<string>("outcome");
    private static readonly FitOptions s_options = new() { Seed = 1729, MaxDegreeOfParallelism = 3 };

    // ReferenceValues/frame_multinomial.py in Axiotypic.MachineLearning.Tests describes these visits. In the last fold,
    // nobody missed a visit. Only the middle fold has visits to site D.
    private static readonly JsonElement s_reference = ReferenceFile.Load("frame_multinomial.json");
    private static readonly ClassLabels s_classes = new(Texts("classes"));
    private static readonly string[] s_outcomes = Texts("outcomes");
    private static readonly int[] s_people = Integers("people");
    private static readonly int[] s_folds = Integers("folds");
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static ReadOnlyDataFrame Visits =>
    [
        ReadOnlySeries.Create([.. s_reference.GetProperty("hours").EnumerateArray()
            .Select(value => value.ValueKind == JsonValueKind.Null ? double.NaN : value.GetDouble())], "hours"),
        ReadOnlySeries.Create(Texts("sites"), "site"),
        ReadOnlySeries.Create(s_people, "person"),
        ReadOnlySeries.Create(s_outcomes, "outcome"),
    ];

    private static string[] Texts(string name) =>
        [.. s_reference.GetProperty(name).EnumerateArray().Select(value => value.GetString()!)];

    private static int[] Integers(string name) =>
        [.. s_reference.GetProperty(name).EnumerateArray().Select(value => value.GetInt32())];

    private static FrameMultinomialLogisticPlan Plan(double penalty = 1, string? unknownLevel = "Other",
        ClassLabels? classes = null) =>
        Features.Combine(Hours.ImputeMean().Standardize(), Site.Trim().Treatment("A", unknownLevel: unknownLevel))
            .Then(Classifiers.MultinomialLogistic(classes ?? s_classes, penalty, tolerance: 1e-12));

    private static double[] Values(ReadOnlyTensorSpan<double> matrix)
    {
        var values = new double[matrix.FlattenedLength];
        matrix.FlattenTo(values);
        return values;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void TheSearchMatchesExactFitsOfEveryFoldAndPenalty(int workers)
    {
        var expected = s_reference.GetProperty("plans").EnumerateArray().ToArray();
        FrameMultinomialLogisticPlan[] plans =
            [.. expected.Select(plan => Plan(plan.GetProperty("penalty").GetDouble()))];
        var scores = new ValidationScores(ValidationScore.LogLoss);
        var split = Splits.FromAssignments(s_folds);
        var options = s_options with { MaxDegreeOfParallelism = workers };
        var choice = FrameValidation.SelectBest(scores, plans, Visits, Outcome, split, options, Person, Token);

        var best = s_reference.GetProperty("best").GetInt32();
        Assert.Equal(1, best);
        Assert.Equal(best, choice.BestIndex);
        Assert.Equal(expected.Select(plan => plan.GetProperty("log_loss").GetDouble()),
            choice.Scores.Select(score => score.PooledScore), (a, b) => Math.Abs(a - b) < 1e-9);
        for (var i = 0; i < plans.Length; i++)
        {
            var report = FrameValidation.CrossValidate(scores, plans[i], Visits, Outcome, split, options, Person, Token);
            Assert.Equal([s_outcomes.Length, 3], report.Probabilities.Lengths);
            var exact = ReferenceFile.Doubles(expected[i].GetProperty("probabilities"));
            Assert.All(exact.Zip(Values(report.Probabilities)), pair => Assert.Equal(pair.First, pair.Second, 1e-9));
            Assert.Equal(choice.Scores[i].PooledScore, report.PooledScore);
            Assert.Equal(s_folds, report.FoldAssignments);
        }

        // The winner learns from every row, including the site that only one fold has. Levels are in order of appearance.
        var refit = plans[best].Fit(Visits, Outcome, splitKey: Person, cancellationToken: Token);
        Assert.Equal(["A", .. Texts("sites").Distinct().Where(site => site != "A"), "Other"],
            Assert.IsType<FittedTreatmentFeature>(choice.Model.Encoder.Features[1]).Levels.Keys);
        Assert.Equal(Values(refit.PredictProbabilities(Visits)), Values(choice.Model.PredictProbabilities(Visits)));
    }

    [Fact]
    public void GroupedFoldsMatchSeparateFitsOnTheSameRows()
    {
        var plan = Plan();
        var split = Splits.GroupKFold(3, s_people);
        var progress = new ValidationProgress();
        var scores = new ValidationScores(ValidationScore.LogLoss)
        {
            KeepModels = true,
            IncludeTrainingScores = true,
            IncludeTimings = true,
            Progress = progress,
        };
        var report = FrameValidation.CrossValidate(scores, plan, Visits, Outcome, split, s_options, Person, Token);
        Assert.Equal(3, progress.Read().CompletedFolds);
        Assert.Equal(3, report.Timings.Count);
        for (var fold = 0; fold < 3; fold++)
        {
            int[] test = [.. Enumerable.Range(0, s_people.Length).Where(row => report.FoldAssignments[row] == fold)];
            int[] train = [.. Enumerable.Range(0, s_people.Length).Except(test)];
            Assert.Empty(train.Select(row => s_people[row]).Intersect(test.Select(row => s_people[row])));
            var manual = plan.Fit(Visits.TakeRows(train), Outcome, splitKey: Person, cancellationToken: Token);
            var query = Visits.TakeRows(test).SelectColumns(Site, Hours);
            var predicted = manual.PredictProbabilities(query);
            var labels = manual.PredictLabels(query);
            string[] actual = [.. test.Select(row => s_outcomes[row])];
            Assert.Equal(labels, report.FoldModels[fold].PredictLabels(query));
            Assert.Equal(Metrics.MulticlassLogLoss(actual, predicted, s_classes), report.FoldScores[fold], 1e-14);
            var training = manual.PredictProbabilities(Visits.TakeRows(train));
            Assert.Equal(Metrics.MulticlassLogLoss([.. train.Select(row => s_outcomes[row])], training, s_classes),
                report.Metrics[0].TrainingScores[fold].Value, 1e-14);
            for (var i = 0; i < test.Length; i++)
            {
                Assert.Equal(labels[i], report.PredictedLabels[test[i]]);
                for (var k = 0; k < 3; k++)
                {
                    Assert.Equal(predicted[i, k], report.Probabilities[test[i], k]);
                }
            }
        }
    }

    [Fact]
    public void ATestFoldWithoutAClassKeepsItsColumn()
    {
        var scores = new ValidationScores(ValidationScore.LogLoss);
        var split = Splits.FromAssignments(s_folds);
        var report = FrameValidation.CrossValidate(scores, Plan(), Visits, Outcome, split, cancellationToken: Token);
        var missed = s_classes.IndexOf("missed");
        int[] test = [.. Enumerable.Range(0, s_folds.Length).Where(row => s_folds[row] == 2)];
        Assert.DoesNotContain("missed", test.Select(row => s_outcomes[row]));
        foreach (var row in test)
        {
            var total = 0d;
            for (var k = 0; k < 3; k++)
            {
                Assert.InRange(report.Probabilities[row, k], 1e-6, 1);
                total += report.Probabilities[row, k];
            }

            Assert.Equal(1, total, 1e-14);
        }

        var counts = report.CountDecisions(fold: 2);
        Assert.Equal(s_classes, counts.Classes);
        Assert.Equal(0, s_classes.Labels.Sum(predicted => counts.GetCount("missed", predicted)));
        Assert.Equal(test.Count(row => report.PredictedLabels[row] == s_classes.Labels[missed]),
            s_classes.Labels.Sum(actual => counts.GetCount(actual, "missed")));
    }

    [Fact]
    public void AHeldOutNumberOrSiteCannotChangeTheFittedState()
    {
        // The last two rows are the test fold. Only their hours and site change.
        static ReadOnlyDataFrame Data(string site, double hours) =>
        [
            ReadOnlySeries.Create([0d, 2, double.NaN, 4, 2, 1, hours, double.NaN], "hours"),
            ReadOnlySeries.Create(["A", "B", "A", "B", "B", "A", site, site], "site"),
            ReadOnlySeries.Create(["late", "missed", "on time", "late", "missed", "on time", "late", "missed"], "outcome"),
        ];
        var split = Splits.FromAssignments([-1, -1, -1, -1, -1, -1, 0, 0]);
        var scores = new ValidationScores(ValidationScore.LogLoss) { KeepModels = true };
        MulticlassValidationResult<FittedFrameMultinomialLogistic> Run(ReadOnlyDataFrame data)
        {
            var report = FrameValidation.CrossValidate(scores, Plan(), data, Outcome, split, cancellationToken: Token);
            var model = Assert.Single(report.FoldModels);
            var hours = Assert.IsType<FittedNumericFeature>(model.Encoder.Features[0]);
            // The mean of 0, 2, 4, 2 and 1 fills the gap, and the sum of squares is 8.8 over six rows.
            Assert.Equal(1.8, hours.FillValue, 1e-14);
            Assert.NotNull(hours.Standardizer);
            Assert.Equal(1.8, hours.Standardizer.Means[0], 1e-14);
            Assert.Equal(Math.Sqrt(8.8 / 6), hours.Standardizer.Scales[0], 1e-14);
            Assert.Equal(["A", "B", "Other"],
                Assert.IsType<FittedTreatmentFeature>(model.Encoder.Features[1]).Levels.Keys);
            Assert.All(Enumerable.Range(0, 6), row => Assert.Null(report.PredictedLabels[row]));
            return report;
        }

        var high = Run(Data("C", 1000));
        var low = Run(Data("D", -1000));
        Assert.Equal(high.FoldModels[0].Model.Intercepts.ToArray(), low.FoldModels[0].Model.Intercepts.ToArray());
        Assert.Equal(Values(high.FoldModels[0].Model.Slopes), Values(low.FoldModels[0].Model.Slopes));
        // The hours of the first test row do matter for its own prediction. The second row has a gap, so nothing differs.
        Assert.NotEqual(high.Probabilities[6, 0], low.Probabilities[6, 0]);
        Assert.Equal(high.Probabilities[7, 0], low.Probabilities[7, 0]);
    }

    [Fact]
    public void ScoreOnlyWeightsLeaveTheFitsAlone()
    {
        var split = Splits.FromAssignments(s_folds);
        var scores = new ValidationScores(ValidationScore.LogLoss);
        double[] weights = [.. s_people.Select(person => person == 0 ? 3d : person == 4 ? 1 : 0.5)];
        var original = FrameValidation.CrossValidate(scores, Plan(), Visits, Outcome, split, cancellationToken: Token);
        var weighted = FrameValidation.CrossValidate(scores.WithWeights(weights, WeightUse.ScoreOnly), Plan(), Visits,
            Outcome, split, cancellationToken: Token);
        Assert.Equal(Values(original.Probabilities), Values(weighted.Probabilities));
        var probabilities = Tensor.Create(Values(original.Probabilities), [s_people.Length, 3]);
        Assert.Equal(Metrics.MulticlassLogLoss(s_outcomes, probabilities, s_classes, weights), weighted.PooledScore, 1e-14);
        Assert.NotEqual(original.PooledScore, weighted.PooledScore);

        foreach (var use in new[] { WeightUse.FitOnly, WeightUse.FitAndScore })
        {
            var fitted = scores.WithWeights(weights, use);
            Assert.Throws<NotSupportedException>(() => FrameValidation.CrossValidate(fitted, Plan(), Visits, Outcome,
                split, cancellationToken: Token));
            Assert.Throws<NotSupportedException>(() => FrameValidation.SelectBest(fitted, [Plan()], Visits, Outcome,
                split, cancellationToken: Token));
        }
    }

    [Fact]
    public void AFoldThatCannotTrainOnAClassIsFoundBeforeAnyFit()
    {
        // Every hour is missing, so the first fit would fail.
        ReadOnlyDataFrame data =
        [
            ReadOnlySeries.Create([double.NaN, double.NaN, double.NaN, double.NaN, double.NaN], "hours"),
            ReadOnlySeries.Create(["late", "on time", "missed", "late", "on time"], "outcome"),
        ];
        var plan = Features.Combine(Hours.ImputeMean()).Then(Classifiers.MultinomialLogistic(s_classes, penalty: 1));
        var progress = new ValidationProgress();
        var scores = new ValidationScores(ValidationScore.LogLoss) { Progress = progress };
        var split = Splits.FromAssignments([0, 0, 1, 1, 1]);
        var single = Assert.Throws<ArgumentException>("split", () => FrameValidation.CrossValidate(scores, plan, data,
            Outcome, split, cancellationToken: Token));
        var search = Assert.Throws<ArgumentException>("split", () => FrameValidation.SelectBest(scores, [plan, plan],
            data, Outcome, split, cancellationToken: Token));
        foreach (var error in new[] { single, search })
        {
            Assert.Contains("fold 1", error.Message, StringComparison.Ordinal);
            Assert.Contains("class 'missed'", error.Message, StringComparison.Ordinal);
        }

        Assert.Equal(0, progress.Read().FoldCount);
    }

    [Fact]
    public void TooManyProbabilitiesAreRejectedBeforeValidationStarts()
    {
        // Each fold has one row of every class. The probabilities of all the rows need one element more than 2^31 - 1.
        const int Classes = 32_768;
        string[] labels = [.. Enumerable.Range(0, Classes).Select(position => $"class {position}")];
        ReadOnlyDataFrame data =
        [
            ReadOnlySeries.Create(new double[2 * Classes], "hours"),
            ReadOnlySeries.Create<string>([.. labels, .. labels], "outcome"),
        ];
        var plan = Features.Combine(Hours.ImputeMean())
            .Then(Classifiers.MultinomialLogistic(new ClassLabels(labels), penalty: 1));
        var progress = new ValidationProgress();
        var scores = new ValidationScores(ValidationScore.LogLoss) { Progress = progress };
        var split = Splits.FromAssignments([.. new int[Classes], .. Enumerable.Repeat(1, Classes)]);
        var fit = Assert.Throws<ArgumentException>("train", () => plan.Fit(data, Outcome, cancellationToken: Token));
        var single = Assert.Throws<ArgumentException>("data", () => FrameValidation.CrossValidate(scores, plan, data,
            Outcome, split, cancellationToken: Token));
        var search = Assert.Throws<ArgumentException>("data", () => FrameValidation.SelectBest(scores, [plan, plan],
            data, Outcome, split, cancellationToken: Token));
        foreach (var error in new[] { fit, single, search })
        {
            Assert.Contains("The classes times the rows", error.Message, StringComparison.Ordinal);
        }

        Assert.Equal(0, progress.Read().FoldCount);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void AFailedFoldNamesTheFoldTheStepAndTheSourceRow(int workers)
    {
        // Without a reserved level, the fits without site D cannot predict it.
        var scores = new ValidationScores(ValidationScore.LogLoss);
        var split = Splits.FromAssignments(s_folds);
        var options = s_options with { MaxDegreeOfParallelism = workers };
        var row = Array.IndexOf(Texts("sites"), "D");
        var error = Assert.Throws<InvalidOperationException>(() => FrameValidation.CrossValidate(scores,
            Plan(unknownLevel: null), Visits, Outcome, split, options, Person, Token));
        Assert.Contains("Fold 1 failed while predicting", error.Message, StringComparison.Ordinal);
        Assert.Contains("'site'", error.Message, StringComparison.Ordinal);
        Assert.Contains($"row {row}.", error.Message, StringComparison.Ordinal);
        var search = Assert.Throws<InvalidOperationException>(() => FrameValidation.SelectBest(scores,
            [Plan(), Plan(unknownLevel: null)], Visits, Outcome, split, options, Person, Token));
        Assert.Contains("plan", search.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("1", search.Message, StringComparison.Ordinal);
        Assert.Contains("'site'", search.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheFirstOfTwoEqualPlansWins()
    {
        var scores = new ValidationScores(ValidationScore.LogLoss);
        var split = Splits.FromAssignments(s_folds);
        var choice = FrameValidation.SelectBest(scores, [Plan(30), Plan(1), Plan(1)], Visits, Outcome, split,
            s_options, Person, Token);
        Assert.Equal(1, choice.BestIndex);
        Assert.Equal(choice.Scores[1].PooledScore, choice.Scores[2].PooledScore);
        Assert.Equal(choice.Scores[1].PooledScore, choice.Best.PooledScore);
        Assert.Empty(choice.Best.FoldModels);
    }

    [Fact]
    public void PlansCanUseOtherColumnsButNotOtherClasses()
    {
        var scores = new ValidationScores(ValidationScore.LogLoss);
        var split = Splits.FromAssignments(s_folds);
        var hoursOnly = Features.Combine(Hours.ImputeMean()).Then(Classifiers.MultinomialLogistic(s_classes, penalty: 1));
        var choice = FrameValidation.SelectBest(scores, [hoursOnly, Plan()], Visits, Outcome, split, s_options, Person,
            Token);
        foreach (var (plan, index) in new[] { (hoursOnly, 0), (Plan(), 1) })
        {
            var alone = FrameValidation.CrossValidate(scores, plan, Visits, Outcome, split, s_options, Person, Token);
            Assert.Equal(alone.PooledScore, choice.Scores[index].PooledScore);
        }

        var reordered = Plan(classes: new ClassLabels([.. s_classes.Labels.Reverse()]));
        var error = Assert.Throws<ArgumentException>("plans", () => FrameValidation.SelectBest(scores,
            [Plan(), Plan(30), reordered], Visits, Outcome, split, cancellationToken: Token));
        Assert.Contains("index 2", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void InvalidAndCanceledRequestsFail()
    {
        var scores = new ValidationScores(ValidationScore.LogLoss);
        var split = Splits.FromAssignments(s_folds);
        Assert.Throws<ArgumentException>("plans", () => FrameValidation.SelectBest(scores, [], Visits, Outcome, split,
            cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("scores", () => FrameValidation.CrossValidate(null!, Plan(), Visits,
            Outcome, split, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("split", () => FrameValidation.CrossValidate(scores, Plan(), Visits,
            Outcome, null!, cancellationToken: Token));
        Assert.Throws<ArgumentException>(() => FrameValidation.CrossValidate(scores, Plan(), Visits, Outcome,
            Splits.FromAssignments([0, 1, 2]), cancellationToken: Token));

        // A score for two labels cannot rate three probabilities.
        var binary = new ValidationScores(ValidationScore.BrierScore);
        Assert.Throws<ArgumentException>("scores", () => FrameValidation.CrossValidate(binary, Plan(), Visits, Outcome,
            split, cancellationToken: Token));

        string[] outcomes = [.. s_outcomes];
        outcomes[7] = "Sam Smith";
        var unknown = Assert.Throws<ArgumentException>("data", () => FrameValidation.CrossValidate(scores, Plan(),
            Visits.WithColumn(ReadOnlySeries.Create(outcomes, "outcome")), Outcome, split, cancellationToken: Token));
        Assert.Contains("row 7", unknown.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Sam", unknown.Message, StringComparison.Ordinal);

        using var source = new CancellationTokenSource();
        source.Cancel();
        var canceled = Assert.Throws<OperationCanceledException>(() => FrameValidation.CrossValidate(scores, Plan(),
            Visits, Outcome, split, cancellationToken: source.Token));
        Assert.Equal(source.Token, canceled.CancellationToken);
        Assert.Throws<OperationCanceledException>(() => FrameValidation.SelectBest(scores, [Plan()], Visits, Outcome,
            split, cancellationToken: source.Token));
    }
}
