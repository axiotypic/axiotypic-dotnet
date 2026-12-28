// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.MachineLearning;

public sealed class SplitsTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EveryGroupStaysInOneFold(bool shuffle)
    {
        // 54 children with four rows each, in the shape of a study with four visits.
        var children = Enumerable.Range(0, 216).Select(row => $"child {row % 54}").ToArray();
        var report = Run(Splits.GroupKFold(10, children, shuffle));

        Assert.All(children.Zip(report.FoldAssignments).GroupBy(row => row.First),
            child => Assert.Single(child.Select(row => row.Second).Distinct()));

        // Each row is held out once, and 54 = 10 × 5 + 4, so four folds have six children and the others have five.
        Assert.Equal([20, 20, 20, 20, 20, 20, 24, 24, 24, 24], FoldSizes(report).Order());
        Assert.All(report.Predictions, prediction => Assert.True(double.IsFinite(prediction)));

        // The same rows without the groups show that the check above can fail.
        var ungrouped = Run(Splits.KFold(10), children.Length);
        Assert.Contains(children.Zip(ungrouped.FoldAssignments).GroupBy(row => row.First),
            child => child.Select(row => row.Second).Distinct().Count() > 1);
    }

    [Fact]
    public void TheLargestGroupsAreGivenOutFirstToTheSmallestFold()
    {
        // The groups appear from the smallest to the largest: f 1, e 2, d 3, c 3, b 4 and a 5 rows.
        var groups = "feeddcccbdaaabbbaa".Select(label => $"{label}").ToArray();
        Assert.Equal([1, 2, 3, 3, 4, 5], groups.GroupBy(label => label).Select(group => group.Count()));

        // By hand: a to fold 0 (5 rows), b to 1 (4), d to 2 (3), c to 2 (6), e to 1 (6) and f to 0 (6).
        var folds = Run(Splits.GroupKFold(3, groups, shuffle: false)).FoldAssignments;
        Assert.Equal(groups.Select(label => label switch { "a" or "f" => 0, "b" or "e" => 1, _ => 2 }), folds);
    }

    [Fact]
    public void ShuffledGroupsOfOneSizeAreDealtInTheirShuffledOrder()
    {
        var groups = Enumerable.Range(0, 14).Select(row => row / 2).ToArray();
        var folds = Run(Splits.GroupKFold(3, groups), seed: 42).FoldAssignments;

        // Each group goes to the fold with the fewest rows, so seven equal groups go round the folds in turn.
        var order = Enumerable.Range(0, 7).ToArray();
        PhiloxStreams.Create(42, RandomStreamOperation.LearningSplit).Shuffle<int>(order.AsSpan());
        Assert.NotEqual(order.Order(), order);
        Assert.Equal([0, 1, 2, 0, 1, 2, 0], order.Select(group => folds[2 * group]));
        Assert.Equal([0, 1, 2, 0, 1, 2, 0], order.Select(group => folds[2 * group + 1]));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ARareClassIsSpreadEvenly(bool shuffle)
    {
        // Ten of the 100 rows are positive, and they come first.
        var positive = Enumerable.Range(0, 100).Select(row => row < 10 ? 1.0 : 0).ToArray();
        var report = Run(Splits.StratifiedKFold(5, positive, shuffle));
        for (var fold = 0; fold < 5; fold++)
        {
            Assert.Equal(20, report.FoldAssignments.Count(assigned => assigned == fold));
            Assert.Equal(2, positive.Where((value, row) => value == 1 && report.FoldAssignments[row] == fold).Count());
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheCountsOfEachClassAndTheFoldSizesDifferByAtMostOne(bool shuffle)
    {
        // Classes of 7, 9 and 10 rows. Starting each class at fold 0 would give folds of 8, 7, 6 and 5 rows.
        var classes = Enumerable.Range(0, 26).Select(row => row < 7 ? "a" : row < 16 ? "b" : "c").ToArray();
        var report = Run(Splits.StratifiedKFold(4, classes, shuffle));
        foreach (var label in classes.Distinct())
        {
            var counts = new int[4];
            foreach (var row in Enumerable.Range(0, 26).Where(row => classes[row] == label))
            {
                counts[report.FoldAssignments[row]]++;
            }

            Assert.InRange(counts.Max() - counts.Min(), 0, 1);
        }

        Assert.Equal([6, 6, 7, 7], FoldSizes(report).Order());
    }

    [Fact]
    public void EachClassIsShuffledInTurnAndThenDealt()
    {
        string[] classes = ["b", "a", "a", "b", "a", "b", "a"];
        int[] first = [0, 3, 5]; // Class b appears first.
        int[] second = [1, 2, 4, 6];

        // Unshuffled, the order of the rows is 0 3 5 1 2 4 6 and the folds go 0 1 0 1 0 1 0.
        Assert.Equal([0, 1, 0, 1, 1, 0, 0], Run(Splits.StratifiedKFold(2, classes, shuffle: false)).FoldAssignments);

        var folds = Run(Splits.StratifiedKFold(2, classes), seed: 3).FoldAssignments;
        var random = PhiloxStreams.Create(3, RandomStreamOperation.LearningSplit);
        random.Shuffle<int>(first.AsSpan());
        random.Shuffle<int>(second.AsSpan());
        Assert.Equal([0, 1, 0, 1, 0, 1, 0], first.Concat(second).Select(row => folds[row]));
    }

    [Fact]
    public void AHoldoutTrainsOnceOnTheOtherRowsAndScoresOnlyItsOwn()
    {
        var targets = Enumerable.Range(0, 10).Select(row => (double)(row * row)).ToArray();
        var report = Validation.CrossValidate(Regressors.Mean(), Column(10), targets, Splits.Holdout(0.3),
            Metrics.MeanAbsoluteError, new FitOptions { Seed = 7 }, TestContext.Current.CancellationToken);

        var heldOut = Enumerable.Range(0, 10).Where(row => report.FoldAssignments[row] == 0).ToArray();
        Assert.Equal(3, heldOut.Length);
        Assert.Equal(7, report.FoldAssignments.Count(fold => fold == -1));

        var trainingMean = targets.Where((_, row) => !heldOut.Contains(row)).Average();
        Assert.All(Enumerable.Range(0, 10), row =>
            Assert.Equal(heldOut.Contains(row) ? trainingMean : double.NaN, report.Predictions[row], 1e-12));
        var error = heldOut.Average(row => Math.Abs(targets[row] - trainingMean));
        Assert.Equal(error, Assert.Single(report.FoldScores), 1e-12);
        Assert.Equal(report.FoldScores[0], report.PooledScore);
        Assert.Equal(report.FoldScores[0], report.MeanFoldScore);
    }

    [Theory]
    [InlineData(0.2, 10, 2)]
    [InlineData(0.07, 100, 7)] // The product is a little above 7, so rounding up would hold out 8.
    [InlineData(0.25, 10, 3)]
    [InlineData(0.37499999999999994, 4, 1)]
    [InlineData(0.375, 4, 2)]
    [InlineData(0.4999999999999999, 5, 2)] // These two shares have the same rounded product.
    [InlineData(0.49999999999999994, 5, 2)]
    [InlineData(0.5, 5, 3)]
    [InlineData(0.7, 45, 32)] // The product is a little below 31.5.
    [InlineData(5.0 / 6, 9, 8)] // 7.5, but a little less if the share is cut to 15 digits.
    [InlineData(0.01, 3, 1)]
    [InlineData(0.99, 3, 2)]
    [InlineData(0.5, 2, 1)]
    public void AHoldoutRoundsTheShareAndLeavesARowOnEachSide(double share, int rows, int expected)
    {
        Assert.Equal(expected, FoldSizes(Run(Splits.Holdout(share), rows))[0]);

        // A second class has the same size, and each class is rounded on its own.
        var classes = Enumerable.Range(0, 2 * rows).Select(row => row % 2 == 0).ToArray();
        var stratified = Run(Splits.StratifiedHoldout(share, classes)).FoldAssignments;
        Assert.Equal(expected, classes.Where((isEven, row) => isEven && stratified[row] == 0).Count());
        Assert.Equal(expected, classes.Where((isEven, row) => !isEven && stratified[row] == 0).Count());
    }

    [Fact]
    public void AGroupHoldoutGetsAsNearToTheShareAsWholeGroupsAllow()
    {
        // One group has 50 of the 100 rows. Two of the other five are exactly the share.
        var groups = Enumerable.Range(0, 100).Select(row => row < 50 ? 0 : row / 10).ToArray();
        for (var seed = 0UL; seed < 20; seed++)
        {
            var folds = Run(Splits.GroupHoldout(0.2, groups), seed: seed).FoldAssignments;
            Assert.Equal(-1, folds[0]);
            Assert.Equal(20, folds.Count(fold => fold == 0));
            Assert.All(groups.Zip(folds).GroupBy(row => row.First),
                group => Assert.Single(group.Select(row => row.Second).Distinct()));
        }
    }

    [Theory]
    [InlineData(7, 0.1, 3)] // Neither group improves on zero, so take the smaller group.
    [InlineData(7, 0.9, 7)]
    [InlineData(9, 0.9, 9)] // Even when the single row comes first, the other side is an exact match.
    public void AGroupHoldoutChoosesTheCloserOfTwoGroups(int firstSize, double share, int expected)
    {
        var groups = Enumerable.Range(0, 10).Select(row => row < firstSize).ToArray();
        var split = Splits.GroupHoldout(share, groups);
        for (var seed = 0UL; seed < 16; seed++)
        {
            var folds = Run(split, seed: seed).FoldAssignments;
            Assert.Equal(expected, folds.Count(fold => fold == 0));
            Assert.Equal(10 - expected, folds.Count(fold => fold == -1));
        }
    }

    [Fact]
    public void AGroupHoldoutComparesWholeGroupsWithTheUnroundedShare()
    {
        // Four rows are closer to 3.2 than two are. Rounding to three first would make them tie.
        var split = Splits.GroupHoldout(0.4, [1, 1, 2, 2, 3, 3, 4, 4]);
        Assert.Equal(4, Run(split).FoldAssignments.Count(fold => fold == 0));
    }

    [Fact]
    public void ACustomSplitUsesTheGivenFoldsWhateverTheSeed()
    {
        int[] assignments = [1, -1, 0, 1, 2, 0];
        var split = Splits.FromAssignments(assignments);
        assignments[0] = 2;
        Assert.Equal(3, split.Folds);
        Assert.False(split.UsesSeed);
        double[] targets = [1, 2, 4, 8, 16, 32];
        foreach (var seed in new ulong[] { 1, 2 })
        {
            var report = Validation.CrossValidate(Regressors.Mean(), Column(6), targets, split, Metrics.MeanAbsoluteError,
                new FitOptions { Seed = seed }, TestContext.Current.CancellationToken);
            Assert.Equal([1, -1, 0, 1, 2, 0], report.FoldAssignments);

            // The training means are 27/4 without rows 2 and 5, 54/4 without rows 0 and 3, and 47/5 without row 4.
            Assert.Equal([13.5, double.NaN, 6.75, 13.5, 9.4, 6.75], report.Predictions);
            Assert.Equal([(2.75 + 25.25) / 2, (12.5 + 5.5) / 2, 6.6], report.FoldScores.Select(score => Math.Round(score, 12)));

            // The pooled score leaves out row 1.
            Assert.Equal((12.5 + 2.75 + 5.5 + 6.6 + 25.25) / 5, report.PooledScore, 1e-12);
        }
    }

    [Fact]
    public void NullBeforeACancellationTokenStillMeansDefaultFitOptions()
    {
        var report = Validation.CrossValidate(Regressors.Mean(), Column(2), [1, 3], Splits.KFold(2), null,
            TestContext.Current.CancellationToken);
        Assert.Equal(2, report.PooledScore);
    }

    [Fact]
    public void AKFoldSplitHoldsOutEveryRowOnce()
    {
        int[] labels = [1, 2, 1, 2, 1, 2];
        KFoldSplit[] splits =
            [Splits.KFold(2), Splits.GroupKFold(2, labels, shuffle: false), Splits.StratifiedKFold(2, labels)];
        Assert.Equal([true, false, true], splits.Select(split => split.Shuffle));
        Assert.All(splits, split => Assert.DoesNotContain(-1, split.Assign(6, 1)));

        // The other splits can leave out rows, so none of them is a KFoldSplit.
        Assert.All([Splits.Holdout(0.5), Splits.GroupHoldout(0.5, labels), Splits.StratifiedHoldout(0.5, labels),
            Splits.FromAssignments([0, 1])], split => Assert.IsNotType<KFoldSplit>(split));
    }

    public static TheoryData<string> Kinds => [.. AllKinds().Keys];

    [Theory]
    [MemberData(nameof(Kinds))]
    public void TheAssignmentsOfARunRepeatItBitForBit(string kind)
    {
        var first = RunRidge(AllKinds()[kind], workers: 1);
        var again = RunRidge(Splits.FromAssignments(first.FoldAssignments), workers: 1);
        AssertSame(first, again);
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void TheNumberOfWorkersDoesNotChangeAResult(string kind)
    {
        var split = AllKinds()[kind];
        AssertSame(RunRidge(split, workers: 1), RunRidge(split, workers: 4));
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void TheSeedDecidesEveryRandomChoice(string kind)
    {
        // A split made again gives the same folds for the same seed, and other seeds give other folds.
        var assignments = Enumerable.Range(0, 5)
            .Select(seed => string.Join(' ', AllKinds()[kind].Assign(Rows, (ulong)seed))).ToArray();
        Assert.Equal(assignments[3], string.Join(' ', AllKinds()[kind].Assign(Rows, 3)));
        Assert.Equal(AllKinds()[kind].UsesSeed, assignments.Distinct().Count() > 1);
    }

    [Fact]
    public void LabelsAreReadInOnePassWithoutIndexing()
    {
        var labels = new SequentialLabels([1, 2, 1, 2]);
        var split = Splits.GroupKFold(2, labels, shuffle: false);
        Assert.Equal([0, 1, 0, 1], split.Assign(4, 0));
        Assert.Equal(1, labels.Passes);
    }

    [Fact]
    public void OnlyWhichLabelsMatchAffectsTheFolds()
    {
        string[] words = ["low", "high", "low", "medium", "high", "medium", "low", "medium"];
        int[] numbers = [3, 1, 3, 2, 1, 2, 3, 2];
        var ordered = new Series<string>(words, categories: CategorySet.CreateOrdered("none", "low", "medium", "high"));
        AssertSameFolds(Splits.GroupKFold(2, words), Splits.GroupKFold(2, numbers), Splits.GroupKFold(2, ordered));
        AssertSameFolds(Splits.StratifiedKFold(2, words), Splits.StratifiedKFold(2, numbers),
            Splits.StratifiedKFold(2, ordered)); // No row has the category "none".
        AssertSameFolds(Splits.GroupHoldout(0.4, words), Splits.GroupHoldout(0.4, numbers),
            Splits.GroupHoldout(0.4, ordered));

        static void AssertSameFolds(ValidationSplit expected, params ValidationSplit[] others) =>
            Assert.All(others, other => Assert.Equal(expected.Assign(8, 5), other.Assign(8, 5)));
    }

    [Fact]
    public void LabelsFollowTheEqualityRulesOfTheirCategories()
    {
        string[] clinics = ["North", "south", "NORTH", "South", "east", "north"];
        var categories = CategorySet.Create(
            new HashSet<string>(["north", "south", "east"], StringComparer.OrdinalIgnoreCase));
        var folds = Splits.GroupKFold(3, new Series<string>(clinics, categories: categories), shuffle: false).Assign(6, 0);
        Assert.Equal([0, 1, 0, 1, 2, 0], folds);

        var sorted = CategorySet.Create(
            new SortedSet<string>(["north", "south", "east"], StringComparer.OrdinalIgnoreCase));
        Assert.Equal(folds,
            Splits.GroupKFold(3, new Series<string>(clinics, categories: sorted), shuffle: false).Assign(6, 0));

        // Without categories the six spellings are six groups.
        Assert.Equal([0, 1, 2, 3, 4, 5], Splits.GroupKFold(6, clinics, shuffle: false).Assign(6, 0));
    }

    [Fact]
    public void ASplitDoesNotChangeWithTheLabels()
    {
        string[] groups = ["a", "b", "a", "b"];
        var split = Splits.GroupKFold(2, groups, shuffle: false);
        groups[2] = "b";
        Assert.Equal([0, 1, 0, 1], split.Assign(4, 0));

        // Each run gets its own array.
        split.Assign(4, 0)[0] = 9;
        Assert.Equal([0, 1, 0, 1], split.Assign(4, 0));
        var custom = Splits.FromAssignments([0, 1]);
        custom.Assign(2, 0)[0] = 9;
        Assert.Equal([0, 1], custom.Assign(2, 0));
    }

    [Fact]
    public void TooFewGroupsOrRowsOfAClassFailWithTheReason()
    {
        var groups = Enumerable.Range(0, 20).Select(row => row % 10).ToArray();
        var error = Assert.Throws<ArgumentException>("groups", () => Splits.GroupKFold(11, groups));
        Assert.StartsWith("11 folds need at least 11 groups, but the rows have 10.", error.Message, StringComparison.Ordinal);
        _ = Splits.GroupKFold(10, groups);

        var classes = Enumerable.Range(0, 20).Select(row => row < 4 ? "rare\n" : "common").ToArray();
        error = Assert.Throws<ArgumentException>("classes", () => Splits.StratifiedKFold(5, classes));
        Assert.StartsWith(@"5 folds need at least 5 rows of each class, but class 'rare\u000a' has 4.", error.Message,
            StringComparison.Ordinal);
        _ = Splits.StratifiedKFold(4, classes);

        error = Assert.Throws<ArgumentException>("classes", () => Splits.StratifiedHoldout(0.5, ["a", "b", "a"]));
        Assert.Contains("'b' has one", error.Message, StringComparison.Ordinal);
        _ = Assert.Throws<ArgumentException>("groups", () => Splits.GroupHoldout(0.5, [1, 1, 1]));
    }

    [Fact]
    public void AMissingLabelFailsAndNamesItsRow()
    {
        AssertMissing(["a", null!, "b"]);
        AssertMissing([1, double.NaN, 2]);
        AssertMissing([1, NaInt<int>.Na, 2]);

        // A missing value stays missing if the categories list it.
        AssertMissing(new Series<string>(["a", null!, "b"], categories: new CategorySet<string>(["a", "b", null!])));

        static void AssertMissing<T>(IReadOnlyList<T> labels) where T : notnull, IEquatable<T>
        {
            foreach (var create in new Func<ValidationSplit>[]
            {
                () => Splits.GroupKFold(2, labels), () => Splits.StratifiedKFold(2, labels),
                () => Splits.GroupHoldout(0.5, labels), () => Splits.StratifiedHoldout(0.5, labels),
            })
            {
                Assert.StartsWith("The label of row 1 is missing.", Assert.Throws<ArgumentException>(create).Message,
                    StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void InvalidArgumentsFail()
    {
        int[] labels = [1, 2, 1, 2];
        _ = Assert.Throws<ArgumentOutOfRangeException>("folds", () => Splits.GroupKFold(1, labels));
        _ = Assert.Throws<ArgumentOutOfRangeException>("folds", () => Splits.StratifiedKFold(1, labels));
        _ = Assert.Throws<ArgumentNullException>("groups", () => Splits.GroupKFold<int>(2, null!));
        _ = Assert.Throws<ArgumentNullException>("classes", () => Splits.StratifiedHoldout<int>(0.5, null!));
        _ = Assert.Throws<ArgumentException>("groups", () => Splits.GroupKFold(2, Array.Empty<int>()));
        _ = Assert.Throws<ArgumentException>("classes", () => Splits.StratifiedKFold(2, Array.Empty<int>()));
        foreach (var share in new[] { 0, 1, -0.1, double.NaN, double.PositiveInfinity })
        {
            _ = Assert.Throws<ArgumentOutOfRangeException>("share", () => Splits.Holdout(share));
            _ = Assert.Throws<ArgumentOutOfRangeException>("share", () => Splits.GroupHoldout(share, labels));
            _ = Assert.Throws<ArgumentOutOfRangeException>("share", () => Splits.StratifiedHoldout(share, labels));
        }
    }

    [Theory]
    [InlineData("No row is held out.", -1, -1)]
    [InlineData("No row is held out.")]
    [InlineData("Row 1 has fold -2.", 0, -2, 1)]
    [InlineData("Row 2 has fold 2147483647, but 3 rows", 0, 1, int.MaxValue)]
    [InlineData("No row has fold 1, but a row has fold 2.", 0, 2, 0)]
    [InlineData("Fold 0 holds out every row", 0, 0, 0)]
    public void AnUnusableCustomSplitFailsWithTheReason(string message, params int[] assignments)
    {
        var error = Assert.Throws<ArgumentException>(nameof(assignments), () => Splits.FromAssignments(assignments));
        Assert.StartsWith(message, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ASplitForOtherRowsFails()
    {
        var error = Assert.Throws<ArgumentException>("split", () => Run(Splits.GroupKFold(2, [1, 2, 3]), rows: 4));
        Assert.StartsWith("The split is for 3 rows, but the data have 4.", error.Message, StringComparison.Ordinal);
        _ = Assert.Throws<ArgumentException>("split", () => Run(Splits.FromAssignments([0, 1]), rows: 3));
        _ = Assert.Throws<ArgumentException>("split", () => Run(Splits.Holdout(0.5), rows: 1));
    }

    private sealed class SequentialLabels(int[] labels) : IReadOnlyList<int>
    {
        public int Count => labels.Length;

        public int this[int index] => throw new NotSupportedException();

        internal int Passes { get; private set; }

        public IEnumerator<int> GetEnumerator()
        {
            Passes++;
            return ((IEnumerable<int>)labels).GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private const int Rows = 40;

    // One split of each kind for the same 40 rows, with groups of unequal size.
    private static Dictionary<string, ValidationSplit> AllKinds()
    {
        var groups = Enumerable.Range(0, Rows).Select(row => row * row % 11).ToArray();
        var classes = Enumerable.Range(0, Rows).Select(row => row % 7 == 0).ToArray();
        return new()
        {
            ["K-fold"] = Splits.KFold(5),
            ["group K-fold"] = Splits.GroupKFold(4, groups),
            ["stratified K-fold"] = Splits.StratifiedKFold(5, classes),
            ["holdout"] = Splits.Holdout(0.25),
            ["group holdout"] = Splits.GroupHoldout(0.25, groups),
            ["stratified holdout"] = Splits.StratifiedHoldout(0.25, classes),
            ["custom"] = Splits.FromAssignments([.. Enumerable.Range(0, Rows).Select(row => row % 4 - 1)]),
        };
    }

    private static CrossValidationResult RunRidge(ValidationSplit split, int workers)
    {
        var plan = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(0.7));
        var values = Enumerable.Range(0, 2 * Rows).Select(i => Math.Sin(1.7 * i)).ToArray();
        var targets = Enumerable.Range(0, Rows).Select(row => values[2 * row] - Math.Cos(row)).ToArray();
        return Validation.CrossValidate(plan, Tensor.Create(values, [Rows, 2]), targets, split,
            new FitOptions { Seed = 42, MaxDegreeOfParallelism = workers }, TestContext.Current.CancellationToken);
    }

    private static void AssertSame(CrossValidationResult expected, CrossValidationResult actual)
    {
        Assert.Equal(expected.FoldAssignments, actual.FoldAssignments);
        Assert.Equal(expected.Predictions.Select(BitConverter.DoubleToInt64Bits),
            actual.Predictions.Select(BitConverter.DoubleToInt64Bits));
        Assert.Equal(expected.FoldScores, actual.FoldScores);
        Assert.Equal(expected.PooledScore, actual.PooledScore);
        Assert.True(double.IsFinite(expected.PooledScore));
    }

    private static CrossValidationResult Run(ValidationSplit split, int? rows = null, ulong seed = 42)
    {
        var count = rows ?? split.RowCount!.Value;
        return Validation.CrossValidate(Regressors.Mean(), Column(count),
            [.. Enumerable.Range(0, count).Select(row => (double)row)], split, new FitOptions { Seed = seed },
            TestContext.Current.CancellationToken);
    }

    private static int[] FoldSizes(CrossValidationResult report) =>
        [.. report.FoldScores.Select((_, fold) => report.FoldAssignments.Count(assigned => assigned == fold))];

    private static Tensor<double> Column(int rows) =>
        Tensor.Create([.. Enumerable.Range(0, rows).Select(row => (double)row)], [rows, 1]);
}
