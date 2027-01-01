// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>One run in a <see cref="StudyHistory"/>. It never changes.</summary>
public sealed class StudyAttempt
{
    internal StudyAttempt(int number, RunRecord record, string runFingerprint, StudyAttempt? earlier)
    {
        Number = number;
        Record = record;
        RunFingerprint = runFingerprint;
        Earlier = earlier;
        PlanDifferences = earlier is null ? [] : PlanDifference.Find(earlier.Record.Plan, record.Plan);
    }

    /// <summary>Gets the place in <see cref="StudyHistory.Attempts"/>, from 1 for the first run.</summary>
    /// <remarks>It depends on the records in the history. <see cref="RunFingerprint"/> always names the same record.</remarks>
    public int Number { get; }

    /// <summary>Gets the record. Its <see cref="RunRequest.Reanalyzed"/> says why there was another attempt, and whether it was planned.</summary>
    public RunRecord Record { get; }

    /// <summary>Gets the <see cref="RunRecord.ComputeFingerprint"/> of the record.</summary>
    public string RunFingerprint { get; }

    /// <summary>Gets the attempt that this one follows, or null for the first run.</summary>
    public StudyAttempt? Earlier { get; }

    /// <summary>Gets what changed in the plan since <see cref="Earlier"/>. It is empty for the first run.</summary>
    public IReadOnlyList<PlanDifference> PlanDifferences { get; }
}
