// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>The choices for one run of a plan that differ between studies. A request never changes.</summary>
/// <remarks>
/// Use <see cref="Original"/> for a first analysis, <see cref="Reanalyze"/> to analyze the same data in another way,
/// <see cref="Replicate"/> to ask the question in an independent sample and <see cref="Replay"/> to check the calculation
/// on the same data. A replication can yield different estimates even when both calculations are correct because outcomes
/// vary from sample to sample.
/// </remarks>
public sealed class RunRequest
{
    private RunRequest(ulong seed, BinomialGrid? expectedGrid, ParentRun? parent, ReanalyzedRun? reanalyzed, ReplayedRun? replayed = null) =>
        (Seed, ExpectedGrid, Parent, Reanalyzed, Replayed) = (seed, expectedGrid, parent, reanalyzed, replayed);

    /// <summary>Gets the seed for every method that draws random numbers.</summary>
    public ulong Seed { get; }

    /// <summary>Gets the rows that the study planned to have, or null if the request gives none.</summary>
    public BinomialGrid? ExpectedGrid { get; }

    /// <summary>Gets the earlier run that the study replicates, or null if the request does not come from <see cref="Replicate"/>.</summary>
    public ParentRun? Parent { get; }

    /// <summary>Gets the earlier run of the same study that this analysis follows, or null if the request does not come from
    /// <see cref="Reanalyze"/>.</summary>
    public ReanalyzedRun? Reanalyzed { get; }

    /// <summary>Gets whether the run repeats an earlier one on the same rows. See <see cref="Replay"/>.</summary>
    public bool IsReplay => Replayed is not null;

    /// <summary>Gets what the study must have in common with the run that it repeats, or null for another kind of run.</summary>
    internal ReplayedRun? Replayed { get; }

    /// <summary>Requests a first analysis of a study, which refers to no earlier run.</summary>
    /// <param name="seed">The seed for the methods. Choose it before you look at the outcomes.</param>
    public static RunRequest Original(ulong seed) => new(seed, null, null, null);

    /// <summary>Requests another analysis of the same study, such as one with another prior or one after a failed fit.</summary>
    /// <remarks>
    /// <para>
    /// The study must have the same name, version of the data and rows as the earlier run, with the same keys in the same order.
    /// If not, it cannot be bound. If the earlier run is a reanalysis too, this holds for the columns of every run before it.
    /// The plan can differ in any part. If it does not, use another seed, which shows how much an
    /// estimate depends on the random numbers. Use <see cref="Replay"/> to repeat a run with its plan and its seed.
    /// </para>
    /// <para>
    /// The two runs share all their data, so the new one is no independent evidence. The request identifies the earlier record
    /// and takes no estimate from it. Keep both records, also if a method failed, and give all of them to
    /// <see cref="StudyHistory.Create"/>. If the plan needs a grid, give it again with
    /// <see cref="WithExpectedGrid"/>.
    /// </para>
    /// </remarks>
    /// <param name="earlier">The record of the earlier run. It can be a reanalysis too.</param>
    /// <param name="seed">The seed for the methods.</param>
    /// <param name="kind">Whether you planned this analysis before anyone saw an outcome of the study.</param>
    /// <param name="reason">Why there is another analysis.</param>
    /// <exception cref="ArgumentException">The record is a replay, or the reason is blank or is not valid text.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The kind is unknown.</exception>
    /// <exception cref="NotSupportedException">The earlier record cannot be saved, so it has no fingerprint.</exception>
    public static RunRequest Reanalyze(RunRecord earlier, ulong seed, AnalysisKind kind, string reason)
    {
        ArgumentNullException.ThrowIfNull(earlier);
        if (earlier.Request.IsReplay)
        {
            // A history of the study has the run that was repeated, and not each check of it.
            throw new ArgumentException("The record is a replay. Start from the record of the run that it repeats.", nameof(earlier));
        }

        PlanText.Require(reason, nameof(reason));
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "The kind of analysis is unknown.");
        }

        return new RunRequest(seed, null, null, new ReanalyzedRun(earlier.Plan, earlier.StudyId, earlier.Revision, earlier.Request.Seed,
            earlier.ComputeFingerprint(), earlier.RowFingerprint, kind, reason, ReanalyzedRun.FindOlderRows(earlier)));
    }

    /// <summary>Requests an analysis of a new, independent study that repeats an earlier run.</summary>
    /// <remarks>
    /// The check then also looks for signs that the two studies are not independent. It asks for another name for the study, and
    /// it compares the counts and the random streams with those of the earlier run. It cannot show that two studies are
    /// independent, so say why they are in <paramref name="evidence"/>. The request takes no estimate from the record. Give the
    /// new study its own grid with <see cref="WithExpectedGrid"/>. If the plan of the new study differs from that of the earlier
    /// run, say why with <see cref="WithPlanChange"/>.
    /// </remarks>
    /// <param name="original">The record of the earlier run.</param>
    /// <param name="seed">The seed for the methods. Use another one than the earlier run, and choose it before you look at the
    /// outcomes.</param>
    /// <param name="evidence">Why the two studies are independent, such as how each one found its participants.</param>
    /// <exception cref="ArgumentException">The evidence is blank or is not valid text.</exception>
    public static RunRequest Replicate(RunRecord original, ulong seed, string evidence)
    {
        ArgumentNullException.ThrowIfNull(original);
        PlanText.Require(evidence, nameof(evidence));
        var started = original.Plan.Methods.Where((_, i) => original.Outcomes[i].HasStarted).ToArray();
        return new RunRequest(seed, null, new ParentRun(original.Plan, original.StudyId, original.Revision, original.Request.Seed,
            original.RowFingerprint, original.ObservedCellFingerprint, started, evidence, null), null);
    }

    /// <summary>Requests the same run again, to check that the calculation gives the same numbers.</summary>
    /// <remarks>
    /// The request takes the seed, any grid and any earlier study from the record, so you cannot change them. The study must have
    /// the same plan, name, version of the data and rows, with the same keys in the same order. If not, it cannot be bound. The
    /// request takes no estimate from the record. Compare the two records with <see cref="ReplayComparison.Compare"/>.
    /// </remarks>
    /// <param name="record">The record of the earlier run.</param>
    public static RunRequest Replay(RunRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return record.Request.AsReplay(new ReplayedRun(record.Plan, record.StudyId, record.Revision, record.Fingerprint));
    }

    /// <summary>Whether two requests have the same seed, grid and earlier run. Either of them can be a replay.</summary>
    /// <remarks>A request can come from a file, so this compares the values and not the objects.</remarks>
    internal bool HasSameChoices(RunRequest other)
    {
        return Seed == other.Seed && IsSameGrid(ExpectedGrid, other.ExpectedGrid) && IsSameStudy(Parent, other.Parent) &&
            IsSameAnalysis(Reanalyzed, other.Reanalyzed);

        static bool IsSameGrid(BinomialGrid? first, BinomialGrid? second) => first is null || second is null ? first == second
            : first.TrialsPerCell == second.TrialsPerCell && first.Values.SequenceEqual(second.Values) &&
              first.Groups.SequenceEqual(second.Groups, StringComparer.Ordinal);

        static bool IsSameStudy(ParentRun? first, ParentRun? second) => first is null || second is null ? first == second
            : first.StudyId == second.StudyId && first.Revision == second.Revision && first.Seed == second.Seed &&
              first.RowFingerprint == second.RowFingerprint && first.ObservedCellFingerprint == second.ObservedCellFingerprint &&
              first.Evidence == second.Evidence && first.PlanChange?.Kind == second.PlanChange?.Kind &&
              first.PlanChange?.Reason == second.PlanChange?.Reason &&
              first.StartedMethodIds.SequenceEqual(second.StartedMethodIds, StringComparer.Ordinal) &&
              PlanDifference.Find(first.Plan, second.Plan).Count == 0;

        // The hash covers the whole record of the earlier run, so only what this request adds needs a comparison of its own.
        static bool IsSameAnalysis(ReanalyzedRun? first, ReanalyzedRun? second) => first is null || second is null ? first == second
            : first.RunFingerprint == second.RunFingerprint && first.Kind == second.Kind && first.Reason == second.Reason;
    }

    /// <summary>Copies the request as one that repeats a run.</summary>
    internal RunRequest AsReplay(ReplayedRun replayed) => new(Seed, ExpectedGrid, Parent, Reanalyzed, replayed);

    /// <summary>Makes the request that a file describes.</summary>
    internal static RunRequest Create(ulong seed, ParentRun? parent) => new(seed, null, parent, null);

    /// <summary>Copies a request from a file as one that analyzes a run again.</summary>
    internal RunRequest AsReanalysis(ReanalyzedRun reanalyzed) => new(Seed, ExpectedGrid, null, reanalyzed);

    /// <summary>Copies the request with the rows that the study planned to have.</summary>
    /// <param name="grid">The grid from the protocol of this study.</param>
    /// <exception cref="InvalidOperationException">The request is a replay, which has the grid of its record.</exception>
    public RunRequest WithExpectedGrid(BinomialGrid grid)
    {
        ArgumentNullException.ThrowIfNull(grid);
        return IsReplay ? throw new InvalidOperationException("A replay has the grid of its record, so it takes no other.")
            : new RunRequest(Seed, grid, Parent, Reanalyzed);
    }

    /// <summary>Copies the request and says why the new study has another plan than the run that it replicates.</summary>
    /// <remarks>
    /// Without this, a changed plan stops the study from being bound. With it, the change blocks no method, and the check gives
    /// the issue <see cref="RunIssueCode.PlanChanged"/>, because the two studies no longer answer one unchanged question.
    /// </remarks>
    /// <param name="kind">When the plan was changed.</param>
    /// <param name="reason">Why it was changed.</param>
    /// <exception cref="ArgumentException">The reason is blank or is not valid text.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The kind is unknown.</exception>
    /// <exception cref="InvalidOperationException">The request does not come from <see cref="Replicate"/>, or it is a replay.</exception>
    public RunRequest WithPlanChange(PlanChangeKind kind, string reason)
    {
        PlanText.Require(reason, nameof(reason));
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "The kind of change is unknown.");
        }

        if (IsReplay)
        {
            throw new InvalidOperationException("A replay has the plan of its record, so it takes no change of plan.");
        }

        if (Reanalyzed is not null)
        {
            throw new InvalidOperationException("A reanalysis says why it differs in the reason that RunRequest.Reanalyze takes.");
        }

        return Parent is { } parent ? new RunRequest(Seed, ExpectedGrid, parent.With(new PlanChange(kind, reason)), null)
            : throw new InvalidOperationException("Only a replication has an earlier plan to change. Start with RunRequest.Replicate.");
    }
}
