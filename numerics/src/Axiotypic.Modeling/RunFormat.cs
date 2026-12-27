// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Modeling;

/// <summary>Writes and reads the <c>axiotypic.run-record</c> format.</summary>
/// <remarks>The plan is an array of bytes, which are the text that the plan has in a file of its own.</remarks>
internal static class RunFormat
{
    private const string PlanArray = "plan";

    private static readonly SavedFormat s_format = new("axiotypic.run-record", 1, SavedElementType.UInt8);

    public static void Save(Stream destination, RunRecord record, SavedFileLimits limits)
    {
        ArgumentNullException.ThrowIfNull(destination);
        using var plan = new MemoryStream();
        record.Plan.Save(plan, limits);
        var bytes = plan.ToArray();
        SavedFile.Write(destination, s_format, SavedTrainingData.Derived, writer => Write(writer, record),
            [SavedArray.Create<byte>(PlanArray, bytes, bytes.Length)], limits);
    }

    public static RunRecord Load(Stream source, SavedFileLimits limits)
    {
        var file = SavedFile.Read(source, s_format, limits);
        var root = file.Content;
        root.CheckObject("format", "version", "plan", "study", "request", "notes", "outcomes");
        if (file.TrainingData != SavedTrainingData.Derived)
        {
            throw SavedFileError.Load(SavedFileError.InvalidValue, "A record holds values from the rows, but this file says otherwise.");
        }

        var planField = root.Required("plan");
        if (file.Array(planField) is not SavedArray<byte> { Shape.Count: 1 } bytes)
        {
            throw SavedFileError.Load(SavedFileError.DimensionMismatch, $"The array at {planField.Path} has the wrong shape.");
        }

        // A plan of its own can be incomplete, but no study can be bound to one.
        var plan = PlanFormat.Load(bytes.Values.Span, limits);
        return plan.Sample is { } sample && plan.Methods.Count > 0 && !plan.InputsWithoutUnit.Any() ? Read(root, plan, sample)
            : throw planField.Invalid("a plan with a sample rule, a method and a unit for each number");
    }

    private static void Write(Utf8JsonWriter writer, RunRecord record)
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

        // Many tools hold a JSON number as a double, which would change a large seed.
        writer.WriteString("seed", record.Request.Seed.ToString(CultureInfo.InvariantCulture));
        if (record.Request.ExpectedGrid is { } grid)
        {
            writer.WriteStartObject("grid");
            writer.WriteStartArray("groups");
            foreach (var group in grid.Groups)
            {
                writer.WriteStringValue(group);
            }

            writer.WriteEndArray();
            writer.WriteStartArray("values");
            foreach (var value in grid.Values)
            {
                writer.WriteNumberValue(value + 0.0);
            }

            writer.WriteEndArray();
            writer.WriteNumber("trialsPerCell", grid.TrialsPerCell);
            writer.WriteEndObject();
        }

        writer.WriteEndObject();
        writer.WriteStartArray("notes");
        foreach (var note in record.Notes)
        {
            writer.WriteStartObject();
            writer.WriteString("code", SavedWord.Of(note.Code));
            writer.WriteString("message", note.Message);
            WriteText("column", note.Column);
            WriteText("estimand", note.EstimandId);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteStartArray("outcomes");
        foreach (var outcome in record.Outcomes)
        {
            writer.WriteStartObject();
            writer.WriteString("method", outcome.MethodId);
            writer.WriteString("status", SavedWord.Of(outcome.Status));
            WriteText("reason", outcome.Reason);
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
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteEndObject();

        void WriteText(string name, string? text)
        {
            if (text is not null)
            {
                writer.WriteString(name, text);
            }
        }

        // A list, because the file gives an object with a field named "array" a meaning of its own.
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

    private static RunRecord Read(SavedField root, AnalysisPlan plan, SampleRule sample)
    {
        var study = root.Required("study");
        study.CheckObject("id", "revision", "rows", "rowFingerprint", "observedCellFingerprint");
        var rowsField = study.Required("rows");
        var rows = rowsField.Integer<int>();
        var request = ReadRequest(root.Required("request"), plan, sample);
        var hasGrid = sample.GroupColumn is not null;
        if ((request.ExpectedGrid is not null) != hasGrid)
        {
            throw root.Required("request").Invalid("a grid if the plan needs one, and none if it does not");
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
        var notes = ReadNotes(root.Required("notes"), plan);
        var outcomesField = root.Required("outcomes");
        if (outcomesField.Count() != plan.Methods.Count)
        {
            throw outcomesField.Invalid("one outcome for each method of the plan");
        }

        var position = 0;
        var outcomes = outcomesField.Items(field => ReadOutcome(field, plan.Methods[position++], request.Seed));
        return new RunRecord(plan, study.Required("id").NonblankText(), study.Required("revision").NonblankText(), rows, request,
            rowFingerprint, cellFingerprint, notes, outcomes);
    }

    private static string ReadFingerprint(SavedField field, bool isRows) => field.Text() is var text && StudyFingerprint.IsValid(text, isRows)
        ? text : throw field.Invalid("a fingerprint from a rule that this version knows");

    private static RunRequest ReadRequest(SavedField field, AnalysisPlan plan, SampleRule sample)
    {
        field.CheckObject("seed", "grid");
        var seedField = field.Required("seed");
        if (!ulong.TryParse(seedField.Text(), NumberStyles.None, CultureInfo.InvariantCulture, out var seed) ||
            seed.ToString(CultureInfo.InvariantCulture) != seedField.Text())
        {
            throw seedField.Invalid("a whole number from 0 to 2^64 - 1 as text");
        }

        var request = RunRequest.Original(seed);
        if (field.Optional("grid") is not { } gridField)
        {
            return request;
        }

        if (sample is not { GroupColumn: { } groupColumn, ValueColumn: { } valueColumn })
        {
            throw gridField.Invalid("no grid, because the plan has no rule that uses one");
        }

        // These are the rules of the binder. A grid that breaks one can match no study.
        var (category, number) = ((PlanCategory)plan.Description.Find(groupColumn)!, (PlanNumber)plan.Description.Find(valueColumn)!);
        gridField.CheckObject("groups", "values", "trialsPerCell");
        var groups = gridField.Required("groups").Items(item =>
            item.NonblankText() is var group && category.FindText(group) >= 0 ? group : throw item.Invalid("a level of the group in the plan"));
        var valuesField = gridField.Required("values");
        var values = valuesField.Items(item =>
            item.FiniteNumber() is var value && number.CanHold(value) ? value : throw item.Invalid("a number that its column can hold"));
        if (values.Select(number.Nearest).Distinct(SeededEqualityComparer<double>.Instance).Count() != values.Length)
        {
            throw valuesField.Invalid("numbers that its column can tell apart");
        }

        var trials = gridField.Required("trialsPerCell").Integer<int>();
        return request.WithExpectedGrid(Valid(gridField, () => BinomialGrid.Create(groups, values, trials)));
    }

    /// <summary>Reads the notes, and accepts only those that the binder can give for this plan.</summary>
    private static RunIssue[] ReadNotes(SavedField field, AnalysisPlan plan)
    {
        var estimands = plan.Estimands.Where(estimand => estimand.AllowsExtrapolation).Select(estimand => estimand.Id).ToHashSet(StringComparer.Ordinal);
        var notes = field.Items(item =>
        {
            item.CheckObject("code", "message", "column", "estimand");
            var note = new RunIssue(SavedWord.Read<RunIssueCode>(item.Required("code")), item.Required("message").NonblankText(), isBlocking: false)
            {
                Column = item.Optional("column")?.NonblankText(),
                EstimandId = item.Optional("estimand")?.NonblankText(),
            };
            var number = note.Column is { } column ? plan.Description.Find(column) as PlanNumber : null;
            var isPossible = note.Code switch
            {
                RunIssueCode.TransformLearned => number is { IsLearned: true } && note.EstimandId is null,
                RunIssueCode.OutsideObservedRange => note.EstimandId is { } id && estimands.Contains(id) && (note.Column is null || number is not null),
                _ => false,
            };
            return isPossible ? note : throw item.Invalid("a note that a study can have under this plan");
        });

        // Every study has one of these for each input that learns from it.
        var learned = plan.Description.Inputs.OfType<PlanNumber>().Where(number => number.IsLearned).Select(number => number.Name);
        return notes.Where(note => note.Code == RunIssueCode.TransformLearned).Select(note => note.Column).SequenceEqual(learned, StringComparer.Ordinal)
            ? notes : throw field.Invalid("one note for each input that learns a center or a divisor, in the order of the plan");
    }

    private static MethodOutcome ReadOutcome(SavedField field, MethodSpec method, ulong seed)
    {
        field.CheckObject("method", "status", "reason", "effects", "details");
        var name = field.Required("method");
        if (name.Text() != method.Id)
        {
            throw SavedFileError.Load(SavedFileError.InvalidReference, $"The plan has another method at the position of {name.Path}.");
        }

        var status = SavedWord.Read<MethodStatus>(field.Required("status"));
        var reason = field.Optional("reason")?.NonblankText();
        var effects = field.Required("effects").Items(ReadEffect);
        var details = ReadDetails(field.Required("details"));
        if ((reason is not null) != (status is MethodStatus.Failed or MethodStatus.Blocked))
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

    private static ReportedEffect ReadEffect(SavedField field)
    {
        field.CheckObject("estimand", "kind", "estimate", "level", "lower", "upper", "details");
        var kind = SavedWord.Read<EstimateKind>(field.Required("kind"));
        var estimand = field.Required("estimand").NonblankText();
        var (estimate, level) = (field.Required("estimate").FiniteNumber(), field.Required("level").FiniteNumber());
        var (lower, upper) = (field.Required("lower").FiniteNumber(), field.Required("upper").FiniteNumber());
        var details = ReadDetails(field.Required("details"));
        return Valid(field, () => ReportedEffect.Create(estimand, kind, estimate, level, lower, upper, details));
    }

    private static MethodValues ReadDetails(SavedField field)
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

    private static T Valid<T>(SavedField field, Func<T> create)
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
