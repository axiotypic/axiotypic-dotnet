// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning;

/// <summary>Numbers of groups and rows in one fold, before any weights are applied.</summary>
/// <remarks>Classes are numbered from zero in order of first appearance among the rows of this split.
/// A class absent from one side has count zero there. A group counts once even when it contains several classes.</remarks>
public sealed class StratifiedGroupCounts
{
    private readonly Dictionary<int, int> _test = new(SeededEqualityComparer<int>.Instance);
    private readonly int _groups;
    private readonly int _rows;

    internal StratifiedGroupCounts(int groups, int rows, int[] sizes)
    {
        _groups = groups;
        _rows = rows;
        TrainingClassCounts = new ClassCounts(sizes, _test, training: true);
        TestClassCounts = new ClassCounts(sizes, _test, training: false);
    }

    /// <summary>Gets the number of groups used for training.</summary>
    public int TrainingGroups => _groups - TestGroups;

    /// <summary>Gets the number of groups held out.</summary>
    public int TestGroups { get; private set; }

    /// <summary>Gets the number of rows used for training.</summary>
    public int TrainingRows => _rows - TestRows;

    /// <summary>Gets the number of rows held out.</summary>
    public int TestRows { get; private set; }

    /// <summary>Gets the number of training rows in each class.</summary>
    public IReadOnlyList<int> TrainingClassCounts { get; }

    /// <summary>Gets the number of held-out rows in each class.</summary>
    public IReadOnlyList<int> TestClassCounts { get; }

    internal int HeldOut(int code) => _test.GetValueOrDefault(code);

    internal void AddGroup(Dictionary<int, int> counts)
    {
        TestGroups++;
        foreach (var (code, count) in counts)
        {
            _test[code] = HeldOut(code) + count;
            TestRows += count;
        }
    }

    // Store only the nonzero test counts. A dense table of folds by classes can dwarf the input.
    private sealed class ClassCounts(int[] sizes, Dictionary<int, int> test, bool training) : IReadOnlyList<int>
    {
        public int Count => sizes.Length;

        public int this[int index]
        {
            get
            {
                ArgumentOutOfRangeException.ThrowIfNegative(index);
                ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
                var heldOut = test.GetValueOrDefault(index);
                return training ? sizes[index] - heldOut : heldOut;
            }
        }

        public IEnumerator<int> GetEnumerator()
        {
            for (var i = 0; i < Count; i++)
            {
                yield return this[i];
            }
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
