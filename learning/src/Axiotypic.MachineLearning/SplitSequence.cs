// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Runtime.InteropServices;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.MachineLearning;

/// <summary>A reusable sequence of explicit row splits or repeated draws from a validation rule.</summary>
/// <remarks>Create one with <see cref="Splits.FromRows"/>, <see cref="Splits.Forward{T}"/> or <see cref="Splits.Repeat"/>.</remarks>
public class SplitSequence
{
    private readonly IReadOnlyList<RowSplit>? _fixed;
    private readonly int _rowCount;

    internal SplitSequence(ValidationSplit rule, int repetitions)
        : this(rule.Folds, repetitions) => Rule = rule;

    internal SplitSequence(RowSplit[] splits, int repetitions)
        : this(ImmutableCollectionsMarshal.AsImmutableArray(splits), splits[0].RowCount, repetitions)
    {
    }

    internal SplitSequence(IReadOnlyList<RowSplit> splits, int rowCount, int repetitions)
        : this(splits.Count, repetitions)
    {
        _fixed = splits;
        _rowCount = rowCount;
    }

    private SplitSequence(int count, int repetitions)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(repetitions);
        SplitsPerRepetition = count;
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
    /// <param name="seed">Seed of the whole run. Reuse it to reproduce the draw.</param>
    /// <param name="repetition">Zero-based index of the draw within the sequence.</param>
    public ulong SeedFor(ulong seed, int repetition)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(repetition);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(repetition, Repetitions);
        return repetition == 0 ? seed
            : PhiloxStreams.Create(seed, RandomStreamOperation.LearningSplit, run: 2, job: repetition).NextUInt64();
    }

    /// <summary>Returns the splits for one repetition without fitting, using the seed of the whole run.</summary>
    /// <remarks>Existing rules keep source order. Explicit splits keep the supplied order on each side.</remarks>
    /// <param name="rowCount">Number of observations in the original data.</param>
    /// <param name="seed">Seed of the whole run. Reuse it to reproduce the draw.</param>
    /// <param name="repetition">Zero-based index of the draw within the sequence.</param>
    /// <exception cref="ArgumentException">The rule does not suit the row count or the repetition is out of range.</exception>
    public IReadOnlyList<RowSplit> Draw(int rowCount, ulong seed, int repetition = 0) =>
        DrawForSeed(rowCount, SeedFor(seed, repetition), nameof(rowCount));

    internal IReadOnlyList<RowSplit> DrawForSeed(int rowCount, ulong seed, string parameter)
    {
        if (_fixed is not null)
        {
            if (_rowCount != rowCount)
            {
                throw new ArgumentException($"The splits are for {_rowCount} rows, but the data have {rowCount}.",
                    parameter);
            }

            return _fixed;
        }

        ArgumentOutOfRangeException.ThrowIfGreaterThan(rowCount, Array.MaxLength, parameter);
        var assignments = Validation.AssignFolds(Rule!, rowCount, seed, parameter);
        return new AssignedRows(assignments, SplitsPerRepetition, Rule!.Groups);
    }

    // Keeping every complement or growing history would take quadratic space for single-row tests.
    internal abstract class GeneratedRows : IReadOnlyList<RowSplit>
    {
        internal abstract long TestCount { get; }
        public abstract int Count { get; }
        public abstract RowSplit this[int index] { get; }

        public IEnumerator<RowSplit> GetEnumerator()
        {
            for (var i = 0; i < Count; i++)
            {
                yield return this[i];
            }
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    internal sealed class AssignedRows(int[] assignments, int folds, RowLabels? groups) : GeneratedRows
    {
        private readonly int[] _counts = FoldAssignment.CountHeldOut(assignments, folds);
        internal override long TestCount => _counts.Sum();
        internal int[] Assignments => assignments;
        public override int Count => _counts.Length;

        public override RowSplit this[int index]
        {
            get
            {
                ArgumentOutOfRangeException.ThrowIfNegative(index);
                ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
                return new RowSplit(assignments, index, _counts[index], groups);
            }
        }
    }
}
