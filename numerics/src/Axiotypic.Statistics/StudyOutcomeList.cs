// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;

namespace Axiotypic.Statistics;

/// <summary>What happened to each study of one size.</summary>
/// <remarks>
/// A canceled run can leave millions of studies that never started. Their outcomes need a random stream each, so this list makes
/// one only when someone reads it.
/// </remarks>
/// <param name="size">The size of each study.</param>
/// <param name="seed">The seed of the simulation.</param>
/// <param name="outcomes">The outcomes, with null for each study that never started. Nothing may change them later.</param>
internal sealed class StudyOutcomeList<TResult>(int size, ulong seed, StudyOutcome<TResult>?[] outcomes)
    : IReadOnlyList<StudyOutcome<TResult>>
{
    public int Count => outcomes.Length;

    public StudyOutcome<TResult> this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, outcomes.Length);
            return outcomes[index] ?? new(StudySimulation.Start(size, index, seed).Study, StudyStatus.NotStarted);
        }
    }

    public IEnumerator<StudyOutcome<TResult>> GetEnumerator()
    {
        for (var i = 0; i < outcomes.Length; i++)
        {
            yield return this[i];
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
