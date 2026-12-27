// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Modeling;

/// <summary>The choices for one run of a plan that differ between studies. A request never changes.</summary>
public sealed class RunRequest
{
    private RunRequest(ulong seed, BinomialGrid? expectedGrid, ParentRun? parent) => (Seed, ExpectedGrid, Parent) = (seed, expectedGrid, parent);

    /// <summary>Gets the seed for every method that draws random numbers.</summary>
    public ulong Seed { get; }

    /// <summary>Gets the rows that the study planned to have, or null if the request gives none.</summary>
    public BinomialGrid? ExpectedGrid { get; }

    /// <summary>Gets the earlier run that the study replicates, or null for a first analysis.</summary>
    public ParentRun? Parent { get; }

    /// <summary>Requests a first analysis of a study, which refers to no earlier run.</summary>
    /// <param name="seed">The seed for the methods. Choose it before you look at the outcomes.</param>
    public static RunRequest Original(ulong seed) => new(seed, null, null);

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
        var randomized = original.Plan.Methods.Where((_, i) => original.Outcomes[i].Streams is not null).ToArray();
        return new RunRequest(seed, null, new ParentRun(original.Plan, original.StudyId, original.Revision, original.Request.Seed,
            original.RowFingerprint, original.ObservedCellFingerprint, randomized, evidence, null));
    }

    /// <summary>Makes the request that a file describes.</summary>
    internal static RunRequest Create(ulong seed, ParentRun? parent) => new(seed, null, parent);

    /// <summary>Copies the request with the rows that the study planned to have.</summary>
    /// <param name="grid">The grid from the protocol of this study.</param>
    public RunRequest WithExpectedGrid(BinomialGrid grid)
    {
        ArgumentNullException.ThrowIfNull(grid);
        return new RunRequest(Seed, grid, Parent);
    }

    /// <summary>Copies the request and says why the new study has another plan than the run that it replicates.</summary>
    /// <remarks>
    /// Without this, a changed plan stops the study from being bound. With it, every method can run, and the check gives the
    /// issue <see cref="RunIssueCode.PlanChanged"/>, because the two studies no longer answer one unchanged question.
    /// </remarks>
    /// <param name="kind">When the plan was changed.</param>
    /// <param name="reason">Why it was changed.</param>
    /// <exception cref="ArgumentException">The reason is blank or is not valid text.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The kind is unknown.</exception>
    /// <exception cref="InvalidOperationException">The request does not come from <see cref="Replicate"/>.</exception>
    public RunRequest WithPlanChange(PlanChangeKind kind, string reason)
    {
        PlanText.Require(reason, nameof(reason));
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "The kind of change is unknown.");
        }

        return Parent is { } parent ? new RunRequest(Seed, ExpectedGrid, parent.With(new PlanChange(kind, reason)))
            : throw new InvalidOperationException("Only a replication has an earlier plan. Start with RunRequest.Replicate.");
    }
}
