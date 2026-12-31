// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Content;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>What was asked of one study and what each method answered. It holds no rows, and it never changes.</summary>
/// <remarks>
/// Keep a record as private as the data. It has no rows, but its notes can quote numbers from the study. With few rows,
/// someone can also try each possible count until a fingerprint matches. Use <see cref="PublicReport"/> for others to read.
/// </remarks>
public sealed class RunRecord : IContentSource
{
    internal RunRecord(AnalysisPlan plan, string studyId, string revision, RunRequest request, StudyFingerprint fingerprint,
        RunEnvironment environment, RunIssue[] notes, MethodOutcome[] outcomes)
    {
        Plan = plan;
        StudyId = studyId;
        Revision = revision;
        Request = request;
        Fingerprint = fingerprint;
        Environment = environment;
        Notes = ImmutableCollectionsMarshal.AsImmutableArray(notes);
        Outcomes = ImmutableCollectionsMarshal.AsImmutableArray(outcomes);
    }

    /// <summary>Gets the plan.</summary>
    public AnalysisPlan Plan { get; }

    /// <summary>Gets the name of the study.</summary>
    public string StudyId { get; }

    /// <summary>Gets the name of the version of the data.</summary>
    public string Revision { get; }

    /// <summary>Gets the number of rows in the study.</summary>
    public int RowCount => Fingerprint.RowCount;

    /// <summary>Gets the request, with the seed, any expected grid and any earlier run.</summary>
    public RunRequest Request { get; }

    /// <summary>Gets a hash of the rows in their order, with their keys.</summary>
    /// <remarks>
    /// It covers the columns used by the plan and preserves the precision of integer and decimal
    /// inputs even if the design would round them. Use it to check for changes to the rows, keys
    /// or their order. Columns outside the plan can change without affecting this value.
    /// </remarks>
    public string RowFingerprint => Fingerprint.Rows;

    /// <summary>Gets a hash of the group, number, trials and successes of every row, or null if the plan has no grid.</summary>
    /// <remarks>
    /// It leaves out the keys and the order of the rows, so a copy of a study with new keys has the same value. Two
    /// independent studies can also have the same counts by chance. Different values do not show that two studies are
    /// independent. The hash has each number as a double, because the check compares those with the grid.
    /// </remarks>
    public string? ObservedCellFingerprint => Fingerprint.ObservedCells;

    internal StudyFingerprint Fingerprint { get; }

    /// <summary>Hashes everything in the record, to identify it. A later <see cref="RunRequest.Reanalyze"/> refers to it by this.</summary>
    /// <remarks>
    /// <para>
    /// The text is <c>run-v1:</c> and then the SHA-256 hash of the file that <see cref="Save"/> writes, in hexadecimal digits.
    /// Two runs have different fingerprints if anything differs, such as the last digit of an estimate or the version of .NET.
    /// The hash does not show who made a record.
    /// </para>
    /// <para>
    /// A file that another program wrote can have the same content in another layout, such as with more spaces. The fingerprint
    /// of its record is then not the hash of that file. It is the hash of the file that you get if you load the record and save it.
    /// </para>
    /// </remarks>
    /// <exception cref="NotSupportedException">The record cannot be saved.</exception>
    public string ComputeFingerprint() => RunFormat.ComputeFingerprint(this);

    /// <summary>Gets the version of the library and the system of the program that made the record.</summary>
    /// <remarks>
    /// These are the facts about the program that called <see cref="AnalysisRun.Finish()"/>. A record from a file keeps those of
    /// the program that made it. Compare them with <see cref="RunEnvironment.Current"/> before you run the study again.
    /// </remarks>
    public RunEnvironment Environment { get; }

    /// <summary>Gets the issues that did not stop the study from being bound to the plan.</summary>
    /// <remarks>One of these can block a method, or the comparison with an earlier run. See <see cref="RunIssue.Scope"/>.</remarks>
    public IReadOnlyList<RunIssue> Notes { get; }

    /// <summary>Gets one outcome for each method, in the order of the plan.</summary>
    public IReadOnlyList<MethodOutcome> Outcomes { get; }

    /// <summary>Gets how many methods succeeded.</summary>
    public RunStatus Status => FindStatus(Outcomes);

    internal static RunStatus FindStatus(IReadOnlyList<MethodOutcome> outcomes) =>
        outcomes.Count(outcome => outcome.Status == MethodStatus.Succeeded) is var count && count == outcomes.Count
            ? RunStatus.Succeeded : count > 0 ? RunStatus.Partial : RunStatus.Unsuccessful;

    /// <summary>Shows the study, outcomes and notes without the fingerprints. The text can quote numbers from the study.</summary>
    /// <remarks><see cref="ContentOptions.MaxRows"/> limits the estimates and the notes separately.</remarks>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var title = options.Text($"Study '{StudyId}', revision '{Revision}'. {RowCount} rows. Seed: {Request.Seed}. Status: {Status}.");
        var table = PlanContent.Table(options, Rows(), Plan.Methods.Sum(method => (long)method.EstimandIds.Count),
            new("Method", row => row.Outcome.MethodId), new("Estimand", row => row.Id),
            new("Status", row => row.Outcome.Status), new("Estimate", row => row.Effect?.Estimate),
            new("Lower", row => row.Effect?.Lower), new("Upper", row => row.Effect?.Upper),
            new("Level", row => row.Effect?.Level), new("Reason", row => row.Outcome.Reason));
        var content = RichContent.Create(new ParagraphBlock(title));
        if (Request.Reanalyzed is { } earlier)
        {
            var differences = PlanDifference.Find(earlier.Plan, Plan);
            content = content.Add(
                new ParagraphBlock(options.Text($"This run analyzes the study again. The earlier run had the plan '{earlier.Plan.Id}' and the seed {earlier.Seed}.")),
                new ParagraphBlock(earlier.Kind == AnalysisKind.Planned
                    ? "The authors say that they planned this analysis before anyone saw an outcome." : "This analysis is exploratory."),
                new ParagraphBlock(options.Text($"Reason: {earlier.Reason}")),
                new ParagraphBlock(differences.Count == 0 ? "Both runs have the same plan." : $"What changed in the plan: {PlanBinder.List(differences)}."));
        }

        return content.Add(new CalloutBlock(CalloutKind.Note, "Keep this report private. It can quote numbers from the study."), table)
            .WithIssues(options, Notes);

        // Both lists follow the plan, even for a method that never ran and has no effects.
        IEnumerable<(MethodOutcome Outcome, string Id, ReportedEffect? Effect)> Rows()
        {
            for (var i = 0; i < Outcomes.Count; i++)
            {
                var outcome = Outcomes[i];
                var ids = Plan.Methods[i].EstimandIds;
                for (var j = 0; j < ids.Count; j++)
                {
                    yield return (outcome, ids[j], outcome.Status == MethodStatus.Succeeded ? outcome.Effects[j] : null);
                }
            }
        }
    }

    /// <summary>Writes the report in the invariant culture. It can quote numbers from the study.</summary>
    public override string ToString() => TextContentWriter.Render(this);

    /// <summary>Gets whether a method gave its estimates.</summary>
    /// <param name="methodId">The name of the method in the plan.</param>
    /// <exception cref="ArgumentException">The plan has no such method.</exception>
    public bool MethodSucceeded(string methodId) => Find(methodId).Status == MethodStatus.Succeeded;

    /// <summary>Gets the estimate of one method for one estimand.</summary>
    /// <param name="methodId">The name of the method in the plan.</param>
    /// <param name="estimandId">The name of the estimand in the plan.</param>
    /// <exception cref="ArgumentException">The plan has no such method, or does not ask it for this estimand.</exception>
    /// <exception cref="InvalidOperationException">The method did not succeed, so it has no estimate.</exception>
    public ReportedEffect Effect(string methodId, string estimandId)
    {
        ArgumentNullException.ThrowIfNull(estimandId);
        var outcome = Find(methodId);
        if (!Plan.FindMethod(methodId)!.EstimandIds.Contains(estimandId, StringComparer.Ordinal))
        {
            throw new ArgumentException($"The plan does not ask {PlanText.Show(methodId)} for the estimand {PlanText.Show(estimandId)}.", nameof(estimandId));
        }

        return outcome.Effects.FirstOrDefault(effect => effect.EstimandId == estimandId)
            ?? throw new InvalidOperationException($"The method {PlanText.Show(methodId)} has no estimates. Its status is {outcome.Status}.");
    }

    /// <summary>Writes the record with a checksum, and leaves the stream open.</summary>
    /// <remarks>
    /// The same record always gives the same bytes. The file says that it keeps
    /// <see cref="SavedTrainingData.Derived"/> values, because the fingerprints come from the rows.
    /// </remarks>
    /// <param name="destination">Receives nothing if the record cannot be saved.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="NotSupportedException">The file exceeds a limit.</exception>
    public void Save(Stream destination, SavedFileLimits? limits = null) =>
        RunFormat.Save(destination, this, limits ?? SavedFileLimits.Default);

    /// <summary>Reads one record to the end of a stream, checks all of it, and leaves the stream open.</summary>
    /// <remarks>
    /// The checksum finds a change by accident. It does not show who wrote the file. Loading a record runs no code from the
    /// file and opens no other file.
    /// </remarks>
    /// <param name="source">The stream, at the start of the file. It does not need to seek.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="FormatException">The file is damaged, has an unknown format, version or field, does not describe a valid
    /// record, or exceeds a limit.</exception>
    public static RunRecord Load(Stream source, SavedFileLimits? limits = null) =>
        RunFormat.Load(source, limits ?? SavedFileLimits.Default);

    private MethodOutcome Find(string methodId)
    {
        ArgumentNullException.ThrowIfNull(methodId);
        return Outcomes.FirstOrDefault(outcome => outcome.MethodId == methodId)
            ?? throw new ArgumentException($"The plan has no method {PlanText.Show(methodId)}.", nameof(methodId));
    }
}
