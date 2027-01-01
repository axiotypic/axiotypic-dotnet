// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>The earlier run of the same study that a new analysis follows, and why there is a new one. It never changes.</summary>
/// <remarks>
/// It identifies one record and has none of the estimates, so keep the earlier record too. Keep both as private as the data, as
/// with any <see cref="RunRecord"/>.
/// </remarks>
public sealed class ReanalyzedRun
{
    /// <param name="plan">The plan of the earlier run.</param>
    /// <param name="studyId">The name of the study.</param>
    /// <param name="revision">The name of the version of its data.</param>
    /// <param name="seed">The seed of the earlier run.</param>
    /// <param name="runFingerprint">The hash of the earlier record.</param>
    /// <param name="rowFingerprint">The hash of the rows under the earlier plan.</param>
    /// <param name="kind">When the new analysis was chosen.</param>
    /// <param name="reason">Why there is a new analysis.</param>
    /// <param name="olderRows">The rows of the runs before the earlier one.</param>
    internal ReanalyzedRun(AnalysisPlan plan, string studyId, string revision, ulong seed, string runFingerprint, string rowFingerprint,
        AnalysisKind kind, string reason, PlanRows[] olderRows)
    {
        Plan = plan;
        StudyId = studyId;
        Revision = revision;
        Seed = seed;
        RunFingerprint = runFingerprint;
        RowFingerprint = rowFingerprint;
        Kind = kind;
        Reason = PlanText.ForRecord(reason);
        OlderRows = olderRows;
    }

    /// <summary>Gets the plan of the earlier run. Compare it with the new one with <see cref="PlanDifference.Find"/>.</summary>
    public AnalysisPlan Plan { get; }

    /// <summary>Gets the name of the study, which both runs analyze.</summary>
    public string StudyId { get; }

    /// <summary>Gets the name of the version of its data, which both runs analyze.</summary>
    public string Revision { get; }

    /// <summary>Gets the seed of the earlier run.</summary>
    public ulong Seed { get; }

    /// <summary>Gets the <see cref="RunRecord.ComputeFingerprint"/> of the earlier record.</summary>
    /// <remarks>If a record has another one, it is a record of another run, or something in it was changed.</remarks>
    public string RunFingerprint { get; }

    /// <summary>Gets the <see cref="RunRecord.RowFingerprint"/> of the earlier run.</summary>
    /// <remarks>It covers the columns of the earlier plan, so it differs from that of the new run if the plans use other columns.</remarks>
    public string RowFingerprint { get; }

    /// <summary>Gets whether the new analysis was planned before anyone saw an outcome of the study.</summary>
    /// <remarks>This is what the person who made the request says. Nothing checks it.</remarks>
    public AnalysisKind Kind { get; }

    /// <summary>Gets why there is a new analysis, in the words of the person who made the request.</summary>
    /// <remarks>Nothing checks this statement. Each control character is an escape, such as \u000A for a line feed.</remarks>
    public string Reason { get; }

    /// <summary>Gets the rows of the runs before the earlier one, from the last to the first, once for each other set of columns.</summary>
    /// <remarks>
    /// <see cref="RowFingerprint"/> covers only the columns of the earlier plan. If that plan left out a column that a run
    /// before it used, a change in that column would not show without these.
    /// </remarks>
    internal IReadOnlyList<PlanRows> OlderRows { get; }

    /// <summary>Gets the rows of every run that the new analysis follows, from the last to the first.</summary>
    internal IEnumerable<PlanRows> AllRows => OlderRows.Prepend(new PlanRows(Plan, RowFingerprint));

    /// <summary>Finds the <see cref="OlderRows"/> of an analysis that follows a record.</summary>
    internal static PlanRows[] FindOlderRows(RunRecord record) => record.Request.Reanalyzed is not { } link ? []
        : [.. link.AllRows.Where(rows => !StudyFingerprint.HasSameColumns(rows.Plan, record.Plan))];

    /// <summary>Finds a fact about the earlier run that differs in its record, or returns null if they agree.</summary>
    internal string? FindMismatch(RunRecord record) =>
        record.StudyId != StudyId ? "study"
        : record.Revision != Revision ? "version of the data"
        : record.Request.Seed != Seed ? "seed"
        : record.RowFingerprint != RowFingerprint ? "fingerprint of the rows"
        : PlanDifference.Find(Plan, record.Plan).Count > 0 ? "plan"
        : !HasOlderRows(FindOlderRows(record)) ? "list of older rows" : null;

    private bool HasOlderRows(PlanRows[] rows) => rows.Length == OlderRows.Count && rows.Zip(OlderRows).All(pair =>
        pair.First.Fingerprint == pair.Second.Fingerprint && PlanDifference.Find(pair.First.Plan, pair.Second.Plan).Count == 0);
}

/// <summary>The fingerprint of the rows of a study in the columns of one plan.</summary>
internal sealed record PlanRows(AnalysisPlan Plan, string Fingerprint);
