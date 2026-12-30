// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning;

/// <summary>Creates reusable plans for dividing rows into those that train a model and those that test it.</summary>
/// <remarks>
/// <para>Choose a split that represents the intended prediction. For unrelated observations, <see cref="KFold"/> holds
/// out each row once. For repeated measurements of the same person, use <c>GroupKFold</c> to test on people absent from
/// training. To predict later observations from earlier ones, use <c>Forward</c>.</para>
/// <para>Stratification aims to keep class proportions similar across folds. A group keeps rows together, while a class
/// tells the splitter which rows to distribute across folds. Use <c>StratifiedGroupKFold</c> when both matter. Group
/// boundaries can prevent exact balance.</para>
/// <para>Use the same <see cref="FitOptions.Seed"/> to repeat a random split on the same input. Group and class labels
/// can be strings, numbers or other values implementing <see cref="IEquatable{T}"/>. A series with declared categories
/// uses the equality rules of its category set and ignores unused categories. The split does not retain the
/// labels.</para>
/// </remarks>
/// <example>
/// For a single test on the last two rows, mark the first three as training only. The zero in each test position is the
/// index of the only fold.
/// <code>
/// using Axiotypic.MachineLearning;
///
/// var holdout = Splits.FromAssignments([-1, -1, -1, 0, 0]);
/// </code>
/// </example>
public static class Splits
{
    /// <summary>Draws the same rule once per repetition. Each draw has its own replayable fit and split seed.</summary>
    /// <remarks>A fixed rule repeats the same row indices. The first draw matches ordinary validation.</remarks>
    /// <param name="split">Rule for assigning training and test rows.</param>
    /// <param name="repetitions">Positive number of times to run the split sequence.</param>
    /// <exception cref="ArgumentOutOfRangeException">The repetition count is not positive or there are too many splits.</exception>
    public static SplitSequence Repeat(ValidationSplit split, int repetitions)
    {
        ArgumentNullException.ThrowIfNull(split);
        return new SplitSequence(split, repetitions);
    }

    /// <summary>Copies a sequence of explicit splits of one source. A row can be tested in several splits.</summary>
    /// <remarks>Each repetition uses the same immutable rows and its own fit seed.</remarks>
    /// <param name="splits">Training and test indices for each split, in the order to evaluate them.</param>
    /// <param name="repetitions">Positive number of times to run the split sequence.</param>
    /// <exception cref="ArgumentException">The list is empty, a split is null, the row counts differ or
    /// the repetition count is invalid.</exception>
    public static SplitSequence FromRows(IReadOnlyList<RowSplit> splits, int repetitions = 1)
    {
        ArgumentNullException.ThrowIfNull(splits);
        RowSplit[] copy = [.. splits];
        if (copy.Length == 0 || Array.Exists(copy, split => split is null || split.RowCount != copy[0].RowCount))
        {
            throw new ArgumentException("Supply at least one split, all with the same source row count.", nameof(splits));
        }

        return new SplitSequence(copy, repetitions);
    }

    /// <summary>Uses earlier time points for training and moves each test forward by a fixed step.</summary>
    /// <remarks>
    /// Sizes count distinct observed times. A comparison of zero keeps rows together. The sequence copies the
    /// time values, so use immutable values. It makes one pass of complete tests and drops any incomplete last test.
    /// A step smaller than the test size tests some rows more than once.
    /// </remarks>
    /// <typeparam name="T">The ordered time value, such as a date or a period number.</typeparam>
    /// <param name="times">One time per source row in nondecreasing order.</param>
    /// <param name="initialTrainingSize">The number of time points in the first fit.</param>
    /// <param name="testSize">The number of time points in each test.</param>
    /// <param name="step">The number of time points between consecutive test starts.</param>
    /// <param name="gap">The number of time points to omit between each fit and its test.</param>
    /// <param name="growing">Whether training starts at the first row each time. If false, keep its initial size.</param>
    /// <exception cref="ArgumentOutOfRangeException">A size or step is not positive, or the gap is negative.</exception>
    /// <exception cref="ArgumentException">A time is missing, nonfinite or out of order, or no complete test fits.</exception>
    public static ForwardSplitSequence<T> Forward<T>(IReadOnlyList<T> times, int initialTrainingSize, int testSize,
        int step, int gap = 0, bool growing = true) where T : notnull, IComparable<T>
    {
        ArgumentNullException.ThrowIfNull(times);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(initialTrainingSize);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(testSize);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(step);
        ArgumentOutOfRangeException.ThrowIfNegative(gap);
        return new ForwardSplitSequence<T>(times, initialTrainingSize, testSize, step, gap, growing);
    }

    /// <summary>
    /// Divides the rows into at least two folds, shuffling with the run seed by default.
    /// The first folds receive any extra rows. Without shuffling each fold is contiguous.
    /// </summary>
    /// <param name="folds">Number of test partitions, at least two and at most the row count.</param>
    /// <param name="shuffle">Whether to shuffle before assigning rows. The default is true.</param>
    public static KFoldSplit KFold(int folds, bool shuffle = true)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(folds, 2);
        return new(folds, shuffle, null, (rows, random) => FoldAssignment.KFold(folds, rows, random));
    }

    /// <summary>Divides the rows into at least two folds and keeps all rows with the same label in one fold.</summary>
    /// <remarks>
    /// The largest groups are given out first, each to the fold that has the fewest rows. Folds can differ in size if the
    /// groups do. Shuffling decides between groups of the same size. Without it, they go in the order in which they first
    /// appear.
    /// </remarks>
    /// <param name="folds">The number of folds.</param>
    /// <param name="groups">The label of the group of each row, such as a person or a clinic.</param>
    /// <param name="shuffle">Whether to shuffle the groups with the run seed.</param>
    /// <exception cref="ArgumentException">There are fewer groups than folds, or a label is missing.</exception>
    /// <exception cref="ArgumentOutOfRangeException">There are fewer than two folds.</exception>
    public static KFoldSplit GroupKFold<T>(int folds, IReadOnlyList<T> groups, bool shuffle = true)
        where T : notnull, IEquatable<T>
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(folds, 2);
        var labels = RowLabels.Create(groups, nameof(groups));
        if (labels.Sizes.Length < folds)
        {
            throw new ArgumentException($"{folds} folds need at least {folds} groups, but the rows have "
                + $"{labels.Sizes.Length}.", nameof(groups));
        }

        return new(folds, shuffle, labels.Codes.Length, (_, random) => FoldAssignment.GroupKFold(folds, labels, random))
        {
            Groups = labels,
        };
    }

    /// <summary>Divides the rows into at least two folds and spreads the rows of each class evenly over them.</summary>
    /// <remarks>
    /// For each class, the numbers of rows in any two folds differ by at most one. So do the sizes of the folds. Without
    /// shuffling, the rows of a class are dealt to the folds in turn.
    /// </remarks>
    /// <param name="folds">The number of folds.</param>
    /// <param name="classes">The label of the class of each row, such as whether an outcome happened.</param>
    /// <param name="shuffle">Whether to shuffle the rows of each class with the run seed.</param>
    /// <exception cref="ArgumentException">A class has fewer rows than there are folds, or a label is missing. The message
    /// contains the label of the class.</exception>
    /// <exception cref="ArgumentOutOfRangeException">There are fewer than two folds.</exception>
    public static KFoldSplit StratifiedKFold<T>(int folds, IReadOnlyList<T> classes, bool shuffle = true)
        where T : notnull, IEquatable<T>
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(folds, 2);
        var labels = RowLabels.Create(classes, nameof(classes));
        if (labels.FindSmallerThan(folds) is { } small)
        {
            throw new ArgumentException($"{folds} folds need at least {folds} rows of each class, but class "
                + $"'{MessageText.Describe(classes[small.Row])}' has {small.Size}.", nameof(classes));
        }

        return new(folds, shuffle, labels.Codes.Length,
            (_, random) => FoldAssignment.StratifiedKFold(folds, labels, random));
    }

    /// <summary>Holds out each group once and tries to spread each class evenly across the folds.</summary>
    /// <remarks>
    /// Supply a group and a class per row. Only their equality matters. The split copies their codes and discards
    /// the labels. A rare class can be absent from a fold. Inspect the counts with <see cref="StratifiedGroupSplit.Draw"/>.
    /// </remarks>
    /// <param name="folds">At least two and at most the number of groups.</param>
    /// <param name="groups">The person, clinic or other group of each row.</param>
    /// <param name="classes">The outcome class of each row.</param>
    /// <param name="shuffle">Whether the run seed breaks ties in the order of groups.</param>
    /// <exception cref="ArgumentException">The counts differ, a label is missing or there are too few groups.</exception>
    /// <exception cref="ArgumentOutOfRangeException">There are fewer than two folds.</exception>
    public static StratifiedGroupSplit StratifiedGroupKFold<TGroup, TClass>(int folds, IReadOnlyList<TGroup> groups,
        IReadOnlyList<TClass> classes, bool shuffle = true)
        where TGroup : notnull, IEquatable<TGroup>
        where TClass : notnull, IEquatable<TClass>
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(folds, 2);
        return new(folds, null, shuffle, RowLabels.Create(groups, nameof(groups)), RowLabels.Create(classes, nameof(classes)));
    }

    /// <summary>Holds out whole groups with about the requested share of each class.</summary>
    /// <remarks>The split copies the group and class codes. Both sides have at least one group.
    /// Use <see cref="StratifiedGroupSplit.Draw"/> to see the actual counts before fitting.</remarks>
    /// <param name="share">The target fraction of each class to hold out, between zero and one.</param>
    /// <param name="groups">The person, clinic or other group of each row.</param>
    /// <param name="classes">The outcome class of each row.</param>
    /// <param name="shuffle">Whether the run seed breaks ties in the order of groups.</param>
    /// <exception cref="ArgumentException">The counts differ, a label is missing or there are fewer than two groups.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The share is outside the open interval (0, 1).</exception>
    public static StratifiedGroupSplit StratifiedGroupHoldout<TGroup, TClass>(double share, IReadOnlyList<TGroup> groups,
        IReadOnlyList<TClass> classes, bool shuffle = true)
        where TGroup : notnull, IEquatable<TGroup>
        where TClass : notnull, IEquatable<TClass>
    {
        CheckShare(share);
        return new(1, share, shuffle, RowLabels.Create(groups, nameof(groups)), RowLabels.Create(classes, nameof(classes)));
    }

    /// <summary>Holds out one share of the rows, chosen at random, and trains once on the rest.</summary>
    /// <remarks>
    /// The number of rows is rounded to the nearest, with halves rounded up. At least one row is held out, and at least one
    /// is left to train on.
    /// </remarks>
    /// <param name="share">The share of the rows to hold out, between 0 and 1.</param>
    /// <exception cref="ArgumentOutOfRangeException">The share is not between 0 and 1.</exception>
    public static ValidationSplit Holdout(double share)
    {
        CheckShare(share);
        return new(1, true, null, (rows, random) => FoldAssignment.Holdout(share, rows, random));
    }

    /// <summary>Holds out whole groups with about one share of the rows, and trains once on the rest.</summary>
    /// <remarks>
    /// Visits the groups in random order and takes each one that brings the row count closer to the requested share,
    /// leaving at least one group for training. If no group fits, it takes one of the smallest. It then swaps the two
    /// sides if the training rows are closer to the requested share.
    /// </remarks>
    /// <param name="share">The share of the rows to hold out, between 0 and 1.</param>
    /// <param name="groups">The label of the group of each row, such as a person or a clinic.</param>
    /// <exception cref="ArgumentException">There are fewer than two groups, or a label is missing.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The share is not between 0 and 1.</exception>
    public static ValidationSplit GroupHoldout<T>(double share, IReadOnlyList<T> groups)
        where T : notnull, IEquatable<T>
    {
        CheckShare(share);
        var labels = RowLabels.Create(groups, nameof(groups));
        if (labels.Sizes.Length < 2)
        {
            throw new ArgumentException("A holdout needs at least two groups, but the rows have one.", nameof(groups));
        }

        return new(1, true, labels.Codes.Length, (_, random) => FoldAssignment.GroupHoldout(share, labels, random),
            rows => GroupHoldout(share, Array.ConvertAll(rows, row => labels.Codes[row])), variableTestCount: true)
        {
            Groups = labels,
        };
    }

    /// <summary>Holds out one share of the rows of each class, chosen at random, and trains once on the rest.</summary>
    /// <remarks>
    /// The number of rows is rounded for each class, to the nearest and with halves rounded up. At least one row of each
    /// class is held out, and at least one is left to train on. With many small classes, the total can therefore differ
    /// from the share.
    /// </remarks>
    /// <param name="share">The share of each class to hold out, between 0 and 1.</param>
    /// <param name="classes">The label of the class of each row, such as whether an outcome happened.</param>
    /// <exception cref="ArgumentException">A class has only one row, or a label is missing. The message contains the label
    /// of the class.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The share is not between 0 and 1.</exception>
    public static ValidationSplit StratifiedHoldout<T>(double share, IReadOnlyList<T> classes)
        where T : notnull, IEquatable<T>
    {
        CheckShare(share);
        ArgumentNullException.ThrowIfNull(classes);
        return StratifiedHoldout(share, classes, sourceRows: null);
    }

    private static ValidationSplit StratifiedHoldout<T>(double share, IReadOnlyList<T> classes, int[]? sourceRows)
        where T : notnull, IEquatable<T>
    {
        var labels = RowLabels.Create(classes, nameof(classes));
        if (labels.FindSmallerThan(2) is { } small)
        {
            // A nested fit has only integer codes. The original labels can identify people, so we do not keep them.
            var which = sourceRows is null
                ? $"class '{MessageText.Describe(classes[small.Row])}'"
                : $"the class of source row {sourceRows[small.Row]}";
            throw new ArgumentException($"A holdout needs at least two rows of each class, but {which} has one.",
                nameof(classes));
        }

        return new(1, true, labels.Codes.Length, (_, random) => FoldAssignment.StratifiedHoldout(share, labels, random),
            rows => StratifiedHoldout(share, Array.ConvertAll(rows, row => labels.Codes[row]), rows));
    }

    /// <summary>
    /// Uses your own folds, such as the <see cref="CrossValidationResult.FoldAssignments"/> of an earlier run.
    /// </summary>
    /// <param name="assignments">
    /// The zero-based number of the fold that holds out each row, or -1 for a row that is only trained on. The numbers are
    /// copied.
    /// </param>
    /// <exception cref="ArgumentException">
    /// There are no rows, a number is below -1, no row has one of the numbers from 0 to the highest, or one fold holds out
    /// every row.
    /// </exception>
    public static ValidationSplit FromAssignments(IReadOnlyList<int> assignments)
    {
        ArgumentNullException.ThrowIfNull(assignments);
        int[] copy = [.. assignments];
        var folds = CountFolds(copy);
        return new(folds, false, copy.Length, (_, _) => [.. copy],
            rows => FromAssignments(Array.ConvertAll(rows, row => copy[row])));
    }

    private static int CountFolds(int[] assignments)
    {
        var folds = 0;
        for (var row = 0; row < assignments.Length; row++)
        {
            var fold = assignments[row];
            if (fold < FoldAssignment.NotHeldOut)
            {
                throw new ArgumentException($"Row {row} has fold {fold}. Number the folds from 0, and use -1 for a row that "
                    + "is only trained on.", nameof(assignments));
            }

            // A number of at least the number of rows leaves a gap below it. This stops before allocating space for it.
            if (fold >= assignments.Length)
            {
                throw new ArgumentException($"Row {row} has fold {fold}, but {assignments.Length} rows cannot fill that many "
                    + "folds.", nameof(assignments));
            }

            folds = Math.Max(folds, fold + 1);
        }

        if (folds == 0)
        {
            throw new ArgumentException("No row is held out.", nameof(assignments));
        }

        var sizes = FoldAssignment.CountHeldOut(assignments, folds);
        var empty = Array.IndexOf(sizes, 0);
        if (empty >= 0)
        {
            throw new ArgumentException($"No row has fold {empty}, but a row has fold {folds - 1}.", nameof(assignments));
        }

        return sizes[0] < assignments.Length
            ? folds : throw new ArgumentException("Fold 0 holds out every row, so none is left to train on.", nameof(assignments));
    }

    private static void CheckShare(double share)
    {
        // The comparison is false for NaN.
        if (!(share is > 0 and < 1))
        {
            throw new ArgumentOutOfRangeException(nameof(share), share, "The share must be between 0 and 1.");
        }
    }
}
