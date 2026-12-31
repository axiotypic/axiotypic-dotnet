// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>Writes and reads the <c>axiotypic.public-report</c> format, which is one JSON object in UTF-8.</summary>
/// <remarks>
/// Its file is plain JSON, as that of a plan is, so that people can read it before they publish it. What the report leaves out has
/// no field at all, so no reader can take a missing value for an empty one.
/// </remarks>
internal static class PublicReportFormat
{
    private static readonly SavedFormat s_format = new("axiotypic.public-report", 1);

    // Only a report from a history needs this version, so an earlier library can still read every other report.
    private static readonly SavedFormat s_historyFormat = new("axiotypic.public-report", 2);

    public static void Save(Stream destination, PublicReport report, SavedFileLimits limits)
    {
        ArgumentNullException.ThrowIfNull(destination);
        var text = PlanFormat.WriteText(writer => Write(writer, report), PlanFormat.Options);
        try
        {
            // Read it back with the reader's own checks, so that a file that saves also loads.
            _ = Load(text.WrittenSpan, limits);
        }
        catch (FormatException exception)
        {
            throw new NotSupportedException(exception.Message, exception);
        }

        destination.Write(text.WrittenSpan);
    }

    public static PublicReport Load(Stream source, SavedFileLimits limits) => Load(PlanFormat.ReadText(source, limits, "report").Span, limits);

    private static PublicReport Load(ReadOnlySpan<byte> text, SavedFileLimits limits) =>
        text.Length > limits.MaxManifestBytes || text.Length > limits.MaxFileBytes ? throw PlanFormat.TooLong("report")
            : Read(SavedField.Parse(text, limits.MaxDepth, "$", "the report"), limits);

    private static void Write(Utf8JsonWriter writer, PublicReport report)
    {
        var disclosure = report.Disclosure;
        writer.WriteStartObject();
        (report.Attempt is null ? s_format : s_historyFormat).Write(writer);
        writer.WriteString("kind", SavedWord.Of(disclosure.Kind));
        RunFormat.WriteText(writer, "registration", disclosure.Registration);
        writer.WriteString("code", disclosure.Code);
        writer.WriteString("dataAccess", disclosure.DataAccess);
        RunFormat.WriteTexts(writer, "remarks", disclosure.Remarks);

        writer.WriteStartObject("study");
        writer.WriteString("id", report.StudyId);
        writer.WriteString("revision", report.Revision);
        writer.WriteNumber("rows", report.RowCount);
        writer.WriteEndObject();

        RunFormat.WriteSeed(writer, report.Seed);
        if (report.ExpectedGrid is { } grid)
        {
            RunFormat.WriteGrid(writer, grid);
        }

        if (report.Parent is { } parent)
        {
            writer.WriteStartObject("parent");
            writer.WriteString("study", parent.StudyId);
            writer.WriteString("revision", parent.Revision);
            RunFormat.WriteSeed(writer, parent.Seed);
            RunFormat.WriteTexts(writer, "startedMethods", parent.StartedMethodIds);
            RunFormat.WriteText(writer, "evidence", parent.Evidence);
            if (parent.PlanChangeKind is { } kind)
            {
                writer.WriteStartObject("planChange");
                writer.WriteString("kind", SavedWord.Of(kind));
                RunFormat.WriteText(writer, "reason", parent.PlanChangeReason);
                writer.WritePropertyName("plan");
                PlanFormat.Write(writer, parent.Plan);
                writer.WriteEndObject();
            }

            writer.WriteEndObject();
        }

        if (report.IsReplay)
        {
            writer.WriteBoolean("replay", true);
        }

        if (report.Attempt is { } reported)
        {
            writer.WriteNumber("attempt", reported.Number);
            writer.WriteStartArray("attempts");
            foreach (var attempt in report.Attempts)
            {
                WriteAttempt(writer, attempt, report.Plan);
            }

            writer.WriteEndArray();
        }

        RunFormat.WriteEnvironment(writer, report.Environment);
        writer.WriteStartArray("notes");
        foreach (var note in report.Notes)
        {
            writer.WriteStartObject();
            writer.WriteString("code", SavedWord.Of(note.Code));
            RunFormat.WriteText(writer, "column", note.Column);
            RunFormat.WriteText(writer, "estimand", note.EstimandId);
            RunFormat.WriteText(writer, "method", note.MethodId);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteNumber("significantDigits", disclosure.SignificantDigits);
        writer.WriteStartArray("outcomes");
        for (var i = 0; i < report.Outcomes.Count; i++)
        {
            var outcome = report.Outcomes[i];
            writer.WriteStartObject();
            writer.WriteString("method", outcome.MethodId);
            writer.WriteString("status", SavedWord.Of(outcome.Status));
            RunFormat.WriteText(writer, "reason", outcome.Reason);
            RunFormat.WriteAnswers(writer, outcome);
            writer.WriteNumber("withheldDetails", report.WithheldDetails(i));
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WritePropertyName("plan");
        PlanFormat.Write(writer, report.Plan);
        writer.WriteEndObject();
    }

    private static void WriteAttempt(Utf8JsonWriter writer, PublicAttempt attempt, AnalysisPlan plan)
    {
        writer.WriteStartObject();
        if (attempt is { Earlier: { } earlier, Kind: { } kind })
        {
            writer.WriteNumber("follows", earlier.Number);
            writer.WriteString("kind", SavedWord.Of(kind));
        }

        RunFormat.WriteText(writer, "reason", attempt.Reason);
        RunFormat.WriteText(writer, "replicates", attempt.ReplicatedStudyId);
        RunFormat.WriteText(writer, "reuse", attempt.ReuseIssue is { } reuse ? SavedWord.Of(reuse) : null);
        RunFormat.WriteSeed(writer, attempt.Seed);
        writer.WriteString("status", SavedWord.Of(attempt.Status));
        if (PlanDifference.Find(attempt.Plan, plan).Count > 0)
        {
            writer.WritePropertyName("plan");
            PlanFormat.Write(writer, attempt.Plan);
        }

        writer.WriteEndObject();
    }

    private static PublicReport Read(SavedField root, SavedFileLimits limits)
    {
        var version = s_historyFormat.Check(root);
        root.CheckObject("format", "version", "kind", "registration", "code", "dataAccess", "remarks", "study", "seed", "grid", "parent",
            "replay", "attempt", "attempts", "environment", "notes", "significantDigits", "outcomes", "plan");
        var plan = ReadPlan(root.Required("plan"), limits);
        var study = root.Required("study");
        study.CheckObject("id", "revision", "rows");
        var grid = root.Optional("grid") is { } gridField ? RunFormat.ReadGrid(gridField, plan) : null;
        var rowsField = study.Required("rows");
        var rows = rowsField.Integer<int>();
        if (rows <= 0 || (grid is not null && rows != (long)grid.Groups.Count * grid.Values.Count))
        {
            throw rowsField.Invalid("the number of rows in the study, which is the number of cells in any grid");
        }

        var seed = RunFormat.ReadSeed(root.Required("seed"));
        var parent = root.Optional("parent") is { } parentField ? ReadParent(parentField, plan, limits) : null;
        var idField = study.Required("id");
        var id = idField.NonblankText();
        if (id == parent?.StudyId)
        {
            throw idField.Invalid("another name than the study that it replicates");
        }

        var isReplay = root.Optional("replay") is { } replayField &&
            (replayField.Boolean() ? true : throw replayField.Invalid("true, or no field for a run that is not a replay"));
        var notesField = root.Required("notes");
        var notes = RunFormat.ReadNotes(notesField, plan, PublicReportContent.Describe);
        CheckParentNotes(notesField, notes, plan, seed, parent);

        var digitsField = root.Required("significantDigits");
        var digits = digitsField.Integer<int>() is >= 1 and <= Disclosure.AllDigits and var number ? number
            : throw digitsField.Invalid("a number of digits from 1 to 17");
        var blocked = notes.Where(note => note.IsBlocking && note.MethodId is not null).Select(note => note.MethodId!).ToHashSet(StringComparer.Ordinal);
        var outcomesField = root.Required("outcomes");
        if (outcomesField.Count() != plan.Methods.Count)
        {
            throw outcomesField.Invalid("one outcome for each method of the plan");
        }

        var withheld = new int[plan.Methods.Count];
        var position = 0;
        var outcomes = outcomesField.Items(field =>
        {
            var (outcome, count) = ReadOutcome(field, plan.Methods[position], seed, blocked, digits);
            withheld[position++] = count;
            return outcome;
        });

        var kindField = root.Required("kind");
        var kind = SavedWord.Read<AnalysisKind>(kindField);
        if (!PublicReport.CanBe(kind, parent?.PlanChangeKind))
        {
            throw kindField.Invalid("an exploratory analysis, because its plan was changed after someone saw an outcome");
        }

        // An earlier library reads version 1, so a file of it cannot have the new fields, and one without them cannot need version 2.
        var attemptsField = root.Optional("attempts");
        if (attemptsField is not null != (version == s_historyFormat.Version) || root.Optional("attempt") is not null != attemptsField is not null)
        {
            throw root.Invalid("the attempts at the study and the number of one in version 2 of the format, and neither in version 1");
        }

        PublicAttempt[] attempts = [];
        var attemptNumber = 0;
        if (attemptsField is { } list)
        {
            attempts = ReadAttempts(list, plan, limits);
            attemptNumber = ReadNumber(root.Required("attempt"), attempts.Length);
            CheckAttempt(list, attempts, attempts[attemptNumber - 1], plan, seed, RunRecord.FindStatus(outcomes), kind, id, parent, notes, isReplay);
        }

        var revision = study.Required("revision").NonblankText();
        var disclosure = Disclosure.Create(kind, root.Required("code").NonblankText(), root.Required("dataAccess").NonblankText())
            .WithSignificantDigits(digits);
        disclosure = root.Optional("registration") is { } registration ? disclosure.WithRegistration(registration.NonblankText()) : disclosure;
        disclosure = root.Required("remarks").Items(item => item.NonblankText()).Aggregate(disclosure, (all, remark) => all.WithRemark(remark));
        return new PublicReport(Release(disclosure, id, revision, grid, parent, attempts, outcomes), plan, id, revision, rows, seed, grid, isReplay, parent,
            attempts, attemptNumber, RunFormat.ReadEnvironment(root.Required("environment")), notes, outcomes, withheld);
    }

    /// <summary>Adds the choices that give this report again from its record.</summary>
    private static Disclosure Release(Disclosure disclosure, string id, string revision, BinomialGrid? grid, PublicParentRun? parent,
        PublicAttempt[] attempts, MethodOutcome[] outcomes)
    {
        disclosure = grid is null ? disclosure : disclosure.ReleaseExpectedGrid();
        disclosure = parent?.Evidence is null ? disclosure : disclosure.ReleaseEvidence();
        disclosure = parent?.PlanChangeReason is null ? disclosure : disclosure.ReleasePlanChangeReason();
        List<string?> texts = [id, revision, parent?.StudyId, parent?.Revision, parent?.Evidence, parent?.PlanChangeReason,
            .. attempts.Select(attempt => attempt.Reason), .. attempts.Select(attempt => attempt.ReplicatedStudyId)];
        disclosure = attempts.Where(attempt => attempt.Reason is not null).Aggregate(disclosure, (all, attempt) => all.ReleaseAttemptReason(attempt.Number, attempt.Reason!));
        foreach (var outcome in outcomes)
        {
            disclosure = outcome.Reason is null ? disclosure : disclosure.ReleaseReason(outcome.MethodId);
            var details = outcome.Effects.Select(effect => effect.Details).Append(outcome.Details).SelectMany(values => values.Items).ToArray();
            disclosure = details.Length == 0 ? disclosure : disclosure.ReleaseDetails(outcome.MethodId, [.. details.Select(item => item.Key)]);
            texts.Add(outcome.Reason);
            texts.AddRange(details.Select(item => item.Value as string));
        }

        return texts.Any(text => text is not null && PublicReport.HasHash(text)) ? disclosure.AllowHashes() : disclosure;
    }

    private static AnalysisPlan ReadPlan(SavedField field, SavedFileLimits limits) => RunFormat.RequireComplete(PlanFormat.Read(field, limits), field);

    /// <summary>Reads the earlier run. The file has its plan only if that differs from the plan of the study.</summary>
    private static PublicParentRun ReadParent(SavedField field, AnalysisPlan plan, SavedFileLimits limits)
    {
        field.CheckObject("study", "revision", "seed", "startedMethods", "evidence", "planChange");
        var earlier = plan;
        PlanChangeKind? kind = null;
        string? reason = null;
        if (field.Optional("planChange") is { } change)
        {
            change.CheckObject("kind", "reason", "plan");
            earlier = ReadPlan(change.Required("plan"), limits);
            kind = SavedWord.Read<PlanChangeKind>(change.Required("kind"));
            reason = change.Optional("reason")?.NonblankText();
        }

        return new PublicParentRun(earlier, field.Required("study").NonblankText(), field.Required("revision").NonblankText(),
            RunFormat.ReadSeed(field.Required("seed")), RunFormat.ReadStartedMethods(field.Required("startedMethods"), earlier),
            field.Optional("evidence")?.NonblankText(), kind, reason);
    }

    /// <summary>Reads every attempt. The file has the plan of one only if that differs from the plan of the report.</summary>
    private static PublicAttempt[] ReadAttempts(SavedField list, AnalysisPlan plan, SavedFileLimits limits)
    {
        var attempts = new List<PublicAttempt>();
        foreach (var field in list.Items(item => item))
        {
            field.CheckObject("follows", "kind", "reason", "replicates", "reuse", "seed", "status", "plan");
            var isFirst = attempts.Count == 0;
            var (follows, kind, reason) = (field.Optional("follows"), field.Optional("kind"), field.Optional("reason"));
            if (isFirst ? (follows ?? kind ?? reason) is not null : follows is null || kind is null || field.Optional("replicates") is not null)
            {
                throw field.Invalid("a first run, or an attempt that names the one it follows, says whether it was planned and replicates no study");
            }

            var earlier = follows is { } number ? attempts[ReadNumber(number, attempts.Count) - 1] : null;
            var attemptPlan = field.Optional("plan") is { } planField ? ReadPlan(planField, limits) : plan;
            if (!ReferenceEquals(attemptPlan, plan) && PlanDifference.Find(attemptPlan, plan).Count == 0)
            {
                throw field.Invalid("the plan of the attempt only if it differs from that of the report");
            }

            RunIssueCode? reuse = field.Optional("reuse") is { } issue ? SavedWord.Read<RunIssueCode>(issue) : null;
            if (reuse is not (null or RunIssueCode.SuspectedReuse or RunIssueCode.ReuseNotChecked) || (reuse is not null && field.Optional("replicates") is null))
            {
                throw field.Invalid("suspectedReuse or reuseNotChecked, and only for a run that replicates a study");
            }

            var statusField = field.Required("status");
            var status = SavedWord.Read<RunStatus>(statusField);
            if (status == RunStatus.Partial && attemptPlan.Methods.Count == 1)
            {
                throw statusField.Invalid("succeeded or unsuccessful for a plan with one method");
            }

            var attempt = new PublicAttempt(attempts.Count + 1, earlier, attemptPlan, RunFormat.ReadSeed(field.Required("seed")),
                status, kind is { } word ? SavedWord.Read<AnalysisKind>(word) : null,
                reason?.NonblankText(), field.Optional("replicates")?.NonblankText(), reuse);
            if (earlier is not null && attempt.PlanDifferences.Count == 0 && attempt.Seed == earlier.Seed)
            {
                throw field.Invalid("another plan or another seed than the attempt that it follows");
            }

            attempts.Add(attempt);
        }

        return attempts.Count > 0 ? [.. attempts] : throw list.Invalid("at least the first run of the study");
    }

    private static int ReadNumber(SavedField field, int count) => field.Integer<int>() is var number && number >= 1 && number <= count ? number
        : throw field.Invalid(FormattableString.Invariant($"the number of an attempt, from 1 to {count}"));

    /// <summary>Requires that the attempt of the report has what the rest of the file says about it.</summary>
    private static void CheckAttempt(SavedField field, PublicAttempt[] attempts, PublicAttempt attempt, AnalysisPlan plan, ulong seed, RunStatus status,
        AnalysisKind kind, string studyId, PublicParentRun? parent, RunIssue[] notes, bool isReplay)
    {
        if (isReplay || !ReferenceEquals(attempt.Plan, plan) || attempt.Seed != seed || attempt.Status != status || (attempt.Kind ?? kind) != kind ||
            attempts[0].ReplicatedStudyId == studyId || parent?.StudyId != attempt.ReplicatedStudyId || PublicAttempt.FindReuse(notes) != attempt.ReuseIssue)
        {
            throw field.Invalid("an attempt with the plan, seed, status, kind, earlier study and issues of the report, which is not a replay");
        }
    }

    /// <summary>Requires the notes about the earlier run that a record can have. The file has no hashes, so it cannot decide between
    /// a study with the same counts and one with other counts.</summary>
    private static void CheckParentNotes(SavedField field, RunIssue[] notes, AnalysisPlan plan, ulong seed, PublicParentRun? parent)
    {
        IEnumerable<(RunIssueCode, string?)> streams = [];
        IEnumerable<RunIssueCode> comparison = [];
        var found = notes.Where(note => note.Scope == IssueScope.Comparison).Select(note => note.Code).ToArray();
        if (parent is not null)
        {
            var differences = PlanDifference.Find(parent.Plan, plan);
            if (parent.PlanChangeKind is not null != differences.Count > 0)
            {
                throw SavedFileError.Load(SavedFileError.InvalidValue, "The file has a change of plan, and the two plans are the same.");
            }

            streams = ParentRun.FindStreamIssues(parent.StartedMethods, parent.Seed, plan, seed).Select(issue => (issue.Code, (string?)issue.Method.Id));
            comparison = differences.Count > 0 ? [RunIssueCode.PlanChanged] : [];
            comparison = found.Contains(RunIssueCode.SuspectedReuse) ? comparison.Append(RunIssueCode.SuspectedReuse)
                : ParentRun.CanCompareCells(plan, differences) ? comparison : comparison.Append(RunIssueCode.ReuseNotChecked);
        }

        if (!notes.Where(note => note.Scope == IssueScope.Method).Select(note => (note.Code, note.MethodId)).SequenceEqual(streams) ||
            !found.SequenceEqual(comparison))
        {
            throw field.Invalid("the notes that a comparison with the earlier run can give, and no others about it");
        }
    }

    private static (MethodOutcome Outcome, int Withheld) ReadOutcome(SavedField field, MethodSpec method, ulong seed, HashSet<string> blocked, int digits)
    {
        field.CheckObject("method", "status", "reason", "effects", "details", "withheldDetails");
        var countField = field.Required("withheldDetails");
        var outcome = RunFormat.ReadOutcome(field, method, seed, blocked, mustGiveReason: false);
        var count = countField.Integer<int>();
        if (count < 0 || (count > 0 && outcome.Status is not (MethodStatus.Succeeded or MethodStatus.Failed)))
        {
            throw countField.Invalid("the number of other values, which is 0 for a method that gave none");
        }

        var numbers = outcome.Effects.SelectMany(effect => Numbers(effect.Details).Append(effect.Estimate).Append(effect.Lower).Append(effect.Upper))
            .Concat(Numbers(outcome.Details));
        return numbers.All(number => Disclosure.Round(number, digits) == number) ? (outcome, count)
            : throw field.Invalid($"numbers with no more than {digits} significant digits");

        static IEnumerable<double> Numbers(MethodValues values) => values.Items.Select(item => item.Value).OfType<double>();
    }
}
