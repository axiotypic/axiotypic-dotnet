// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Concurrent;
using System.Numerics.Tensors;
using Axiotypic.DataFrames;

namespace Axiotypic.MachineLearning;

public sealed class StratifiedGroupTests
{
    private static readonly int[] s_groups = [0, 1, 2, 3, 4, 5, 0, 1, 2, 3, 4, 5];
    private static readonly int[] s_classes = [0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 1, 1];
    private static readonly FitOptions s_options = new() { Seed = 42, MaxDegreeOfParallelism = 1 };
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void EveryPersonIsHeldOutOnceWithBothVisits()
    {
        var split = Splits.StratifiedGroupKFold(3, s_groups, s_classes);
        var report = split.Draw(42);
        Assert.Equal([1, 2, 2, 1, 0, 0, 1, 2, 2, 1, 0, 0], report.FoldAssignments);
        Assert.Equal(3, report.Folds.Count);
        Assert.All(report.Folds, fold =>
        {
            Assert.Equal((2, 4), (fold.TestGroups, fold.TrainingGroups));
            Assert.Equal((4, 8), (fold.TestRows, fold.TrainingRows));
            Assert.Equal([2, 2], fold.TestClassCounts);
            Assert.Equal([4, 4], fold.TrainingClassCounts);
        });
        AssertCounts(report, s_groups, s_classes);
        Assert.DoesNotContain(-1, report.FoldAssignments);
        Assert.Equal(s_groups.Length, report.Folds.Sum(fold => fold.TestRows));
    }

    [Fact]
    public void ClassBalanceCanChangeWhichGroupsGoTogether()
    {
        // Giving the equally sized groups to the smallest fold would put every event in fold 1.
        int[] groups = [0, 1, 2, 3, 0, 1, 2, 3];
        int[] classes = [0, 1, 0, 1, 0, 1, 0, 1];
        var report = Splits.StratifiedGroupKFold(2, groups, classes, shuffle: false).Draw(42);
        Assert.Equal([0, 1, 1, 0, 0, 1, 1, 0], report.FoldAssignments);
        Assert.All(report.Folds, fold => Assert.Equal([2, 2], fold.TestClassCounts));
    }

    [Fact]
    public void EqualIncreasesInClassImbalanceFavorTheSmallerFold()
    {
        // Five rows of each class. The last group's overlap is (2 × 1 + 1 × 3) / 25 or (2 × 2 + 1 × 1) / 25.
        int[] groups = [0, 0, 0, 0, 1, 1, 1, 2, 2, 2];
        int[] classes = [0, 1, 1, 1, 0, 0, 1, 0, 0, 1];
        var draw = Splits.StratifiedGroupKFold(2, groups, classes, shuffle: false).Draw(42);
        Assert.Equal([0, 0, 0, 0, 1, 1, 1, 1, 1, 1], draw.FoldAssignments);
    }

    [Fact]
    public void AGroupThatLeavesTheHoldoutErrorUnchangedStaysInTraining()
    {
        // Out of seven rows per class, (1, 5) and (5, 6) are equally far from (3.5, 3.5).
        // Skipping the second group lets the third bring the test counts closer, to (3, 6).
        int[] groups = [0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 1, 2, 2, 2];
        int[] classes = [0, 1, 1, 1, 1, 1, 0, 0, 0, 0, 1, 0, 0, 1];
        var draw = Splits.StratifiedGroupHoldout(0.5, groups, classes, shuffle: false).Draw(42);
        Assert.Equal([3, 6], draw.Folds[0].TestClassCounts);
        var larger = Splits.StratifiedGroupHoldout(0.500001, groups, classes, shuffle: false).Draw(42);
        Assert.Equal([5, 6], larger.Folds[0].TestClassCounts);
    }

    [Fact]
    public void AShareOneStepAboveTheMidpointCanImproveEveryClass()
    {
        int[] groups = [0, 0, 1, 1, 2, 2];
        int[] classes = [0, 1, 0, 1, 0, 1];
        var tied = Splits.StratifiedGroupHoldout(0.5, groups, classes, shuffle: false).Draw(42);
        var above = Splits.StratifiedGroupHoldout(Math.BitIncrement(0.5), groups, classes, shuffle: false).Draw(42);
        Assert.Equal(1, tied.Folds[0].TestGroups);
        Assert.Equal(2, above.Folds[0].TestGroups);
    }

    [Fact]
    public void EquallyGoodFallbackGroupsFollowVisitOrder()
    {
        // Each side loses one training class. Either side is equally far from half of each class.
        int[] groups = [0, 0, 0, 0, 0, 1, 1];
        int[] classes = [0, 1, 1, 1, 1, 2, 1];
        var draw = Splits.StratifiedGroupHoldout(0.5, groups, classes, shuffle: false).Draw(42);
        Assert.Equal([1, 4, 0], draw.Folds[0].TestClassCounts);
    }

    [Fact]
    public void KeepingBothTrainingLabelsTakesPriorityOverCloserClassShares()
    {
        // Placing the last group with the first would balance class 1 better but hold out all of class 0.
        int[] groups = [0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 1, 2, 2, 2, 2, 2];
        int[] classes = [0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 1, 1, 0, 1, 1, 1, 1];
        var report = Splits.StratifiedGroupKFold(2, groups, classes, shuffle: false).Draw(42);
        AssertCounts(report, groups, classes);
        Assert.Equal([1, 9], report.Folds[0].TrainingClassCounts);
        Assert.Equal([6, 1], report.Folds[1].TrainingClassCounts);
    }

    [Fact]
    public void APersonWithBothLabelsCanSupplyOneFoldWhenTwoOthersSupplyTheOther()
    {
        // The two largest groups each have one class. Putting them in separate folds leaves
        // no place for the mixed group without removing a training class from one fold.
        int[] groups = [0, 0, 0, 1, 1, 1, 2, 2];
        double[] labels = [0, 0, 0, 1, 1, 1, 0, 1];
        var split = Splits.StratifiedGroupKFold(2, groups, labels);
        var x = Tensor.Create(new double[8], [8, 1]);
        var result = Validation.CrossValidate(Classifiers.PositiveShare(), x, labels, split, s_options, Token);
        var draw = split.Draw(42);
        Assert.Equal(draw.FoldAssignments, result.FoldAssignments);
        AssertCounts(draw, groups, Array.ConvertAll(labels, label => (int)label));
        Assert.All(draw.Folds, fold => Assert.DoesNotContain(0, fold.TrainingClassCounts));
    }

    [Fact]
    public void CountsIncludeRowsThatGiveNoWeightToAFit()
    {
        double[] labels = [0, 1, 0, 1];
        var split = Splits.StratifiedGroupKFold(2, [0, 0, 1, 1], labels, shuffle: false);
        Assert.Equal([1, 1], split.Draw(42).Folds[0].TrainingClassCounts);
        var x = Tensor.Create(new double[4], [4, 1]);
        var error = Assert.Throws<ArgumentException>("weights", () =>
            Validation.CrossValidateWeighted(Classifiers.PositiveShare(), x, labels, [1, 1, 1, 0], split,
                options: s_options, cancellationToken: Token));
        Assert.Contains("fold 0", error.Message, StringComparison.Ordinal);
        Assert.Contains("class 1 with positive weight", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AllEventsInOneGroupGiveCountsEvenWhenAClassifierCannotFit()
    {
        int[] groups = [0, 0, 0, 0, 0, 1, 1, 1, 2, 2];
        int[] classes = [7, 7, 7, 7, 7, 0, 0, 0, 0, 0];
        var split = Splits.StratifiedGroupKFold(3, groups, classes);
        var report = split.Draw(42);
        AssertCounts(report, groups, classes);
        Assert.Equal([5, 3, 2], report.Folds.Select(fold => fold.TestRows));
        Assert.Equal([5, 0], report.Folds[0].TestClassCounts);
        Assert.Equal([0, 5], report.Folds[0].TrainingClassCounts);

        var x = Tensor.Create(new double[10], [10, 1]);
        var plan = Classifiers.PositiveShare(new LabelRule(7, 0));
        var labels = Array.ConvertAll(classes, i => (double)i);
        var error = Assert.Throws<ArgumentException>("split", () =>
            Validation.CrossValidate(plan, x, labels, split, s_options, Token));
        Assert.Contains("fold 0", error.Message, StringComparison.Ordinal);
        Assert.Contains("class 7", error.Message, StringComparison.Ordinal);

        var holdout = Splits.StratifiedGroupHoldout(0.5, groups, classes);
        var draw = holdout.Draw(42);
        AssertCounts(draw, groups, classes);
        var fold = Assert.Single(draw.Folds);
        Assert.Equal([0, 3], fold.TestClassCounts);
        Assert.Equal([5, 2], fold.TrainingClassCounts);
        Assert.Equal((1, 2), (fold.TestGroups, fold.TrainingGroups));
        var fitted = Validation.CrossValidate(plan, x, labels, holdout, s_options, Token);
        Assert.Equal(draw.FoldAssignments, fitted.FoldAssignments);
    }

    [Fact]
    public void TwoGroupsWithDifferentLabelsCannotSupplyBothTrainingClasses()
    {
        double[] labels = [0, 0, 7, 7];
        var holdout = Splits.StratifiedGroupHoldout(0.5, [1, 1, 2, 2], labels, shuffle: false);
        var report = holdout.Draw(42);
        Assert.Equal([0, 0, -1, -1], report.FoldAssignments);
        Assert.Equal([0, 2], report.Folds[0].TrainingClassCounts);
        var x = Tensor.Create(new double[4], [4, 1]);
        var plan = Classifiers.PositiveShare(new LabelRule(7, 0));
        var error = Assert.Throws<ArgumentException>("split", () =>
            Validation.CrossValidate(plan, x, labels, holdout, s_options, Token));
        Assert.Contains("fold 0", error.Message, StringComparison.Ordinal);
        Assert.Contains("class 0", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheSeedAndWhichLabelsMatchAreEnoughToRepeatTheSplit(bool holdout)
    {
        StratifiedGroupSplit Make<T, U>(T[] groups, U[] classes, bool shuffle = true)
            where T : notnull, IEquatable<T> where U : notnull, IEquatable<U> =>
            holdout ? Splits.StratifiedGroupHoldout(1.0 / 3, groups, classes, shuffle)
                : Splits.StratifiedGroupKFold(3, groups, classes, shuffle);

        var groups = Array.ConvertAll(s_groups, i => (char)('Z' - i));
        var classes = Array.ConvertAll(s_classes, i => i == 0 ? "high" : "low");
        var split = Make(groups, classes);
        Array.Clear(groups);
        Array.Clear(classes);
        var expected = Make(s_groups, s_classes).Draw(42);
        if (holdout)
        {
            Assert.Equal([0, -1, -1, -1, -1, 0, 0, -1, -1, -1, -1, 0], expected.FoldAssignments);
        }

        AssertCounts(expected, s_groups, s_classes);
        Assert.Equal(expected.FoldAssignments, split.Draw(42).FoldAssignments);
        Assert.NotEqual(expected.FoldAssignments, split.Draw(43).FoldAssignments);
        var fixedOrder = Make(s_groups, s_classes, shuffle: false);
        Assert.Equal(fixedOrder.Draw(42).FoldAssignments, fixedOrder.Draw(43).FoldAssignments);

        var x = Tensor.Create(new double[12], [12, 1]);
        var labels = Array.ConvertAll(s_classes, i => (double)i);
        foreach (var workers in new[] { 1, 3 })
        {
            var report = Validation.CrossValidate(Classifiers.PositiveShare(), x, labels, split,
                s_options with { MaxDegreeOfParallelism = workers }, Token);
            Assert.Equal(expected.FoldAssignments, report.FoldAssignments);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NestedFitsKeepGroupsIntactAtBothLevels(bool holdout)
    {
        var outer = Splits.StratifiedGroupKFold(3, s_groups, s_classes);
        var inner = holdout ? Splits.StratifiedGroupHoldout(0.5, s_groups, s_classes)
            : Splits.StratifiedGroupKFold(2, s_groups, s_classes);
        var fits = new ConcurrentBag<(ulong Seed, int[] Rows)>();
        double[] rows = [.. Enumerable.Range(0, 12).Select(i => (double)i)];
        var result = Validation.EvaluateSelection([new Recorder(fits)], Tensor.Create(rows, [12, 1]), rows,
            outer, inner.ForRows, Metrics.RootMeanSquaredError, BestScore.Smallest,
            options: s_options with { MaxDegreeOfParallelism = 3 }, cancellationToken: Token);
        Assert.Equal(outer.Draw(42).FoldAssignments, result.Outer.FoldAssignments);
        foreach (var choice in result.Selections)
        {
            int[] training = [.. Enumerable.Range(0, 12).Except(choice.TestRows)];
            var groups = Array.ConvertAll(training, i => s_groups[i]);
            var classes = Array.ConvertAll(training, i => s_classes[i]);
            var local = inner.ForRows(training).Draw(choice.Seed);
            AssertCounts(local, groups, classes);
            Assert.Empty(groups.Intersect(choice.TestRows.Select(i => s_groups[i])));
            var actual = fits.Where(fit => fit.Seed == choice.Seed).Select(fit => fit.Rows).ToArray();
            Assert.Equal(inner.Folds + 1, actual.Length);
            Assert.Contains(actual, fit => fit.SequenceEqual(training));
            for (var fold = 0; fold < inner.Folds; fold++)
            {
                int[] kept = [.. training.Where((_, i) => local.FoldAssignments[i] != fold)];
                Assert.Contains(actual, fit => fit.SequenceEqual(kept));
            }
        }
    }

    [Fact]
    public void RestrictingAHoldoutRebuildsBothSetsOfLabelsForEarlyStopping()
    {
        int[] groups = [5, 1, 1, 3, 2, 3, 2, 4];
        int[] classes = [8, 9, 1, 2, 2, 1, 1, 8];
        int[] rows = [1, 2, 4, 6];
        var split = Splits.StratifiedGroupHoldout(0.5, groups, classes);
        var expected = Splits.StratifiedGroupHoldout(0.5, [1, 1, 2, 2], [9, 1, 2, 1]).Draw(42);
        var local = split.ForRows(rows).Draw(42);
        Assert.Equal(expected.FoldAssignments, local.FoldAssignments);
        Assert.Equal(expected.Folds[0].TestClassCounts, local.Folds[0].TestClassCounts);
        Assert.Equal(expected.Folds[0].TrainingClassCounts, local.Folds[0].TrainingClassCounts);
        Assert.Equal(expected.FoldAssignments, split.HoldoutForRows(groups.Length, rows).Assign(rows.Length, 42));
        Assert.Throws<ArgumentException>("rows", () => split.ForRows([1, 2]));
    }

    [Fact]
    public void BothSeriesUseTheirCategoryComparersAndIgnoreUnusedLevels()
    {
        var places = CategorySet.Create(new HashSet<string>(["a", "b", "c", "d"], StringComparer.OrdinalIgnoreCase));
        var outcomes = CategorySet.Create(new SortedSet<string>(["y", "n", "x"], StringComparer.OrdinalIgnoreCase));
        var groups = new Series<string>(["A", "b", "C", "a", "B", "c"], categories: places);
        var classes = new Series<string>(["Y", "y", "Y", "n", "N", "N"], categories: outcomes);
        var draw = Splits.StratifiedGroupKFold(3, groups, classes, shuffle: false).Draw(9);
        Assert.Equal([0, 1, 2, 0, 1, 2], draw.FoldAssignments);
        Assert.All(draw.Folds, fold => Assert.Equal([1, 1], fold.TestClassCounts));
    }

    [Fact]
    public void BadInputsIdentifyTheArgumentAndMissingRow()
    {
        int[] groups = [1, 1, 2];
        Assert.Throws<ArgumentOutOfRangeException>("folds", () => Splits.StratifiedGroupKFold(1, groups, groups));
        Assert.Throws<ArgumentException>("groups", () => Splits.StratifiedGroupKFold(3, groups, groups));
        Assert.Throws<ArgumentException>("groups", () => Splits.StratifiedGroupHoldout(0.5, [1, 1, 1], groups));
        Assert.Throws<ArgumentException>("classes", () => Splits.StratifiedGroupKFold(2, groups, [1, 1]));
        var missing = Assert.Throws<ArgumentException>("groups", () =>
            Splits.StratifiedGroupKFold(2, new[] { "a", null!, "b" }, groups));
        Assert.Contains("row 1", missing.Message, StringComparison.Ordinal);
        var absent = Assert.Throws<ArgumentException>("classes", () =>
            Splits.StratifiedGroupHoldout(0.5, groups, new[] { 1, double.NaN, 0 }));
        Assert.Contains("row 1", absent.Message, StringComparison.Ordinal);
        foreach (var share in new[] { 0, 1, double.NaN })
        {
            Assert.Throws<ArgumentOutOfRangeException>("share", () => Splits.StratifiedGroupHoldout(share, groups, groups));
        }

        var split = Splits.StratifiedGroupKFold(2, groups, groups);
        Assert.Throws<ArgumentException>("rows", () => split.ForRows([0, 2, 2]));
        Assert.Throws<ArgumentException>("rows", () => split.ForRows([0, 2, 3]));
    }

    private static void AssertCounts(StratifiedGroupAssignment report, int[] groups, int[] classes)
    {
        var all = Enumerable.Range(0, groups.Length).ToArray();
        for (var i = 0; i < report.Folds.Count; i++)
        {
            var fold = report.Folds[i];
            var test = all.Where(row => report.FoldAssignments[row] == i).ToArray();
            var train = all.Except(test).ToArray();
            var held = test.Select(row => groups[row]).Distinct().ToArray();
            var kept = train.Select(row => groups[row]).Distinct().ToArray();
            Assert.Empty(held.Intersect(kept));
            Assert.Equal((held.Length, kept.Length), (fold.TestGroups, fold.TrainingGroups));
            Assert.Equal((test.Length, train.Length), (fold.TestRows, fold.TrainingRows));
            Assert.Equal(classes.Distinct().Select(c => test.Count(row => classes[row] == c)), fold.TestClassCounts);
            Assert.Equal(classes.Distinct().Select(c => train.Count(row => classes[row] == c)), fold.TrainingClassCounts);
        }
    }

    private sealed class Recorder(ConcurrentBag<(ulong Seed, int[] Rows)> fits) : IRegressor<MeanRegressionModel>
    {
        public MeanRegressionModel Fit(Tensor<double> features, double[] targets, FitOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            fits.Add((options!.Seed!.Value, Array.ConvertAll(targets, i => (int)i)));
            return Regressors.Mean().Fit(features, targets, options, cancellationToken);
        }
    }
}
