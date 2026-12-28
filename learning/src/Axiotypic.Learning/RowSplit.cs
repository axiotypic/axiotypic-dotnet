// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Numerics;

namespace Axiotypic.Learning;

/// <summary>The source rows used for one fit and one test. Other rows take no part in either.</summary>
public sealed class RowSplit
{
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
    internal RowSplit(int rowCount, int trainingStart, int trainingEnd, int testStart, int testEnd)
    {
        RowCount = rowCount;
        Training = Enumerable.Range(trainingStart, trainingEnd - trainingStart).ToArray();
        Test = Enumerable.Range(testStart, testEnd - testStart).ToArray();
        TrainingRows = ImmutableCollectionsMarshal.AsImmutableArray(Training);
        TestRows = ImmutableCollectionsMarshal.AsImmutableArray(Test);
    }

    // Existing rules already guarantee valid, disjoint sides. Only they use the complement for training.
    internal RowSplit(int[] assignments, int fold, int testCount)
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

        TrainingRows = ImmutableCollectionsMarshal.AsImmutableArray(Training);
        TestRows = ImmutableCollectionsMarshal.AsImmutableArray(Test);
    }

    internal int[] Training { get; }
    internal int[] Test { get; }

    /// <summary>Gets the source row count, including omitted rows.</summary>
    public int RowCount { get; }

    /// <summary>Gets the indices used for fitting, in fit order.</summary>
    public IReadOnlyList<int> TrainingRows { get; }

    /// <summary>Gets the indices used for prediction, in test order.</summary>
    public IReadOnlyList<int> TestRows { get; }
}
