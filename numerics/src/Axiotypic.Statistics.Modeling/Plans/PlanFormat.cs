// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Text.Json;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>Writes and reads the <c>axiotypic.analysis-plan</c> format, which is one JSON object in UTF-8.</summary>
/// <remarks>
/// A standalone plan needs no binary arrays. Its file is plain JSON so that people can read and compare it.
/// </remarks>
internal static class PlanFormat
{
    private const string Binomial = "binomial";
    private const string Logit = "logit";
    private const string LogOddsRatio = "logOddsRatio";
    private const string UnknownStreams = "unknown";

    private static readonly SavedFormat s_format = new("axiotypic.analysis-plan", 2);

    private static readonly SavedFormat s_populationFormat = new("axiotypic.analysis-plan", 3);

    // Only a method with code of its own needs this version, so an earlier library can still read every other plan.
    private static readonly SavedFormat s_codeFormat = new("axiotypic.analysis-plan", 4);

    // The same bytes on every system, so the line ends do not depend on it.
    public static JsonWriterOptions Options { get; } = SavedJson.Options with { Indented = true, IndentSize = 2, NewLine = "\n" };

    /// <summary>Rejects a column name that the file cannot hold exactly.</summary>
    /// <exception cref="NotSupportedException">A name has an unpaired surrogate, or a type of counts has no saved form.</exception>
    public static void CheckNames(PlanFormula formula)
    {
        foreach (var name in formula.Inputs.Select(input => input.Name)
            .Append(formula.Response.Successes.Name).Append(formula.Response.Trials.Name))
        {
            SavedJson.CheckText(name, "The name of a column");
        }

        _ = formula.Response.Successes.SavedType;
        _ = formula.Response.Trials.SavedType;
    }

    public static void Save(Stream destination, AnalysisPlan plan, SavedFileLimits limits)
    {
        ArgumentNullException.ThrowIfNull(destination);
        destination.Write(Encode(plan, limits).Span);
    }

    /// <summary>Gets the same checked bytes for standalone plans and plans embedded in run records.</summary>
    public static ReadOnlyMemory<byte> Encode(AnalysisPlan plan, SavedFileLimits limits)
    {
        var text = WriteText(writer => Write(writer, plan), Options);
        try
        {
            // Read it back with the reader's own checks, so that a file that saves also loads.
            _ = Load(text.WrittenSpan, limits);
            return text.WrittenMemory;
        }
        catch (FormatException exception)
        {
            throw new NotSupportedException(exception.Message, exception);
        }
    }

    /// <summary>Gets the content of the plan's file with no space between its parts, for a comparison.</summary>
    public static JsonDocument Parse(AnalysisPlan plan) =>
        JsonDocument.Parse(WriteText(writer => Write(writer, plan), SavedJson.Options).WrittenMemory);

    /// <summary>Gets the text of a file that is only JSON, which ends with a line feed.</summary>
    public static ArrayBufferWriter<byte> WriteText(Action<Utf8JsonWriter> write, JsonWriterOptions options)
    {
        var text = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(text, options))
        {
            write(writer);
        }

        text.Write("\n"u8);
        return text;
    }

    public static AnalysisPlan Load(Stream source, SavedFileLimits limits) => Read(ReadText(source, limits, "plan").Span, limits);

    /// <summary>Reads a file that is only JSON to its end, and stops at the limit on its length.</summary>
    /// <param name="source">The stream, at the start of the file.</param>
    /// <param name="limits">The limits that the file must meet.</param>
    /// <param name="name">What the file holds, for an error.</param>
    /// <exception cref="FormatException">The file is too long.</exception>
    public static ReadOnlyMemory<byte> ReadText(Stream source, SavedFileLimits limits, string name)
    {
        ArgumentNullException.ThrowIfNull(source);
        var limit = (int)Math.Min(limits.MaxManifestBytes, limits.MaxFileBytes);
        var buffer = new byte[Math.Min(4096, limit)];
        var length = 0;
        while (length < limit)
        {
            if (length == buffer.Length)
            {
                Array.Resize(ref buffer, (int)Math.Min(limit, 2L * length));
            }

            var count = source.Read(buffer, length, buffer.Length - length);
            if (count == 0)
            {
                return buffer.AsMemory(0, length);
            }

            length += count;
        }

        // A read into an empty span cannot distinguish an exact fit from a longer stream.
        return source.ReadByte() < 0 ? buffer : throw TooLong(name);
    }

    /// <summary>Reads a plan that is in memory already, and checks its length first.</summary>
    /// <exception cref="FormatException">The text is not a valid plan, or exceeds a limit.</exception>
    public static AnalysisPlan Load(ReadOnlySpan<byte> text, SavedFileLimits limits)
    {
        return text.Length > limits.MaxManifestBytes || text.Length > limits.MaxFileBytes
            ? throw TooLong("plan") : Read(text, limits);
    }

    public static FormatException TooLong(string name) => SavedFileError.Load(SavedFileError.LimitExceeded, $"The {name} is too long.");

    /// <summary>Writes a plan as one JSON object, in a file of its own or as a part of another file.</summary>
    public static void Write(Utf8JsonWriter writer, AnalysisPlan plan)
    {
        var formula = plan.Description;
        writer.WriteStartObject();
        (HasCode(plan) ? s_codeFormat : plan.Population is null ? s_format : s_populationFormat).Write(writer);
        writer.WriteString("id", plan.Id);

        writer.WriteStartObject("response");
        writer.WriteString("family", Binomial);
        writer.WriteString("link", Logit);
        WriteCounts("successes", formula.Response.Successes);
        WriteCounts("trials", formula.Response.Trials);
        writer.WriteEndObject();

        writer.WriteBoolean("intercept", formula.HasIntercept);
        writer.WriteStartArray("inputs");
        foreach (var input in formula.Inputs)
        {
            input.Write(writer);
        }

        writer.WriteEndArray();
        writer.WriteStartArray("terms");
        foreach (var (left, right) in formula.Terms)
        {
            writer.WriteStartArray();
            writer.WriteStringValue(left);
            if (right is not null)
            {
                writer.WriteStringValue(right);
            }

            writer.WriteEndArray();
        }

        writer.WriteEndArray();
        writer.WriteStartArray("units");
        foreach (var (column, unit) in plan.Units)
        {
            writer.WriteStartObject();
            writer.WriteString("column", column);
            writer.WriteString("unit", unit);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        if (plan.Sample is { } sample)
        {
            writer.WriteStartObject("sample");
            writer.WriteString("key", sample.KeyColumn);
            if (sample.GroupColumn is not null)
            {
                writer.WriteStartObject("grid");
                writer.WriteString("group", sample.GroupColumn);
                writer.WriteString("value", sample.ValueColumn);
                writer.WriteString("trials", sample.TrialsColumn);
                writer.WriteEndObject();
            }

            writer.WriteEndObject();
        }

        writer.WriteStartArray("estimands");
        foreach (var estimand in plan.Estimands)
        {
            writer.WriteStartObject();
            writer.WriteString("id", estimand.Id);
            writer.WriteString("kind", LogOddsRatio);
            WriteProfile("first", estimand.First);
            WriteProfile("second", estimand.Second);
            writer.WriteBoolean("allowExtrapolation", estimand.AllowsExtrapolation);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteStartArray("methods");
        foreach (var method in plan.Methods)
        {
            WriteMethod(method);
        }

        writer.WriteEndArray();
        if (plan.Population is { } population)
        {
            writer.WriteStartObject("population");
            writer.WriteString("id", population.Id);
            writer.WriteString("source", population.Source);
            writer.WriteString("unit", population.Unit);
            writer.WriteString("prediction", SavedWord.Of(population.Prediction));
            writer.WriteBoolean("allowExtrapolation", population.AllowsExtrapolation);
            writer.WriteStartArray("cells");
            foreach (var cell in population.Cells)
            {
                writer.WriteStartObject();
                WriteProfile("profile", cell.Profile);
                writer.WriteNumber("trials", cell.Trials);
                writer.WriteString("group", SavedWord.Of(cell.Group));
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        writer.WriteEndObject();

        void WriteCounts(string role, CountColumn column)
        {
            writer.WriteStartObject(role);
            writer.WriteString("name", column.Name);
            writer.WriteString("type", column.SavedType.Name);
            writer.WriteEndObject();
        }

        void WriteProfile(string position, Profile profile)
        {
            writer.WriteStartObject(position);
            foreach (var input in formula.Inputs)
            {
                input.WriteValue(writer, profile.Find(input.Name)!);
            }

            writer.WriteEndObject();
        }

        void WriteMethod(MethodSpec method)
        {
            writer.WriteStartObject();
            writer.WriteString("id", method.Id);
            writer.WriteString("kind", method.Kind);
            writer.WriteNumber("version", method.Version);
            writer.WriteStartArray("estimands");
            foreach (var estimand in method.EstimandIds)
            {
                writer.WriteStringValue(estimand);
            }

            writer.WriteEndArray();
            writer.WriteStartObject("settings");
            foreach (var (name, value) in method.Settings.Items)
            {
                writer.WritePropertyName(name);
                WriteMethodValue(writer, value);
            }

            writer.WriteEndObject();
            if (method.Code is { } code)
            {
                writer.WriteStartObject("code");
                writer.WriteString("source", code.Source);
                writer.WriteString("revision", code.Revision);
                writer.WriteString("entryPoint", code.EntryPoint);
                writer.WriteEndObject();
            }

            if (method.Streams is { } streams)
            {
                writer.WriteStartObject("streams");
                writer.WriteString("scheme", streams.Scheme);
                writer.WriteString("operation", SavedWord.Of(streams.Operation));
                writer.WriteNumber("count", streams.Count);
                writer.WriteEndObject();
            }
            else if (method.IsRandomized)
            {
                writer.WriteString("streams", UnknownStreams);
            }

            writer.WriteEndObject();
        }
    }

    /// <summary>Writes one of <see cref="MethodValues.Items"/>.</summary>
    public static void WriteMethodValue(Utf8JsonWriter writer, object value)
    {
        switch (value)
        {
            case double number:
                writer.WriteNumberValue(number);
                break;
            case bool truth:
                writer.WriteBooleanValue(truth);
                break;
            default:
                writer.WriteStringValue((string)value);
                break;
        }
    }

    /// <summary>Adds a value from a file, and refuses a second one with the same name.</summary>
    public static MethodValues ReadMethodValue(MethodValues values, string name, SavedField field) =>
        values.Contains(name) ? throw SavedFileError.Load(SavedFileError.RepeatedField, $"A value has the name of an earlier one at {field.Path}.")
        : field.Value.ValueKind switch
        {
            JsonValueKind.Number => values.With(name, field.FiniteNumber()),
            JsonValueKind.True or JsonValueKind.False => values.With(name, field.Boolean()),
            JsonValueKind.String => values.With(name, field.NonblankText()),
            _ => throw field.Invalid("a number, text, true or false"),
        };

    private static AnalysisPlan Read(ReadOnlySpan<byte> text, SavedFileLimits limits) =>
        Read(SavedField.Parse(text, limits.MaxDepth, "$", "the plan"), limits);

    /// <summary>Reads a plan from its JSON object, which can be a part of another file.</summary>
    public static AnalysisPlan Read(SavedField root, SavedFileLimits limits)
    {
        var version = s_codeFormat.Check(root);
        if (version == 1)
        {
            root.CheckObject("format", "version", "id", "response", "intercept", "inputs", "terms", "units", "sample", "estimands");
        }
        else if (version == 2)
        {
            root.CheckObject("format", "version", "id", "response", "intercept", "inputs", "terms", "units", "sample", "estimands", "methods");
        }
        else
        {
            root.CheckObject("format", "version", "id", "response", "intercept", "inputs", "terms", "units", "sample", "estimands",
                "methods", "population");
        }

        var id = root.Required("id");
        var name = id.NonblankText();
        var plan = ReadFormula(root, name, limits.MaxColumns);
        foreach (var unit in root.Required("units").Items(item => item))
        {
            unit.CheckObject("column", "unit");
            var (column, text1) = (unit.Required("column").Text(), unit.Required("unit").NonblankText());
            plan = Valid(unit, () => plan.WithUnit(column, text1));
        }

        if (root.Optional("sample") is { } sample)
        {
            var rule = ReadSample(sample);
            plan = Valid(sample, () => plan.WithSample(rule));
        }

        // Add them all at once. A copy of the plan for each one would take time that grows with the square of their number.
        var ids = new HashSet<string>(StringComparer.Ordinal);
        plan = plan.WithChecked(root.Required("estimands").Items(item =>
        {
            var estimand = ReadEstimand(item, plan.Description);
            return Valid(item, () => plan.CheckEstimand(estimand, ids.Add(estimand.Id)));
        }));
        if (version == 1)
        {
            return plan;
        }

        var methodsField = root.Required("methods");
        var methodIds = new HashSet<string>(StringComparer.Ordinal);
        plan = plan.WithChecked(methodsField.Items(item =>
        {
            var method = ReadMethod(item, canHaveCode: version == 4);
            return Valid(item, () => AnalysisPlan.CheckMethod(method, methodIds.Add(method.Id), ids.Contains));
        }));
        if (version == 4 && !HasCode(plan))
        {
            throw methodsField.Invalid("a method with code of its own, or version 2 or 3 of the format");
        }

        if (version == 3 || root.Optional("population") is not null)
        {
            var field = root.Required("population");
            var population = ReadPopulation(field, plan.Description);
            plan = Valid(field, () => plan.WithPopulation(population));
        }

        return plan;
    }

    private static bool HasCode(AnalysisPlan plan) => plan.Methods.Any(method => method.Code is not null);

    private static PopulationTarget ReadPopulation(SavedField field, PlanFormula formula)
    {
        field.CheckObject("id", "source", "unit", "prediction", "allowExtrapolation", "cells");
        var id = field.Required("id").NonblankText();
        var source = field.Required("source").NonblankText();
        var unit = field.Required("unit").NonblankText();
        var prediction = SavedWord.Read<PopulationPrediction>(field.Required("prediction"));
        var allow = field.Required("allowExtrapolation").Boolean();
        var cells = field.Required("cells").Items(item =>
        {
            item.CheckObject("profile", "trials", "group");
            var profile = ReadProfile(item.Required("profile"), formula);
            var trials = item.Required("trials").Integer<int>();
            var group = SavedWord.Read<PopulationGroup>(item.Required("group"));
            return Valid(item, () => new PopulationCell(profile, trials, group));
        });
        var population = Valid(field, () => PopulationTarget.Create(id, source, unit, prediction, cells));
        return allow ? population.AllowExtrapolation() : population;
    }

    private static AnalysisPlan ReadFormula(SavedField root, string id, int maxColumns)
    {
        var response = root.Required("response");
        response.CheckObject("family", "link", "successes", "trials");
        RequireWord(response.Required("family"), Binomial);
        RequireWord(response.Required("link"), Logit);
        var columns = new BinomialColumns(ReadCounts("successes"), ReadCounts("trials"));

        var intercept = root.Required("intercept").Boolean();
        var inputsField = root.Required("inputs");
        var inputs = inputsField.Items(item =>
        {
            var kind = item.Required("kind");
            return kind.Text() switch
            {
                SchemaFormat.Continuous => PlanNumber.Read(item),
                SchemaFormat.Categorical => SavedKeyType.ReadPlanInput(item),
                _ => throw SavedFileError.Load(SavedFileError.UnknownType, $"The kind of input at {kind.Path} is unknown."),
            };
        });
        var names = inputs.Select(input => input.Name).ToHashSet(StringComparer.Ordinal);
        if (names.Count != inputs.Length)
        {
            throw inputsField.Invalid("a different name for each input");
        }

        var termsField = root.Required("terms");
        var terms = termsField.Items(item => item.Count() switch
        {
            1 => new PlanTerm(ReadName(item.At(0))),
            2 => new PlanTerm(ReadName(item.At(0)), ReadName(item.At(1))),
            _ => throw item.Invalid("one or two inputs"),
        });

        // Two small sets of keys can describe a very wide interaction. Find the width before anything is built from it.
        var description = new PlanFormula(columns, intercept, inputs, terms);
        if (description.IsWiderThan(maxColumns))
        {
            throw SavedFileError.Load(SavedFileError.LimitExceeded, $"The terms at {termsField.Path} go over the limit on columns.");
        }

        // The rules for formulas order the inputs by their main effects and drop a repeated term. A file must already have
        // that form, so that one plan has one file.
        var formula = Valid(termsField, description.Declare);
        var plan = Valid(termsField, () => AnalysisPlan.Create(id, formula));
        var again = plan.Description;
        return again.Terms.SequenceEqual(terms) && again.Inputs.Select(input => input.Name).SequenceEqual(inputs.Select(input => input.Name))
            ? plan
            : throw termsField.Invalid("every input once as a main effect, in the order of the inputs, and no repeated interaction");

        CountColumn ReadCounts(string role)
        {
            var field = response.Required(role);
            field.CheckObject("name", "type");
            return SavedNumberType.Find(field.Required("type")).CreateCounts(field.Required("name").NonblankText(), role);
        }

        string ReadName(SavedField field) => field.Text() is var name && names.Contains(name)
            ? name : throw SavedFileError.Load(SavedFileError.InvalidReference, $"No input has the name at {field.Path}.");
    }

    private static SampleRule ReadSample(SavedField field)
    {
        field.CheckObject("key", "grid");
        var key = field.Required("key").NonblankText();
        var rule = Valid(field, () => SampleRule.RequireComplete(key));
        if (field.Optional("grid") is not { } grid)
        {
            return rule;
        }

        grid.CheckObject("group", "value", "trials");
        var (group, value, trials) = (grid.Required("group").NonblankText(), grid.Required("value").NonblankText(),
            grid.Required("trials").NonblankText());
        return Valid(grid, () => rule.RequireBinomialGrid(group, value, trials));
    }

    private static Estimand ReadEstimand(SavedField field, PlanFormula formula)
    {
        field.CheckObject("id", "kind", "first", "second", "allowExtrapolation");
        RequireWord(field.Required("kind"), LogOddsRatio);
        var id = field.Required("id").NonblankText();
        var first = ReadProfile(field.Required("first"), formula);
        var second = ReadProfile(field.Required("second"), formula);
        var allow = field.Required("allowExtrapolation").Boolean();
        var estimand = Valid(field, () => Estimand.LogOddsRatio(id, first, second));
        return allow ? estimand.AllowExtrapolation() : estimand;
    }

    private static Profile ReadProfile(SavedField place, PlanFormula formula)
    {
        var profile = Profile.Empty;
        foreach (var (name, value) in place.Members())
        {
            if (formula.Find(name) is not { } input)
            {
                throw SavedFileError.Load(SavedFileError.UnknownField, $"The formula has no input for a value at {place.Path}.");
            }

            profile = profile.Find(name) is null ? profile.With(name, input.ReadValue(value))
                : throw SavedFileError.Load(SavedFileError.RepeatedField, $"An input has two values at {place.Path}.");
        }

        return profile;
    }

    private static MethodSpec ReadMethod(SavedField field, bool canHaveCode)
    {
        string[] names = ["id", "kind", "version", "estimands", "settings", "streams"];
        field.CheckObject(canHaveCode ? [.. names, "code"] : names);
        var (id, kind) = (field.Required("id").NonblankText(), field.Required("kind").NonblankText());
        var version = field.Required("version").Integer<int>();
        var estimands = field.Required("estimands").Items(item => item.NonblankText());
        var settings = MethodValues.Empty;
        foreach (var (name, value) in field.Required("settings").Members())
        {
            settings = string.IsNullOrWhiteSpace(name) ? throw field.Required("settings").Invalid("a name for each setting")
                : ReadMethodValue(settings, name, value);
        }

        var method = Valid(field, () => MethodSpec.Create(id, kind, version, estimands).WithSettings(settings));
        if (field.Optional("code") is { } codeField)
        {
            codeField.CheckObject("source", "revision", "entryPoint");
            var (source, revision, entryPoint) = (codeField.Required("source").NonblankText(), codeField.Required("revision").NonblankText(),
                codeField.Required("entryPoint").NonblankText());
            method = Valid(codeField, () => method.WithCode(MethodCode.Create(source, revision, entryPoint)));
        }

        if (field.Optional("streams") is not { } streams)
        {
            return method;
        }

        if (streams.Value.ValueKind == JsonValueKind.String)
        {
            RequireWord(streams, UnknownStreams);
            return method.WithUnknownStreams();
        }

        streams.CheckObject("scheme", "operation", "count");
        RequireWord(streams.Required("scheme"), PhiloxStreams.Scheme);
        var operation = SavedWord.Read<RandomStreamOperation>(streams.Required("operation"));
        var count = streams.Required("count").Integer<long>();
        return Valid(streams, () => method.WithStreams(operation, count));
    }

    private static void RequireWord(SavedField field, string word)
    {
        if (field.Text() != word)
        {
            throw SavedFileError.Load(SavedFileError.UnknownType, $"Expected \"{word}\" at {field.Path}.");
        }
    }

    // The public members check a plan as it is built, and loading uses the same ones. Their messages can quote the file, so
    // give the place instead.
    private static T Valid<T>(SavedField field, Func<T> create)
    {
        try
        {
            return create();
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or NotSupportedException)
        {
            throw field.Invalid("a valid part of a plan");
        }
    }
}
