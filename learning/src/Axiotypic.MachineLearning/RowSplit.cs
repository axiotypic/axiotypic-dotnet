// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.MachineLearning;

/// <summary>The source rows used for one fit and one test. Other rows take no part in either.</summary>
public sealed class RowSplit
{
    private readonly RowLabels? _groups;
    private readonly IReadOnlyList<int>? _timeStarts;
    private readonly int _trainingEnd;

    /// <summary>Copies both lists of zero-based indices in the supplied order.</summary>
    /// <param name="rowCount">The number of rows in the source, including any omitted rows.</param>
    /// <param name="trainingRows">The rows to fit on.</param>
    /// <param name="testRows">The rows to predict and score.</param>
    /// <exception cref="ArgumentException">A side is empty, an index is outside the source or a row occurs twice.</exception>
    public RowSplit(int rowCount, IReadOnlyList<int> trainingRows, IReadOnlyList<int> testRows)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(rowCount, 2);
        ArgumentNullException.ThrowIfNull(trainingRows);
        ArgumentNullException.ThrowIfNull(testRows);
        var seen = new HashSet<int>(SeededEqualityComparer<int>.Instance);
        RowCount = rowCount;
        Training = Copy(trainingRows, nameof(trainingRows));
        Test = Copy(testRows, nameof(testRows));
        TrainingGroupCount = Training.Length;
        TestGroupCount = Test.Length;
        // A read-only wrapper exposes its array through ICollection.SyncRoot. The sides must stay disjoint.
        TrainingRows = ImmutableCollectionsMarshal.AsImmutableArray(Training);
        TestRows = ImmutableCollectionsMarshal.AsImmutableArray(Test);

        int[] Copy(IReadOnlyList<int> rows, string parameter)
        {
            if (rows.Count == 0 || rows.Count > rowCount)
            {
                throw new ArgumentException($"Supply between 1 and {rowCount} rows.", parameter);
            }

            int[] copy = [.. rows];
            foreach (var row in copy)
            {
                if (row < 0 || row >= rowCount)
                {
                    throw new ArgumentException($"Row {row} is outside the source of {rowCount} rows.", parameter);
                }

                if (!seen.Add(row))
                {
                    throw new ArgumentException($"Row {row} occurs more than once in this split.", parameter);
                }
            }

            return copy;
        }
    }

    // Forward windows supply disjoint ranges with exclusive ends. The gap and future rows belong to neither.
    internal RowSplit(int rowCount, IReadOnlyList<int> timeStarts, int trainingStart, int trainingEnd,
        int testStart, int testEnd)
    {
        RowCount = rowCount;
        _timeStarts = timeStarts;
        _trainingEnd = trainingEnd;
        TrainingGroupCount = trainingEnd - trainingStart;
        TestGroupCount = testEnd - testStart;
        Training = Enumerable.Range(timeStarts[trainingStart], timeStarts[trainingEnd] - timeStarts[trainingStart]).ToArray();
        Test = Enumerable.Range(timeStarts[testStart], timeStarts[testEnd] - timeStarts[testStart]).ToArray();
        TrainingRows = ImmutableCollectionsMarshal.AsImmutableArray(Training);
        TestRows = ImmutableCollectionsMarshal.AsImmutableArray(Test);
    }

    // Existing rules already guarantee valid, disjoint sides. Only they use the complement for training.
    internal RowSplit(int[] assignments, int fold, int testCount, RowLabels? groups)
    {
        RowCount = assignments.Length;
        Training = new int[RowCount - testCount];
        Test = new int[testCount];
        var training = 0;
        var test = 0;
        for (var row = 0; row < RowCount; row++)
        {
            if (assignments[row] == fold)
            {
                Test[test++] = row;
            }
            else
            {
                Training[training++] = row;
            }
        }

        _groups = groups;
        TestGroupCount = groups is null ? Test.Length
            : Test.Select(row => groups.Codes[row]).Distinct(SeededEqualityComparer<int>.Instance).Count();
        TrainingGroupCount = (groups?.Sizes.Length ?? RowCount) - TestGroupCount;
        TrainingRows = ImmutableCollectionsMarshal.AsImmutableArray(Training);
        TestRows = ImmutableCollectionsMarshal.AsImmutableArray(Test);
    }

    private RowSplit(RowSplit source, int[] training, int groups)
    {
        RowCount = source.RowCount;
        _groups = source._groups;
        _timeStarts = source._timeStarts;
        _trainingEnd = source._trainingEnd;
        TrainingGroupCount = groups;
        TestGroupCount = source.TestGroupCount;
        Training = training;
        Test = source.Test;
        TrainingRows = ImmutableCollectionsMarshal.AsImmutableArray(Training);
        TestRows = source.TestRows;
    }

    internal RowSplit Subset(double fraction, ulong seed, int split)
    {
        var count = (int)Math.Ceiling(fraction * TrainingGroupCount);
        // A product such as 0.14 * 100 can land just above an integer.
        if (fraction <= (count - 1) / (double)TrainingGroupCount)
        {
            count--;
        }

        if (count == TrainingGroupCount)
        {
            return this;
        }

        if (_timeStarts is not null)
        {
            var length = _timeStarts[_trainingEnd] - _timeStarts[_trainingEnd - count];
            return new RowSplit(this, Training[^length..], count);
        }

        // Give each unit a random rank, then filter in the original fit order. The ranks depend on the
        // repetition and split, never on the requested size, any other point or the worker schedule.
        var random = PhiloxStreams.Create(seed, RandomStreamOperation.LearningSplit, run: 3, job: split);
        var ranks = FoldAssignment.Order(TrainingGroupCount, random);
        if (_groups is null)
        {
            var rows = new int[count];
            var next = 0;
            for (var i = 0; i < Training.Length; i++)
            {
                if (ranks[i] < count)
                {
                    rows[next++] = Training[i];
                }
            }

            return new RowSplit(this, rows, count);
        }

        var units = new Dictionary<int, int>(SeededEqualityComparer<int>.Instance);
        var selected = new List<int>();
        foreach (var row in Training)
        {
            var code = _groups.Codes[row];
            if (!units.TryGetValue(code, out var unit))
            {
                unit = units.Count;
                units.Add(code, unit);
            }

            if (ranks[unit] < count)
            {
                selected.Add(row);
            }
        }

        return new RowSplit(this, [.. selected], count);
    }

    internal int[] Training { get; }
    internal int[] Test { get; }

    /// <summary>Gets the source row count, including omitted rows.</summary>
    public int RowCount { get; }

    /// <summary>Gets the training group count. Forward splits count distinct times. Ungrouped splits count rows.</summary>
    public int TrainingGroupCount { get; }

    /// <summary>Gets the test group count. Forward splits count distinct times. Ungrouped splits count rows.</summary>
    public int TestGroupCount { get; }

    /// <summary>Gets the indices used for fitting, in fit order.</summary>
    public IReadOnlyList<int> TrainingRows { get; }

    /// <summary>Gets the indices used for prediction, in test order.</summary>
    public IReadOnlyList<int> TestRows { get; }
}
