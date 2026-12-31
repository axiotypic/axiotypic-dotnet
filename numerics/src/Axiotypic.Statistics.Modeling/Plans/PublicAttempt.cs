// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>What a <see cref="PublicReport"/> says about one attempt in the history of its study. It never changes.</summary>
/// <remarks>It has no fingerprint and no estimate. Only the attempt that the report is about has its answers there.</remarks>
public sealed class PublicAttempt
{
    internal PublicAttempt(int number, PublicAttempt? earlier, AnalysisPlan plan, ulong seed, RunStatus status, AnalysisKind? kind, string? reason,
        string? replicatedStudyId, RunIssueCode? reuse)
    {
        Number = number;
        Earlier = earlier;
        Plan = plan;
        Seed = seed;
        Status = status;
        Kind = kind;
        Reason = reason;
        ReplicatedStudyId = replicatedStudyId;
        ReuseIssue = reuse;
        PlanDifferences = earlier is null ? [] : PlanDifference.Find(earlier.Plan, plan);
    }

    /// <summary>Gets the place in <see cref="PublicReport.Attempts"/>, from 1 for the first run.</summary>
    public int Number { get; }

    /// <summary>Gets the attempt that this one follows, or null for the first run.</summary>
    public PublicAttempt? Earlier { get; }

    /// <summary>Gets the plan of the attempt.</summary>
    public AnalysisPlan Plan { get; }

    /// <summary>Gets what changed in the plan since <see cref="Earlier"/>. It is empty for the first run.</summary>
    public IReadOnlyList<PlanDifference> PlanDifferences { get; }

    /// <summary>Gets the seed. Two attempts with the same seed can draw the same random numbers.</summary>
    public ulong Seed { get; }

    /// <summary>Gets how many of its methods succeeded.</summary>
    public RunStatus Status { get; }

    /// <summary>Gets whether the attempt was planned before anyone saw an outcome of the study, or null for the first run.</summary>
    /// <remarks>
    /// This is what the record says. For the attempt that the report is about, it is <see cref="Disclosure.Kind"/>. A record does
    /// not say it for a first run, so only a report about that run can.
    /// </remarks>
    public AnalysisKind? Kind { get; }

    /// <summary>Gets why there was another attempt, or null for the first run or if the report leaves that out.</summary>
    public string? Reason { get; }

    /// <summary>Gets the name of the independent study that the first run replicates. It is null if there is none, and for each later attempt.</summary>
    public string? ReplicatedStudyId { get; }

    /// <summary>Gets the issue that the first run can have the data of the study that it replicates, or null if its record has none.</summary>
    /// <remarks>It is <see cref="RunIssueCode.SuspectedReuse"/> or <see cref="RunIssueCode.ReuseNotChecked"/>. Without it, the two studies
    /// can still depend on each other.</remarks>
    public RunIssueCode? ReuseIssue { get; }

    /// <summary>Finds the issue that says that a study can have the data of the one that it replicates.</summary>
    internal static RunIssueCode? FindReuse(IReadOnlyList<RunIssue> notes) =>
        notes.FirstOrDefault(note => note.Code is RunIssueCode.SuspectedReuse or RunIssueCode.ReuseNotChecked)?.Code;
}
