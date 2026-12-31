// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>Writes and reads the <c>axiotypic.run-record</c> format.</summary>
/// <remarks>Each plan is an array of bytes, which are the text that the plan has in a file of its own.</remarks>
internal static class RunFormat
{
    private const string PlanArray = "plan";
    private const string EarlierPlanArray = "earlierPlan";

    private static readonly SavedFormat s_format = new("axiotypic.run-record", 1, SavedElementType.UInt8);

    public static void Save(Stream destination, RunRecord record, SavedFileLimits limits)
    {
        ArgumentNullException.ThrowIfNull(destination);
        List<SavedArray> plans = [CreateArray(PlanArray, record.Plan)];
        if (record.Request.Parent is { PlanChange: not null } parent)
        {
            plans.Add(CreateArray(EarlierPlanArray, parent.Plan));
        }

        var limit = Math.Min(limits.MaxManifestBytes, limits.MaxFileBytes);
        SavedFile.Write(destination, s_format, SavedTrainingData.Derived, writer => Write(writer, record, limit), plans, limits);

        SavedArray CreateArray(string name, AnalysisPlan plan)
        {
            var bytes = PlanFormat.Encode(plan, limits);
            return SavedArray.Create<byte>(name, bytes, bytes.Length);
        }
    }

    public static RunRecord Load(Stream source, SavedFileLimits limits)
    {
        var file = SavedFile.Read(source, s_format, limits);
        var root = file.Content;
        root.CheckObject("format", "version", "plan", "study", "request", "environment", "notes", "outcomes");
        if (file.TrainingData != SavedTrainingData.Derived)
        {
            throw SavedFileError.Load(SavedFileError.InvalidValue, "A record holds values from the rows, but this file says otherwise.");
        }

        return Read(root, ReadPlan(root.Required("plan")), ReadPlan);

        AnalysisPlan ReadPlan(SavedField field)
        {
            if (file.Array(field) is not SavedArray<byte> { Shape.Count: 1 } bytes)
            {
                throw SavedFileError.Load(SavedFileError.DimensionMismatch, $"The array at {field.Path} has the wrong shape.");
            }

            return RequireComplete(PlanFormat.Load(bytes.Values.Span, limits), field);
        }
    }

    /// <summary>Requires a plan that can start a run. A plan of its own can be incomplete, but no study can be bound to one.</summary>
    public static AnalysisPlan RequireComplete(AnalysisPlan plan, SavedField field) =>
        plan is { Sample: not null, Methods.Count: > 0 } && !plan.InputsWithoutUnit.Any() ? plan
            : throw field.Invalid("a plan with a sample rule, a method and a unit for each number");

    private static void Write(Utf8JsonWriter writer, RunRecord record, long limit)
    {
        writer.WriteStartObject();
        s_format.Write(writer);
        SavedJson.WriteReference(writer, "plan", PlanArray);

        writer.WriteStartObject("study");
        writer.WriteString("id", record.StudyId);
        writer.WriteString("revision", record.Revision);
        writer.WriteNumber("rows", record.RowCount);
        writer.WriteString("rowFingerprint", record.RowFingerprint);
        if (record.ObservedCellFingerprint is { } cells)
        {
            writer.WriteString("observedCellFingerprint", cells);
        }

        writer.WriteEndObject();
        writer.WriteStartObject("request");

        WriteSeed(writer, record.Request.Seed);
        if (record.Request.ExpectedGrid is { } grid)
        {
            WriteGrid(writer, grid);
        }

        if (record.Request.Parent is { } parent)
        {
            writer.WriteStartObject("parent");
            writer.WriteString("study", parent.StudyId);
            writer.WriteString("revision", parent.Revision);
            WriteSeed(writer, parent.Seed);
            writer.WriteString("rowFingerprint", parent.RowFingerprint);
            WriteText(writer, "observedCellFingerprint", parent.ObservedCellFingerprint);
            WriteTexts(writer, "startedMethods", parent.StartedMethodIds);
            writer.WriteString("evidence", parent.Evidence);
            if (parent.PlanChange is { } change)
            {
                writer.WriteStartObject("planChange");
                SavedJson.WriteReference(writer, "plan", EarlierPlanArray);
                writer.WriteString("kind", SavedWord.Of(change.Kind));
                writer.WriteString("reason", change.Reason);
                writer.WriteEndObject();
            }

            writer.WriteEndObject();
        }

        if (record.Request.IsReplay)
        {
            writer.WriteBoolean("replay", true);
        }

        writer.WriteEndObject();
        WriteEnvironment(writer, record.Environment);
        writer.WriteStartArray("notes");
        foreach (var note in record.Notes)
        {
            writer.WriteStartObject();
            writer.WriteString("code", SavedWord.Of(note.Code));
            writer.WriteString("message", note.Message);
            WriteText(writer, "column", note.Column);
            WriteText(writer, "estimand", note.EstimandId);
            WriteText(writer, "method", note.MethodId);
            writer.WriteEndObject();

            // Each cell can repeat one long population ID. Stop before building an oversized manifest in memory.
            if (writer.BytesCommitted + writer.BytesPending > limit)
            {
                throw SavedFileError.Save(SavedFileError.LimitExceeded, "The manifest is too long.");
            }
        }

        writer.WriteEndArray();
        writer.WriteStartArray("outcomes");
        foreach (var outcome in record.Outcomes)
        {
            writer.WriteStartObject();
            writer.WriteString("method", outcome.MethodId);
            writer.WriteString("status", SavedWord.Of(outcome.Status));
            WriteText(writer, "reason", outcome.Reason);
            WriteAnswers(writer, outcome);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    // Many tools hold a JSON number as a double, which would change a large seed.
    public static void WriteSeed(Utf8JsonWriter writer, ulong seed) =>
        writer.WriteString("seed", seed.ToString(CultureInfo.InvariantCulture));

    public static void WriteText(Utf8JsonWriter writer, string name, string? text)
    {
        if (text is not null)
        {
            writer.WriteString(name, text);
        }
    }

    public static void WriteTexts(Utf8JsonWriter writer, string name, IEnumerable<string> texts)
    {
        writer.WriteStartArray(name);
        foreach (var text in texts)
        {
            writer.WriteStringValue(text);
        }

        writer.WriteEndArray();
    }

    public static void WriteGrid(Utf8JsonWriter writer, BinomialGrid grid)
    {
        writer.WriteStartObject("grid");
        WriteTexts(writer, "groups", grid.Groups);
        writer.WriteStartArray("values");
        foreach (var value in grid.Values)
        {
            writer.WriteNumberValue(value + 0.0);
        }

        writer.WriteEndArray();
        writer.WriteNumber("trialsPerCell", grid.TrialsPerCell);
        writer.WriteEndObject();
    }

    public static void WriteEnvironment(Utf8JsonWriter writer, RunEnvironment environment)
    {
        writer.WriteStartObject("environment");
        writer.WriteString("library", environment.LibraryVersion);
        writer.WriteString("runtime", environment.Runtime);
        writer.WriteString("operatingSystem", environment.OperatingSystem);
        writer.WriteString("architecture", environment.Architecture);
        writer.WriteNumber("vectorBits", environment.VectorBits);
        writer.WriteEndObject();
    }

    /// <summary>Writes the estimates of a method and its other values.</summary>
    public static void WriteAnswers(Utf8JsonWriter writer, MethodOutcome outcome)
    {
        writer.WriteStartArray("effects");
        foreach (var effect in outcome.Effects)
        {
            writer.WriteStartObject();
            writer.WriteString("estimand", effect.EstimandId);
            writer.WriteString("kind", SavedWord.Of(effect.Kind));
            writer.WriteNumber("estimate", effect.Estimate);
            writer.WriteNumber("level", effect.Level);
            writer.WriteNumber("lower", effect.Lower);
            writer.WriteNumber("upper", effect.Upper);
            WriteDetails(effect.Details);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        WriteDetails(outcome.Details);

        // A list, because a run record gives an object with a field named "array" a meaning of its own.
        void WriteDetails(MethodValues details)
        {
            writer.WriteStartArray("details");
            foreach (var (name, value) in details.Items)
            {
                writer.WriteStartObject();
                writer.WriteString("name", name);
                writer.WritePropertyName("value");
                PlanFormat.WriteMethodValue(writer, value);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        }
    }

    private static RunRecord Read(SavedField root, AnalysisPlan plan, Func<SavedField, AnalysisPlan> readPlan)
    {
        var sample = plan.Sample!;
        var study = root.Required("study");
        study.CheckObject("id", "revision", "rows", "rowFingerprint", "observedCellFingerprint");
        var rowsField = study.Required("rows");
        var rows = rowsField.Integer<int>();
        var requestField = root.Required("request");
        var request = ReadRequest(requestField, plan, readPlan);
        var hasGrid = sample.GroupColumn is not null;
        if ((request.ExpectedGrid is not null) != hasGrid)
        {
            throw requestField.Invalid("a grid if the plan needs one, and none if it does not");
        }

        if (rows <= 0 || (request.ExpectedGrid is { } grid && rows != (long)grid.Groups.Count * grid.Values.Count))
        {
            throw rowsField.Invalid("the number of rows in the study, which is the number of cells in any grid");
        }

        var rowFingerprint = ReadFingerprint(study.Required("rowFingerprint"), isRows: true);
        var cellField = study.Optional("observedCellFingerprint");
        if (cellField is not null != hasGrid)
        {
            throw study.Invalid("a fingerprint of the observed cells if the plan has a grid, and none if it does not");
        }

        var cellFingerprint = cellField is { } cells ? ReadFingerprint(cells, isRows: false) : null;
        var fingerprint = new StudyFingerprint(rows, rowFingerprint, cellFingerprint);
        var studyIdField = study.Required("id");
        var studyId = studyIdField.NonblankText();
        if (studyId == request.Parent?.StudyId)
        {
            throw studyIdField.Invalid("another name than the study that it replicates");
        }

        var revision = study.Required("revision").NonblankText();
        if (requestField.Optional("replay") is { } replayField)
        {
            // The two runs have the same plan, study and rows, so the file has what a new check needs.
            request = replayField.Boolean() ? request.AsReplay(new ReplayedRun(plan, studyId, revision, fingerprint))
                : throw replayField.Invalid("true, or no field for a run that is not a replay");
        }

        var notesField = root.Required("notes");
        var notes = ReadNotes(notesField, plan);
        CheckParentNotes(notesField, notes, plan, request, rowFingerprint, cellFingerprint);
        var blocked = notes.Where(note => note.IsBlocking && note.MethodId is not null).Select(note => note.MethodId!).ToHashSet(StringComparer.Ordinal);
        var outcomesField = root.Required("outcomes");
        if (outcomesField.Count() != plan.Methods.Count)
        {
            throw outcomesField.Invalid("one outcome for each method of the plan");
        }

        var position = 0;
        var outcomes = outcomesField.Items(field =>
        {
            field.CheckObject("method", "status", "reason", "effects", "details");
            return ReadOutcome(field, plan.Methods[position++], request.Seed, blocked, mustGiveReason: true);
        });
        return new RunRecord(plan, studyId, revision, request, fingerprint, ReadEnvironment(root.Required("environment")), notes, outcomes);
    }

    /// <summary>Reads text and a number that only describe a system, so a later one can have values that are new here.</summary>
    public static RunEnvironment ReadEnvironment(SavedField field)
    {
        field.CheckObject("library", "runtime", "operatingSystem", "architecture", "vectorBits");
        var bitsField = field.Required("vectorBits");
        return new RunEnvironment(field.Required("library").NonblankText(), field.Required("runtime").NonblankText(),
            field.Required("operatingSystem").NonblankText(), field.Required("architecture").NonblankText(),
            bitsField.Integer<int>() is >= 0 and var bits ? bits : throw bitsField.Invalid("a number of bits, or 0 for no vectors"));
    }

    private static string ReadFingerprint(SavedField field, bool isRows) => field.Text() is var text && StudyFingerprint.IsValid(text, isRows)
        ? text : throw field.Invalid("a fingerprint from a rule that this version knows");

    private static RunRequest ReadRequest(SavedField field, AnalysisPlan plan, Func<SavedField, AnalysisPlan> readPlan)
    {
        field.CheckObject("seed", "grid", "parent", "replay");
        var request = RunRequest.Create(ReadSeed(field.Required("seed")),
            field.Optional("parent") is { } parentField ? ReadParent(parentField, plan, readPlan) : null);
        return field.Optional("grid") is { } gridField ? request.WithExpectedGrid(ReadGrid(gridField, plan)) : request;
    }

    public static BinomialGrid ReadGrid(SavedField gridField, AnalysisPlan plan)
    {
        if (plan.Sample is not { GroupColumn: { } groupColumn, ValueColumn: { } valueColumn })
        {
            throw gridField.Invalid("no grid, because the plan has no rule that uses one");
        }

        // These are the rules of the binder. A grid that breaks one can match no study.
        var (category, number) = ((PlanCategory)plan.Description.Find(groupColumn)!, (PlanNumber)plan.Description.Find(valueColumn)!);
        gridField.CheckObject("groups", "values", "trialsPerCell");
        var groupsField = gridField.Required("groups");
        var levels = new HashSet<int>();
        var groups = groupsField.Items(item =>
        {
            var group = item.NonblankText();
            var level = category.FindText(group);
            if (level < 0)
            {
                throw item.Invalid("a level of the group in the plan");
            }

            levels.Add(level);
            return group;
        });
        if (plan.Estimands.Any(estimand => estimand.MissingLevels(category, levels).Any()))
        {
            throw groupsField.Invalid("all groups that the estimands need");
        }

        var valuesField = gridField.Required("values");
        var distinct = new HashSet<double>(SeededEqualityComparer<double>.Instance);
        var values = valuesField.Items(item =>
        {
            var value = item.FiniteNumber();
            var nearest = number.GridValue(value) ?? throw item.Invalid("a number that its column can hold");
            distinct.Add(nearest);
            return value;
        });
        if (distinct.Count != values.Length)
        {
            throw valuesField.Invalid("numbers that its column can tell apart");
        }

        var trialsField = gridField.Required("trialsPerCell");
        var trials = trialsField.Integer<int>();
        if (!plan.Description.Response.Trials.CanHold(trials))
        {
            throw trialsField.Invalid("a count that the trials column can hold exactly");
        }

        return Valid(gridField, () => BinomialGrid.Create(groups, values, trials));
    }

    public static ulong ReadSeed(SavedField field) =>
        ulong.TryParse(field.Text(), NumberStyles.None, CultureInfo.InvariantCulture, out var seed) &&
        seed.ToString(CultureInfo.InvariantCulture) == field.Text() ? seed : throw field.Invalid("a whole number from 0 to 2^64 - 1 as text");

    /// <summary>Reads the earlier run. The file has its plan only if that differs from the plan of the study.</summary>
    private static ParentRun ReadParent(SavedField field, AnalysisPlan plan, Func<SavedField, AnalysisPlan> readPlan)
    {
        field.CheckObject("study", "revision", "seed", "rowFingerprint", "observedCellFingerprint", "startedMethods", "evidence", "planChange");
        var earlier = plan;
        PlanChange? change = null;
        if (field.Optional("planChange") is { } changeField)
        {
            changeField.CheckObject("plan", "kind", "reason");
            earlier = readPlan(changeField.Required("plan"));
            change = new PlanChange(SavedWord.Read<PlanChangeKind>(changeField.Required("kind")), changeField.Required("reason").NonblankText());
        }

        var cells = field.Optional("observedCellFingerprint");
        if (cells is not null != earlier.Sample!.GroupColumn is not null)
        {
            throw field.Invalid("a fingerprint of the observed cells if the earlier plan has a grid, and none if it does not");
        }

        var methods = ReadStartedMethods(field.Required("startedMethods"), earlier);
        return new ParentRun(earlier, field.Required("study").NonblankText(), field.Required("revision").NonblankText(), ReadSeed(field.Required("seed")),
            ReadFingerprint(field.Required("rowFingerprint"), isRows: true), cells is { } text ? ReadFingerprint(text, isRows: false) : null,
            methods, field.Required("evidence").NonblankText(), change);
    }

    /// <summary>Reads the names of the methods of the earlier run that started.</summary>
    public static MethodSpec[] ReadStartedMethods(SavedField field, AnalysisPlan earlier)
    {
        var names = field.Items(item => item.NonblankText());
        var known = names.ToHashSet(StringComparer.Ordinal);
        var methods = earlier.Methods.Where(method => known.Contains(method.Id)).ToArray();
        return methods.Select(method => method.Id).SequenceEqual(names, StringComparer.Ordinal) ? methods
            : throw field.Invalid("methods of the earlier plan, in the order of that plan");
    }

    /// <summary>Requires the issues that the binder gives for this earlier run, because the file has all that it compares.</summary>
    private static void CheckParentNotes(SavedField field, RunIssue[] notes, AnalysisPlan plan, RunRequest request, string rowFingerprint,
        string? cellFingerprint)
    {
        IEnumerable<(RunIssueCode, string?)> streams = [];
        var comparison = new List<RunIssueCode>();
        if (request.Parent is { } parent)
        {
            var differences = PlanDifference.Find(parent.Plan, plan);
            if (parent.PlanChange is not null != differences.Count > 0)
            {
                throw SavedFileError.Load(SavedFileError.InvalidValue, "The file has a reason for a change of plan, and the two plans are the same.");
            }

            var canCompareCells = ParentRun.CanCompareCells(plan, differences);
            if (canCompareCells && parent.RowFingerprint == rowFingerprint && parent.ObservedCellFingerprint != cellFingerprint)
            {
                throw SavedFileError.Load(SavedFileError.InvalidValue, "The earlier run has the same rows as the study, and other observed cells.");
            }

            streams = parent.FindStreamIssues(plan, request.Seed).Select(issue => (issue.Code, (string?)issue.Method.Id));
            if (differences.Count > 0)
            {
                comparison.Add(RunIssueCode.PlanChanged);
            }

            if (parent.FindReuse(rowFingerprint, cellFingerprint, canCompareCells) is { } reuse)
            {
                comparison.Add(reuse);
            }
        }

        if (!notes.Where(note => note.Scope == IssueScope.Method).Select(note => (note.Code, note.MethodId)).SequenceEqual(streams) ||
            !notes.Where(note => note.Scope == IssueScope.Comparison).Select(note => note.Code).SequenceEqual(comparison))
        {
            throw field.Invalid("the notes that a comparison with the earlier run gives, and no others about it");
        }
    }

    /// <summary>Whether a note with this code stops a method or the comparison with the earlier run.</summary>
    private static bool Blocks(RunIssueCode code) =>
        code is RunIssueCode.PlanChanged or RunIssueCode.SuspectedReuse or RunIssueCode.StreamOverlap or RunIssueCode.StreamIdentityUnknown;

    /// <summary>Reads the notes, and accepts only those that the binder can give for this plan.</summary>
    /// <param name="field">The list.</param>
    /// <param name="plan">The plan of the study.</param>
    /// <param name="describe">Gives the text for each code if the file has none, or null if the file has the text.</param>
    public static RunIssue[] ReadNotes(SavedField field, AnalysisPlan plan, Func<RunIssueCode, string>? describe = null)
    {
        var canExtrapolate = plan.Estimands.Where(estimand => estimand.AllowsExtrapolation).Select(estimand => estimand.Id).ToHashSet(StringComparer.Ordinal);
        if (plan.Population is { AllowsExtrapolation: true } population)
        {
            canExtrapolate.Add(population.Id);
        }

        string[] fields = describe is null ? ["code", "column", "estimand", "method", "message"] : ["code", "column", "estimand", "method"];
        var notes = field.Items(item =>
        {
            item.CheckObject(fields);
            var code = SavedWord.Read<RunIssueCode>(item.Required("code"));
            var note = new RunIssue(code, describe is null ? item.Required("message").NonblankText() : describe(code), Blocks(code))
            {
                Column = item.Optional("column")?.NonblankText(),
                EstimandId = item.Optional("estimand")?.NonblankText(),
                MethodId = item.Optional("method")?.NonblankText(),
            };
            var number = note.Column is { } column ? plan.Description.Find(column) as PlanNumber : null;
            var isPossible = (note.MethodId is not null) == (note.Scope == IssueScope.Method) && note.Code switch
            {
                RunIssueCode.TransformLearned => number is { IsLearned: true } && note.EstimandId is null,
                RunIssueCode.OutsideObservedRange => note.EstimandId is { } id && canExtrapolate.Contains(id) && (note.Column is null || number is not null),
                RunIssueCode.PlanChanged or RunIssueCode.SuspectedReuse or RunIssueCode.ReuseNotChecked or RunIssueCode.StreamOverlap or
                    RunIssueCode.StreamIdentityUnknown =>
                    note is { Column: null, EstimandId: null },
                _ => false,
            };
            return isPossible ? note : throw item.Invalid("a note that a study can have under this plan");
        });

        // Every study has one of these for each input that learns from it.
        var learned = plan.Description.Inputs.OfType<PlanNumber>().Where(number => number.IsLearned).Select(number => number.Name);
        return notes.Where(note => note.Code == RunIssueCode.TransformLearned).Select(note => note.Column).SequenceEqual(learned, StringComparer.Ordinal)
            ? notes : throw field.Invalid("one note for each input that learns a center or a divisor, in the order of the plan");
    }

    /// <summary>Reads what one method did. The caller checks the names of the fields.</summary>
    /// <param name="field">The outcome.</param>
    /// <param name="method">The method at this position in the plan.</param>
    /// <param name="seed">The seed of the run.</param>
    /// <param name="blocked">The methods that a note blocks.</param>
    /// <param name="mustGiveReason">Whether a method that failed or was blocked must have a reason.</param>
    public static MethodOutcome ReadOutcome(SavedField field, MethodSpec method, ulong seed, HashSet<string> blocked, bool mustGiveReason)
    {
        var name = field.Required("method");
        if (name.Text() != method.Id)
        {
            throw SavedFileError.Load(SavedFileError.InvalidReference, $"The plan has another method at the position of {name.Path}.");
        }

        var status = SavedWord.Read<MethodStatus>(field.Required("status"));
        if (blocked.Contains(method.Id) && status is not (MethodStatus.Blocked or MethodStatus.NotAttempted))
        {
            throw field.Invalid("a method that did not run, because a note blocks it");
        }

        var reason = field.Optional("reason")?.NonblankText();
        var effects = field.Required("effects").Items(ReadEffect);
        var details = ReadDetails(field.Required("details"));
        var canHaveReason = status is MethodStatus.Failed or MethodStatus.Blocked;
        if (reason is null ? canHaveReason && mustGiveReason : !canHaveReason)
        {
            throw field.Invalid("a reason for a method that failed or was blocked, and none for another");
        }

        if (status != MethodStatus.Succeeded && effects.Length > 0)
        {
            throw field.Invalid("estimates only for a method that succeeded");
        }

        if (status is not (MethodStatus.Succeeded or MethodStatus.Failed) && details.Names.Count > 0)
        {
            throw field.Invalid("details only for a method that succeeded or failed");
        }

        return Valid(field, () => MethodOutcome.ForRecord(method, seed, status, reason, effects, details));
    }

    public static ReportedEffect ReadEffect(SavedField field)
    {
        field.CheckObject("estimand", "kind", "estimate", "level", "lower", "upper", "details");
        var kind = SavedWord.Read<EstimateKind>(field.Required("kind"));
        var estimand = field.Required("estimand").NonblankText();
        var (estimate, level) = (field.Required("estimate").FiniteNumber(), field.Required("level").FiniteNumber());
        var (lower, upper) = (field.Required("lower").FiniteNumber(), field.Required("upper").FiniteNumber());
        var details = ReadDetails(field.Required("details"));
        return Valid(field, () => ReportedEffect.Create(estimand, kind, estimate, level, lower, upper, details));
    }

    public static MethodValues ReadDetails(SavedField field)
    {
        var details = MethodValues.Empty;
        foreach (var (name, value) in field.Items(item =>
        {
            item.CheckObject("name", "value");
            return (item.Required("name"), item.Required("value"));
        }))
        {
            details = PlanFormat.ReadMethodValue(details, name.NonblankText(), value);
        }

        return details;
    }

    public static T Valid<T>(SavedField field, Func<T> create)
    {
        try
        {
            return create();
        }
        catch (ArgumentException)
        {
            // The message can quote the file, so give the place instead.
            throw field.Invalid("a valid part of a record");
        }
    }
}
