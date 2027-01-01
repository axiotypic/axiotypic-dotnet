// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Runtime.InteropServices;
using Axiotypic.Content;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>What the public can read about one run, taken from its private record. It never changes.</summary>
/// <remarks>
/// <para>
/// The report has the plan, the status of every method and the rounded estimates. It has no fingerprints, and it says what else it
/// leaves out. A <see cref="Disclosure"/> can release more. Making a report publishes nothing. Print it and read all of it, then
/// call <see cref="Save"/>.
/// </para>
/// <para>
/// If the study was analyzed more than once, give the whole <see cref="StudyHistory"/>. The report is then about one attempt and
/// lists all of them, so that a reader cannot take one of several analyses for the only one.
/// </para>
/// <para>
/// A report is not anonymous. The plan has the levels of each category, and a small study can be worked out from its estimates.
/// </para>
/// To check a report against its record, make it again with <c>Create</c> and the <see cref="Disclosure"/> of the report. Both
/// save the same bytes if nothing from the record changed. What the authors say is not in the record, so compare that by eye. A
/// reader without the record cannot tell whether someone changed the report.
/// </remarks>
public sealed class PublicReport : IContentSource
{
    private readonly int[] _withheldDetails;

    internal PublicReport(Disclosure disclosure, AnalysisPlan plan, string studyId, string revision, int rowCount, ulong seed,
        BinomialGrid? expectedGrid, bool isReplay, PublicParentRun? parent, PublicAttempt[] attempts, int attempt, RunEnvironment environment,
        RunIssue[] notes, MethodOutcome[] outcomes, int[] withheldDetails)
    {
        Disclosure = disclosure;
        Plan = plan;
        StudyId = studyId;
        Revision = revision;
        RowCount = rowCount;
        Seed = seed;
        ExpectedGrid = expectedGrid;
        IsReplay = isReplay;
        Parent = parent;
        Attempts = ImmutableCollectionsMarshal.AsImmutableArray(attempts);
        Attempt = attempts.Length == 0 ? null : attempts[attempt - 1];
        Environment = environment;
        Notes = ImmutableCollectionsMarshal.AsImmutableArray(notes);
        Outcomes = ImmutableCollectionsMarshal.AsImmutableArray(outcomes);
        _withheldDetails = withheldDetails;
        Withheld = FindWithheld().ToImmutableArray();
    }

    /// <summary>Gets what the authors say, and what they released.</summary>
    /// <remarks>In a report from a file, this releases only what the file has.</remarks>
    public Disclosure Disclosure { get; }

    /// <summary>Gets the plan, with the question, the model and the settings of each method.</summary>
    public AnalysisPlan Plan { get; }

    /// <summary>Gets the name of the study.</summary>
    public string StudyId { get; }

    /// <summary>Gets the name of the version of the data.</summary>
    public string Revision { get; }

    /// <summary>Gets the number of rows in the study.</summary>
    public int RowCount { get; }

    /// <summary>Gets the seed for every method that draws random numbers.</summary>
    public ulong Seed { get; }

    /// <summary>Gets the rows that the study planned to have. It is null if the plan needs no grid or the report leaves it out.</summary>
    public BinomialGrid? ExpectedGrid { get; }

    /// <summary>Gets whether the run repeats an earlier one on the same rows.</summary>
    public bool IsReplay { get; }

    /// <summary>Gets the earlier run that the study replicates, or null for a first analysis.</summary>
    public PublicParentRun? Parent { get; }

    /// <summary>Gets the attempt that the report is about, or null if the report comes from one record.</summary>
    public PublicAttempt? Attempt { get; }

    /// <summary>Gets every attempt in the history of the study, or none if the report comes from one record.</summary>
    /// <remarks>
    /// All of them analyze the same rows, so a later one is not independent evidence. The authors gave the list. It cannot show that
    /// they left out an attempt that no other one follows.
    /// </remarks>
    public IReadOnlyList<PublicAttempt> Attempts { get; }

    /// <summary>Gets the version of the library and the system of the program that made the record.</summary>
    public RunEnvironment Environment { get; }

    /// <summary>Gets the notes of the record. Each message is a general one, because the words in the record can quote the study.</summary>
    public IReadOnlyList<RunIssue> Notes { get; }

    /// <summary>Gets one outcome for each method, in the order of the plan, with rounded numbers.</summary>
    /// <remarks>
    /// <see cref="MethodOutcome.Reason"/> is null if the report leaves it out, and the details are only those that were released.
    /// See <see cref="Withheld"/>.
    /// </remarks>
    public IReadOnlyList<MethodOutcome> Outcomes { get; }

    /// <summary>Gets how many methods succeeded.</summary>
    public RunStatus Status => RunRecord.FindStatus(Outcomes);

    /// <summary>Gets what the report leaves out, and what its reader cannot check without that.</summary>
    public IReadOnlyList<WithheldItem> Withheld { get; }

    /// <summary>Takes a report from the record of a first run or of a replay. It writes no file.</summary>
    /// <remarks>One record cannot say whether there were later analyses, and the report says so.</remarks>
    /// <param name="record">The private record, which does not change.</param>
    /// <param name="disclosure">What the authors say, and what they release.</param>
    /// <exception cref="ArgumentException">
    /// The disclosure names a method that the plan does not have, or a value that a method with estimates did not give. Or it says
    /// that an analysis was planned although its plan was changed after someone saw an outcome. Or a text that the report needs has
    /// a hash, and the disclosure does not allow one. Or a number is too large to round. Or the record is a later analysis of its
    /// study, which needs the <see cref="StudyHistory"/>.
    /// </exception>
    public static PublicReport Create(RunRecord record, Disclosure disclosure)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(disclosure);
        if (record.Request.Reanalyzed is not null)
        {
            // Without the other attempts, a reader could take one of several analyses for the only one.
            throw new ArgumentException(record.Request.IsReplay
                ? "The record repeats a later analysis of its study. Report the analysis that it repeats, with the StudyHistory of the study."
                : "The record is a later analysis of its study. Give the StudyHistory with every attempt, and the number of this one.", nameof(record));
        }

        return Create(record, null, 0, disclosure);
    }

    /// <summary>Takes a report about one attempt from the history of a study, and lists every attempt. It writes no file.</summary>
    /// <remarks>
    /// The list has the plan, the seed and the status of each attempt. It says what was planned and what was exploratory. It has no
    /// estimates, so make a report about each attempt whose answers you want to share.
    /// </remarks>
    /// <param name="history">The private history, with every attempt at the study.</param>
    /// <param name="number">The <see cref="StudyAttempt.Number"/> of the attempt that the report is about. The first run is 1.</param>
    /// <param name="disclosure">What the authors say about this attempt, and what they release.</param>
    /// <exception cref="ArgumentException">
    /// The disclosure does not fit the record of the attempt, as in the other overload. Or it says that an analysis was planned and
    /// the record says that it was exploratory. Or it releases a reason that the attempt does not have.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">The history has no attempt with this number.</exception>
    public static PublicReport Create(StudyHistory history, int number, Disclosure disclosure)
    {
        ArgumentNullException.ThrowIfNull(history);
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(number, history.Attempts.Count);
        ArgumentNullException.ThrowIfNull(disclosure);
        return Create(history.Attempts[number - 1].Record, history, number, disclosure);
    }

    private static PublicReport Create(RunRecord record, StudyHistory? history, int number, Disclosure disclosure)
    {
        foreach (var (position, reason) in disclosure.AttemptReasons)
        {
            if (position > (history?.Attempts.Count ?? 0))
            {
                throw new ArgumentException(FormattableString.Invariant($"The report has no attempt {position}."), nameof(disclosure));
            }

            // The number depends on the order of the records. Only the text shows what the authors chose to release.
            if (history!.Attempts[position - 1].Record.Request.Reanalyzed?.Reason != reason)
            {
                throw new ArgumentException(FormattableString.Invariant($"Attempt {position} has another reason than the one that the disclosure releases. ") +
                    "Give the records in the same order as before, or release the reason of this attempt.", nameof(disclosure));
            }
        }

        if (disclosure.Reasons.Concat(disclosure.Details.Keys).FirstOrDefault(id => record.Plan.FindMethod(id) is null) is { } unknown)
        {
            throw new ArgumentException($"The plan has no method {PlanText.Show(unknown)}.", nameof(disclosure));
        }

        if (!CanBe(disclosure.Kind, record.Request.Parent?.PlanChange?.Kind))
        {
            throw new ArgumentException("The record says that the plan was changed after someone saw an outcome, so the analysis is exploratory.",
                nameof(disclosure));
        }

        if (disclosure.Kind == AnalysisKind.Planned && record.Request.Reanalyzed?.Kind == AnalysisKind.Exploratory)
        {
            throw new ArgumentException("The record says that this attempt is exploratory, so the authors cannot say that they planned it.", nameof(disclosure));
        }

        PublicParentRun? parent = null;
        if (record.Request.Parent is { } earlier)
        {
            parent = new PublicParentRun(earlier.Plan, CheckText(earlier.StudyId, "The name of the earlier study", disclosure),
                CheckText(earlier.Revision, "The version of the earlier data", disclosure), earlier.Seed, [.. earlier.StartedMethods],
                disclosure.ReleasesEvidence ? CheckText(earlier.Evidence, "The evidence", disclosure) : null, earlier.PlanChange?.Kind,
                disclosure.ReleasesPlanChangeReason && earlier.PlanChange is { } change
                    ? CheckText(change.Reason, "The reason for the change of plan", disclosure) : null);
        }

        var notes = record.Notes.Select(note => new RunIssue(note.Code, PublicReportContent.Describe(note.Code), note.IsBlocking)
        {
            Column = note.Column,
            EstimandId = note.EstimandId,
            MethodId = note.MethodId,
        }).ToArray();
        var outcomes = new MethodOutcome[record.Outcomes.Count];
        var withheld = new int[outcomes.Length];
        for (var i = 0; i < outcomes.Length; i++)
        {
            (outcomes[i], withheld[i]) = Redact(record.Plan.Methods[i], record.Outcomes[i], record.Request.Seed, disclosure);
        }

        return new PublicReport(disclosure, record.Plan, CheckText(record.StudyId, "The name of the study", disclosure),
            CheckText(record.Revision, "The version of the data", disclosure), record.RowCount, record.Request.Seed,
            disclosure.ReleasesGrid ? record.Request.ExpectedGrid : null, record.Request.IsReplay, parent, history is null ? [] : ListAttempts(history, number, disclosure), number,
            record.Environment, notes, outcomes, withheld);
    }

    private static PublicAttempt[] ListAttempts(StudyHistory history, int reported, Disclosure disclosure)
    {
        var attempts = new PublicAttempt[history.Attempts.Count];
        foreach (var attempt in history.Attempts)
        {
            // An attempt comes after the one that it follows, so that one is in the list already.
            var link = attempt.Record.Request.Reanalyzed;
            attempts[attempt.Number - 1] = new PublicAttempt(attempt.Number, attempt.Earlier is { } earlier ? attempts[earlier.Number - 1] : null,
                attempt.Record.Plan, attempt.Record.Request.Seed, attempt.Record.Status,
                link is null ? null : attempt.Number == reported ? disclosure.Kind : link.Kind,
                link is not null && disclosure.AttemptReasons.ContainsKey(attempt.Number)
                    ? CheckText(link.Reason, FormattableString.Invariant($"The reason for attempt {attempt.Number}"), disclosure) : null,
                attempt.Record.Request.Parent is { } parent ? CheckText(parent.StudyId, "The name of the earlier study", disclosure) : null,
                PublicAttempt.FindReuse(attempt.Record.Notes));
        }

        return attempts;
    }

    /// <summary>Shows everything that the file of the report has, and what the report leaves out.</summary>
    /// <remarks><see cref="ContentOptions.MaxRows"/> limits each table. <see cref="ToString"/> has no limit, so use that before you
    /// publish.</remarks>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return PublicReportContent.Create(this, options);
    }

    /// <summary>Writes the whole report as text, in the invariant culture. Nothing in it is left out or rounded again.</summary>
    public override string ToString() => TextContentWriter.Render(this, new ContentOptions { MaxRows = null, MaxDigits = null });

    /// <summary>Writes the report as readable JSON in UTF-8, and leaves the stream open.</summary>
    /// <remarks>The same report gives the same bytes from any language, in any culture and on any system.</remarks>
    /// <param name="destination">Receives nothing if the report cannot be saved.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults. The limits on the manifest, the file,
    /// nesting and columns apply.</param>
    /// <exception cref="NotSupportedException">The file exceeds a limit.</exception>
    public void Save(Stream destination, SavedFileLimits? limits = null) =>
        PublicReportFormat.Save(destination, this, limits ?? SavedFileLimits.Default);

    /// <summary>Reads one report to the end of a stream, checks all of it, and leaves the stream open.</summary>
    /// <remarks>
    /// The file has no checksum. Nothing shows who wrote it, or whether someone changed it. Loading a report runs no code from the
    /// file and opens no other file.
    /// </remarks>
    /// <param name="source">The stream, at the start of the file. It does not need to seek.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="FormatException">The file is damaged, has an unknown format, version or field, does not describe a valid
    /// report, or exceeds a limit.</exception>
    public static PublicReport Load(Stream source, SavedFileLimits? limits = null) =>
        PublicReportFormat.Load(source, limits ?? SavedFileLimits.Default);

    /// <summary>Gets how many values of a method the report leaves out.</summary>
    internal int WithheldDetails(int method) => _withheldDetails[method];

    /// <summary>Whether a text has as many hexadecimal digits in a row as a SHA-256 hash.</summary>
    internal static bool HasHash(string text)
    {
        const int HashDigits = 64;
        var run = 0;
        foreach (var character in text)
        {
            run = char.IsAsciiHexDigit(character) ? run + 1 : 0;
            if (run == HashDigits)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether an analysis can be of this kind if its plan was changed at this time.</summary>
    internal static bool CanBe(AnalysisKind kind, PlanChangeKind? change) =>
        kind != AnalysisKind.Planned || change != PlanChangeKind.ExploratoryAnalysis;

    private static (MethodOutcome Outcome, int Withheld) Redact(MethodSpec method, MethodOutcome outcome, ulong seed, Disclosure disclosure)
    {
        var names = disclosure.Released(method.Id);
        var all = outcome.Effects.Select(effect => effect.Details).Prepend(outcome.Details).ToArray();
        if (outcome.Status == MethodStatus.Succeeded && names.FirstOrDefault(name => !all.Any(values => values.Contains(name))) is { } unknown)
        {
            throw new ArgumentException($"The method {PlanText.Show(method.Id)} gave no value {PlanText.Show(unknown)}.", nameof(disclosure));
        }

        var effects = outcome.Effects.Select(effect => ReportedEffect.Create(effect.EstimandId, effect.Kind, Round(effect.Estimate),
            effect.Level, Round(effect.Lower), Round(effect.Upper), Release(effect.Details))).ToArray();
        var reason = outcome.Reason is { } text && disclosure.Reasons.Contains(method.Id)
            ? CheckText(text, $"The reason of {PlanText.Show(method.Id)}", disclosure) : null;
        var details = Release(outcome.Details);
        return (MethodOutcome.ForRecord(method, seed, outcome.Status, reason, effects, details),
            all.Sum(values => values.Items.Count(item => !names.Contains(item.Key))));

        double Round(double value) => Disclosure.Round(value, disclosure.SignificantDigits) is var rounded && double.IsFinite(rounded) ? rounded
            : throw new ArgumentException($"A number of the method {PlanText.Show(method.Id)} is too large to round.", nameof(disclosure));

        MethodValues Release(MethodValues values)
        {
            var released = MethodValues.Empty;
            foreach (var (name, value) in values.Items.Where(item => names.Contains(item.Key)))
            {
                released = value switch
                {
                    double number => released.With(name, Round(number)),
                    bool truth => released.With(name, truth),
                    _ => released.With(name, CheckText((string)value, $"The value {PlanText.Show(name)} of {PlanText.Show(method.Id)}", disclosure)),
                };
            }

            return released;
        }
    }

    /// <summary>Refuses a text of the record that has the digits of a SHA-256 hash, unless the authors allow one.</summary>
    /// <remarks>A version can be named after a file, and a method can keep a hash of its draws. The message does not quote the text.</remarks>
    private static string CheckText(string text, string place, Disclosure disclosure) => disclosure.AllowsHashes || !HasHash(text) ? text
        : throw new ArgumentException(
            $"{place} has a hash. Someone could use it to test guesses about the rows. If anyone can get the rows, use Disclosure.AllowHashes.",
            nameof(disclosure));

    private IEnumerable<WithheldItem> FindWithheld()
    {
        yield return new(WithheldPart.Rows,
            "You cannot repeat the calculation from this report alone. The authors say how to get the rows, or why nobody can.");
        yield return new(WithheldPart.Fingerprints,
            "You cannot check that rows from another source are those of this run, or that the study is not a copy.");
        if (Disclosure.SignificantDigits < Disclosure.AllDigits)
        {
            yield return new(WithheldPart.Digits, FormattableString.Invariant($"The numbers have {Disclosure.SignificantDigits} significant digits here. ") +
                "You cannot check that a repeated calculation gives exactly the same ones.");
        }

        if (Plan.Sample!.GroupColumn is not null && ExpectedGrid is null)
        {
            yield return new(WithheldPart.ExpectedGrid, "You cannot see which rows the study planned to have, so you cannot check that none is absent.");
        }

        if (Notes.Count > 0)
        {
            yield return new(WithheldPart.NoteMessages, "Each issue has a general description here. The record can say more.");
        }

        if (Parent is { Evidence: null })
        {
            yield return new(WithheldPart.Evidence, "You cannot judge whether the two studies are independent.");
        }

        if (Parent is { PlanChangeKind: not null, PlanChangeReason: null })
        {
            yield return new(WithheldPart.PlanChangeReason, "You cannot judge why the plan was changed.");
        }

        if (Attempts.Count > 1)
        {
            yield return new(WithheldPart.OtherAttempts, "You cannot see what the other attempts at this study answered, or how much the answers differ.");
        }

        foreach (var attempt in Attempts.Where(attempt => attempt is { Earlier: not null, Reason: null }))
        {
            yield return new(WithheldPart.AttemptReason, FormattableString.Invariant($"The record says why there was an attempt {attempt.Number}."));
        }

        for (var i = 0; i < Outcomes.Count; i++)
        {
            var outcome = Outcomes[i];
            if (outcome is { Status: MethodStatus.Failed or MethodStatus.Blocked, Reason: null })
            {
                yield return new(WithheldPart.Reason,
                    $"The record says why the method {(outcome.Status == MethodStatus.Failed ? "failed" : "was blocked")}.", outcome.MethodId);
            }

            if (_withheldDetails[i] is > 0 and var count)
            {
                var (values, them) = count == 1 ? ("value", "it") : ("values", "them");
                yield return new(WithheldPart.Details, FormattableString.Invariant(
                    $"The record has {count} more {values} from the method. You cannot use {them} to judge the estimates."), outcome.MethodId);
            }
        }
    }
}
