// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Runtime.InteropServices;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Learning;

/// <summary>A reusable sequence of explicit row splits or repeated draws from a validation rule.</summary>
/// <remarks>Create one with <see cref="Splits.FromRows"/> or <see cref="Splits.Repeat"/>.</remarks>
public sealed class SplitSequence
{
    private readonly IReadOnlyList<RowSplit>? _fixed;

    internal SplitSequence(ValidationSplit? rule, RowSplit[]? splits, int repetitions)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(repetitions);
        Rule = rule;
        _fixed = splits is null ? null : ImmutableCollectionsMarshal.AsImmutableArray(splits);
        SplitsPerRepetition = rule?.Folds ?? splits!.Length;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(repetitions, Array.MaxLength / SplitsPerRepetition);
        Repetitions = repetitions;
    }

    internal ValidationSplit? Rule { get; }

    /// <summary>Gets the number of draws of the rule.</summary>
    public int Repetitions { get; }

    /// <summary>Gets the number of fits in each repetition.</summary>
    public int SplitsPerRepetition { get; }

    /// <summary>Gets the seed used both to divide rows and to fit each model in a zero-based repetition.</summary>
    /// <remarks>The first repetition uses the original seed. Later ones use separate jobs of the split stream.</remarks>
    public ulong SeedFor(ulong seed, int repetition)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(repetition);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(repetition, Repetitions);
        return repetition == 0 ? seed
            : PhiloxStreams.Create(seed, RandomStreamOperation.LearningSplit, run: 2, job: repetition).NextUInt64();
    }

    /// <summary>Returns the splits for one repetition without fitting, using the seed of the whole run.</summary>
    /// <remarks>Existing rules keep source order. Explicit splits keep the supplied order on each side.</remarks>
    /// <exception cref="ArgumentException">The rule does not suit the row count or the repetition is out of range.</exception>
    public IReadOnlyList<RowSplit> Draw(int rowCount, ulong seed, int repetition = 0) =>
        DrawForSeed(rowCount, SeedFor(seed, repetition), nameof(rowCount));

    internal IReadOnlyList<RowSplit> DrawForSeed(int rowCount, ulong seed, string parameter)
    {
        if (_fixed is not null)
        {
            if (_fixed[0].RowCount != rowCount)
            {
                throw new ArgumentException($"The splits are for {_fixed[0].RowCount} rows, but the data have {rowCount}.",
                    parameter);
            }

            return _fixed;
        }

        ArgumentOutOfRangeException.ThrowIfGreaterThan(rowCount, Array.MaxLength, parameter);
        var assignments = Validation.AssignFolds(Rule!, rowCount, seed, parameter);
        return new AssignedRows(assignments, SplitsPerRepetition);
    }

    // Keeping every complement would take quadratic space when each fold tests just one row.
    internal sealed class AssignedRows(int[] assignments, int folds) : IReadOnlyList<RowSplit>
    {
        private readonly int[] _counts = FoldAssignment.CountHeldOut(assignments, folds);
        internal int TestCount => _counts.Sum();
        internal int[] Assignments => assignments;
        public int Count => _counts.Length;

        public RowSplit this[int index]
        {
            get
            {
                ArgumentOutOfRangeException.ThrowIfNegative(index);
                ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
                return new RowSplit(assignments, index, _counts[index]);
            }
        }

        public IEnumerator<RowSplit> GetEnumerator()
        {
            for (var i = 0; i < Count; i++)
            {
                yield return this[i];
            }
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
