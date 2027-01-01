// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Content;

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>The first run of a study and every later analysis of the same rows, with a checked link between them. It never changes.</summary>
/// <remarks>
/// <para>
/// Each analysis after the first comes from <see cref="RunRequest.Reanalyze"/>, which names the record before it. The history
/// checks each of these links, so it finds a record that is missing or that someone changed after the next one was made.
/// </para>
/// <para>
/// It cannot find an attempt that nobody gave it and that no other record names. Give it every record, also those of attempts
/// that failed.
/// </para>
/// </remarks>
public sealed class StudyHistory : IContentSource
{
    private StudyHistory(StudyAttempt[] attempts) => Attempts = ImmutableCollectionsMarshal.AsImmutableArray(attempts);

    /// <summary>Gets the first run, which every other one follows directly or through others.</summary>
    /// <remarks>A later attempt never replaces it.</remarks>
    public StudyAttempt Primary => Attempts[0];

    /// <summary>Gets every attempt. The first run is first, and each other one comes after the attempt that it follows.</summary>
    /// <remarks>If more than one order does that, the attempts keep the order in which the caller gave them.</remarks>
    public IReadOnlyList<StudyAttempt> Attempts { get; }

    /// <summary>Checks that the records are attempts at one study, and puts them in order.</summary>
    /// <param name="records">The record of the first run and those of every later analysis, in any order.</param>
    /// <exception cref="ArgumentException">There is no record, or two of them are the same. Or one is a replay. Or the
    /// records do not lead back to one first run, because one is missing, was changed or is of another study. Or two of them
    /// have other rows.</exception>
    /// <exception cref="NotSupportedException">A record cannot be saved, so it has no fingerprint.</exception>
    public static StudyHistory Create(params RunRecord[] records)
    {
        ArgumentNullException.ThrowIfNull(records);
        if (records.Length == 0)
        {
            throw new ArgumentException("Give the record of the first run.", nameof(records));
        }

        var byFingerprint = new Dictionary<string, RunRecord>(StringComparer.Ordinal);
        var fingerprints = new string[records.Length];
        RunRecord? first = null;
        for (var i = 0; i < records.Length; i++)
        {
            var record = records[i];
            ArgumentNullException.ThrowIfNull(record, nameof(records));
            if (record.Request.IsReplay)
            {
                throw Invalid($"The record of {Describe(record)} is a replay, which is not another attempt. Compare it with ReplayComparison.");
            }

            fingerprints[i] = record.ComputeFingerprint();
            if (!byFingerprint.TryAdd(fingerprints[i], record))
            {
                throw Invalid($"The record of {Describe(record)} is there twice.");
            }

            if (record.Request.Reanalyzed is null)
            {
                first = first is null ? record
                    : throw Invalid($"The records of {Describe(first)} and of {Describe(record)} both name no earlier run of their study. " +
                        "A history has one first run. Start each later analysis with RunRequest.Reanalyze.");
            }
        }

        // The positions of the records that follow each one, in the order of the caller.
        var followers = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        for (var i = 0; i < records.Length; i++)
        {
            var record = records[i];
            if (record.Request.Reanalyzed is not { } link)
            {
                continue;
            }

            if (!byFingerprint.TryGetValue(link.RunFingerprint, out var earlier))
            {
                throw Invalid($"The record of {Describe(record)} follows a run of the plan '{link.Plan.Id}' with the seed {link.Seed}, and no record here is " +
                    "that run. It is missing, or someone changed it.");
            }

            // The hash names the earlier record, and the link repeats some of its facts. A file can have a link that contradicts it.
            if (link.FindMismatch(earlier) is { } mismatch)
            {
                throw Invalid($"The record of {Describe(record)} gives another {mismatch} for the earlier run than the record of that run has.");
            }

            if (!followers.TryGetValue(link.RunFingerprint, out var positions))
            {
                followers.Add(link.RunFingerprint, positions = []);
            }

            positions.Add(i);
        }

        // Every link leads to a record here. A record cannot have a hash that depends on itself, so each chain ends at the first run.
        CheckRows();
        var attempts = new List<StudyAttempt>(records.Length);
        var placed = new Dictionary<string, StudyAttempt>(StringComparer.Ordinal);
        var ready = new PriorityQueue<int, int>();
        Release(Array.IndexOf(records, first));
        while (ready.TryDequeue(out var next, out _))
        {
            var record = records[next];
            var attempt = new StudyAttempt(attempts.Count + 1, record, fingerprints[next],
                record.Request.Reanalyzed is { } link ? placed[link.RunFingerprint] : null);
            attempts.Add(attempt);
            placed.Add(fingerprints[next], attempt);
            followers.GetValueOrDefault(fingerprints[next])?.ForEach(Release);
        }

        return new StudyHistory([.. attempts]);

        // Of the records whose earlier run has its place, the one that the caller gave first comes next.
        void Release(int position) => ready.Enqueue(position, position);

        // A link compares a run with those before it. Two runs that follow the same one can differ without a link that shows it.
        void CheckRows()
        {
            var known = new List<RunRecord>();
            foreach (var record in records)
            {
                if (record.RowCount != first!.RowCount)
                {
                    throw Invalid(FormattableString.Invariant($"The record of {Describe(record)} has {record.RowCount} rows, and that of the first run has {first.RowCount}. ") +
                        "Every attempt needs the same rows.");
                }

                var same = known.Find(other => StudyFingerprint.HasSameColumns(other.Plan, record.Plan));
                if (same is null)
                {
                    known.Add(record);
                }
                else if (same.RowFingerprint != record.RowFingerprint)
                {
                    throw Invalid($"The records of {Describe(same)} and of {Describe(record)} use the same columns and have other rows. " +
                        "Every attempt needs the same rows.");
                }
            }
        }

        static ArgumentException Invalid(string message) => new(PlanText.Escape(message), nameof(records));
        static string Describe(RunRecord record) =>
            FormattableString.Invariant($"the study '{record.StudyId}' with the plan '{record.Plan.Id}' and the seed {record.Request.Seed}");
    }

    /// <summary>Lists what each attempt answered to one question, side by side.</summary>
    /// <remarks>
    /// All the answers come from the same data. The comparison therefore gives no interval or test for the difference between
    /// two of them, which would need the uncertainty that they share.
    /// </remarks>
    /// <param name="estimandId">The name of the estimand in the plan of the first run.</param>
    /// <exception cref="ArgumentException">The plan of the first run has no such estimand.</exception>
    public AttemptComparison Compare(string estimandId)
    {
        ArgumentNullException.ThrowIfNull(estimandId);
        return Primary.Record.Plan.Estimands.FirstOrDefault(estimand => estimand.Id == estimandId) is { } estimand
            ? new AttemptComparison(this, estimand)
            : throw new ArgumentException($"The plan of the first run has no estimand {PlanText.Show(estimandId)}.", nameof(estimandId));
    }

    /// <summary>Shows the attempts in a table, and then why each later one was made and what changed in its plan.</summary>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var first = Primary.Record;
        var content = RichContent.Create(
            new ParagraphBlock(options.Text($"Study '{first.StudyId}', version '{first.Revision}', {first.RowCount} rows. Attempts: {Attempts.Count}.")),
            new CalloutBlock(CalloutKind.Note, "Keep this report private. It can quote numbers from the study."),
            PlanContent.Table(options, Attempts, Attempts.Count,
                new("Attempt", attempt => attempt.Number), new("Follows", attempt => attempt.Earlier?.Number),
                new("Plan", attempt => attempt.Record.Plan.Id), new("Seed", attempt => attempt.Record.Request.Seed),
                new("Kind", attempt => attempt.Record.Request.Reanalyzed is { } link ? link.Kind.ToString() : "First run"),
                new("Status", attempt => attempt.Record.Status)));
        foreach (var attempt in Attempts.Skip(1).Take(options.MaxRows ?? int.MaxValue))
        {
            var changes = attempt.PlanDifferences.Count == 0 ? "The plan is the same."
                : $"What changed in the plan: {PlanBinder.List(attempt.PlanDifferences)}.";
            content = content.Add(new ParagraphBlock(
                options.Text($"Attempt {attempt.Number}. Reason: {attempt.Record.Request.Reanalyzed!.Reason}. {changes}")));
        }

        return content;
    }

    /// <summary>Writes the history in the invariant culture with the default row limit.</summary>
    public override string ToString() => TextContentWriter.Render(this);
}
