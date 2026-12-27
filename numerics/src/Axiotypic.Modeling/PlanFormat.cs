// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Collections.Immutable;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Modeling;

/// <summary>Writes and reads the <c>axiotypic.analysis-plan</c> format.</summary>
/// <remarks>
/// People review and publish a plan, so its file is JSON text and has none of the binary parts of a saved model. It refers
/// to an input or a key by name and not by position. See <c>docs/saved-files.md</c> for the fields.
/// </remarks>
internal static class PlanFormat
{
    private const string Content = "content";
    private const string Checksum = "sha256";

    // The only choices in version 1. The file states them so that a reader does not have to know the defaults.
    private const string Binomial = "binomial";
    private const string Logit = "logit";
    private const string Complete = "complete";
    private const string LogOddsRatio = "logOddsRatio";
    private const string FirstMinusSecond = "firstMinusSecond";
    private const string FixedProfiles = "fixedProfiles";

    private const string Mean = "mean";
    private const string SampleStandardDeviation = "sampleStandardDeviation";

    private static readonly SavedFormat s_format = new("axiotypic.analysis-plan", 1);

    // The line ending does not depend on the operating system.
    private static readonly JsonWriterOptions s_readable = SavedJson.Options with { Indented = true, NewLine = "\n" };

    public static void Save(Stream destination, AnalysisPlan plan, SavedFileLimits limits)
    {
        ArgumentNullException.ThrowIfNull(destination);
        var checksum = Hash(Encode(SavedJson.Options, writer => Write(writer, plan)).WrittenSpan);
        var text = Encode(s_readable, writer =>
        {
            writer.WriteStartObject();
            writer.WritePropertyName(Content);
            Write(writer, plan);
            writer.WriteString(Checksum, checksum);
            writer.WriteEndObject();
        });
        text.Write("\n"u8);
        try
        {
            // Read the text back with the reader's own checks, so that a plan that saves also loads.
            _ = Parse(text.WrittenSpan, limits);
        }
        catch (FormatException ex)
        {
            throw new NotSupportedException(ex.Message, ex);
        }

        destination.Write(text.WrittenSpan);
    }

    public static AnalysisPlan Load(Stream source, SavedFileLimits limits)
    {
        ArgumentNullException.ThrowIfNull(source);
        return Parse(ReadToEnd(source, MaxLength(limits)), limits);
    }

    private static int MaxLength(SavedFileLimits limits) => (int)Math.Min(limits.MaxManifestBytes, limits.MaxFileBytes);

    // A stream can give a false length or none, so enlarge the buffer only as bytes arrive.
    private static ReadOnlySpan<byte> ReadToEnd(Stream source, int maxLength)
    {
        const int Chunk = 1 << 12;
        var buffer = new ArrayBufferWriter<byte>(Chunk);
        while (source.Read(buffer.GetSpan(Chunk)) is > 0 and var count)
        {
            buffer.Advance(count);
            if (buffer.WrittenCount > maxLength)
            {
                throw TooLong();
            }
        }

        return buffer.WrittenSpan;
    }

    private static FormatException TooLong() => SavedFileError.Load(SavedFileError.LimitExceeded, "The text of the plan is too long.");

    private static ArrayBufferWriter<byte> Encode(JsonWriterOptions options, Action<Utf8JsonWriter> write)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using var writer = new Utf8JsonWriter(buffer, options);
        write(writer);
        writer.Flush();
        return buffer;
    }

    // The hash covers the text of the content, less the spaces and line endings between its parts. A tool that changes only
    // those, as Git can do with line endings, does not damage the plan. Do not write the content again to get the hash. A
    // later version of .NET can write a character directly that this one escapes, and an old plan would then seem damaged.
    private static string Hash(ReadOnlySpan<byte> content)
    {
        var parts = new ArrayBufferWriter<byte>(content.Length);
        var inText = false;
        for (var i = 0; i < content.Length; i++)
        {
            var value = content[i];
            if (inText && value == '\\')
            {
                // The next character does not end the text, even if it is a quotation mark.
                parts.Write(content.Slice(i++, 2));
                continue;
            }

            inText ^= value == '"';
            if (inText || value is not ((byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n'))
            {
                parts.Write([value]);
            }
        }

        return Convert.ToHexStringLower(SHA256.HashData(parts.WrittenSpan));
    }

    private static AnalysisPlan Parse(ReadOnlySpan<byte> text, SavedFileLimits limits)
    {
        if (text.Length > MaxLength(limits))
        {
            throw TooLong();
        }

        var root = SavedField.Parse(text, limits.MaxDepth, "$", "the plan");
        var content = root.Required(Content);
        _ = s_format.Check(content);
        root.CheckObject(Content, Checksum);
        var checksum = root.Required(Checksum).Text();
        return checksum == Hash(JsonMarshal.GetRawUtf8Value(content.Value))
            ? Read(content, limits.MaxColumns)
            : throw SavedFileError.Load(SavedFileError.Damaged, "The checksum does not match the content.");
    }

    private static void Write(Utf8JsonWriter writer, AnalysisPlan plan)
    {
        var formula = plan.Description;
        writer.WriteStartObject();
        s_format.Write(writer);
        WriteText(writer, "id", plan.Id);
        writer.WriteStartObject("response");
        writer.WriteString("family", Binomial);
        writer.WriteString("link", Logit);
        WriteCounts("successes", formula.Successes, formula.SuccessesType);
        WriteCounts("trials", formula.Trials, formula.TrialsType);
        writer.WriteEndObject();
        writer.WriteBoolean("intercept", formula.Terms[0].Left is null);
        writer.WriteStartArray("inputs");
        foreach (var predictor in formula.Predictors)
        {
            WriteInput(writer, predictor, plan.UnitOf(predictor.Name));
        }

        writer.WriteEndArray();
        writer.WriteStartArray("terms");
        foreach (var (left, right) in formula.Terms)
        {
            if (left is not null)
            {
                writer.WriteStartArray();
                writer.WriteStringValue(left);
                if (right is not null)
                {
                    writer.WriteStringValue(right);
                }

                writer.WriteEndArray();
            }
        }

        writer.WriteEndArray();
        if (plan.Sample is { } sample)
        {
            WriteSample(writer, sample);
        }

        writer.WriteStartArray("estimands");
        foreach (var quantity in plan.Estimands)
        {
            WriteEstimand(writer, quantity, formula);
        }

        writer.WriteEndArray();
        writer.WriteEndObject();

        void WriteCounts(string field, string name, Type type)
        {
            writer.WriteStartObject(field);
            WriteText(writer, "name", name);
            writer.WriteString("type", StudyColumn.Label(type));
            writer.WriteEndObject();
        }
    }

    // The JSON writer would replace half of a surrogate pair with another character.
    private static void WriteText(Utf8JsonWriter writer, string field, string text)
    {
        SavedJson.CheckText(text, $"The text of '{field}'");
        writer.WriteString(field, text);
    }

    private static void WriteInput(Utf8JsonWriter writer, PredictorDescription predictor, string? unit)
    {
        writer.WriteStartObject();
        WriteText(writer, "name", predictor.Name);
        writer.WriteString("kind", predictor.IsNumeric ? SchemaFormat.Continuous : SchemaFormat.Categorical);
        writer.WriteString("type", StudyColumn.Label(predictor.ItemType));
        if (predictor.Coding is { } coding)
        {
            var type = SavedKeyType.Of(predictor.ItemType);
            writer.WriteStartArray("keys");
            foreach (var key in predictor.Levels)
            {
                SavedJson.CheckText(key.ToString()!, $"A key of '{predictor.Name}'");
                type.WriteKey(writer, key);
            }

            writer.WriteEndArray();
            writer.WriteString("coding", SchemaFormat.NameOf(coding));
            if (predictor.Reference is { } reference)
            {
                writer.WritePropertyName("reference");
                type.WriteKey(writer, reference);
            }
        }
        else
        {
            if (unit is not null)
            {
                WriteText(writer, "unit", unit);
            }

            WriteRule("center", predictor.Center.Learn ? Mean : null, predictor.Center.Value);
            WriteRule("divisor", predictor.Scale.Learn ? SampleStandardDeviation : null,
                predictor.Scale == default ? 1 : predictor.Scale.Value);
        }

        writer.WriteEndObject();

        // A word says that each study learns the number.
        void WriteRule(string field, string? learned, double value)
        {
            if (learned is null)
            {
                SavedJson.WriteFiniteNumber(writer, field, value);
            }
            else
            {
                writer.WriteString(field, learned);
            }
        }
    }

    // The trials of a grid are always the trials of the response, so the file does not name them again.
    private static void WriteSample(Utf8JsonWriter writer, SampleRule sample)
    {
        writer.WriteStartObject("sample");
        writer.WriteString("rule", Complete);
        WriteText(writer, "idColumn", sample.KeyColumn);
        if (sample.Grid is { } grid)
        {
            writer.WriteStartObject("grid");
            writer.WriteString("group", grid.Group);
            writer.WriteString("age", grid.Age);
            writer.WriteEndObject();
        }

        writer.WriteEndObject();
    }

    private static void WriteEstimand(Utf8JsonWriter writer, Estimand quantity, FormulaDescription formula)
    {
        writer.WriteStartObject();
        WriteText(writer, "id", quantity.Id);
        writer.WriteString("kind", LogOddsRatio);
        WriteProfile("first", quantity.First);
        WriteProfile("second", quantity.Second);
        writer.WriteString("direction", FirstMinusSecond);
        writer.WriteString("population", FixedProfiles);
        writer.WriteBoolean("allowsExtrapolation", quantity.AllowsExtrapolation);
        writer.WriteEndObject();

        // The order in which the caller gave the values has no meaning, so use the order of the inputs.
        void WriteProfile(string field, Profile profile)
        {
            writer.WriteStartObject(field);
            foreach (var predictor in formula.Predictors)
            {
                writer.WritePropertyName(predictor.Name);
                var value = profile.Find(predictor.Name)!.KeyAt(0)!;
                if (predictor.IsNumeric)
                {
                    SavedNumberType.Of(predictor.ItemType).WriteValue(writer, value);
                }
                else
                {
                    SavedKeyType.Of(predictor.ItemType).WriteKey(writer, value);
                }
            }

            writer.WriteEndObject();
        }
    }

    private static AnalysisPlan Read(SavedField content, int maxColumns)
    {
        content.CheckObject("format", "version", "id", "response", "intercept", "inputs", "terms", "sample", "estimands");
        var (formula, units) = ReadFormula(content, maxColumns);
        var plan = AnalysisPlan.Create(content.Required("id").NonblankText(), formula);
        foreach (var (name, unit) in units)
        {
            plan = plan.WithUnit(name, unit);
        }

        if (content.Optional("sample") is { } sample)
        {
            plan = Build(sample, "columns that fit the formula", () => plan.WithSample(ReadSample(sample, plan.Description.Trials)));
        }

        var estimands = content.Required("estimands");
        var quantities = estimands.Items(item => ReadEstimand(item, plan.Description)).ToImmutableArray();
        return Build(estimands, "a different ID for each quantity", () => plan.WithEstimands(quantities, nameof(content)));
    }

    // The message of the inner error can repeat text from the file, so give the place instead.
    private static T Build<T>(SavedField field, string expected, Func<T> build)
    {
        try
        {
            return build();
        }
        catch (ArgumentException)
        {
            throw field.Invalid(expected);
        }
    }

    private static (RegressionFormula Formula, List<(string Name, string Unit)> Units) ReadFormula(SavedField content, int maxColumns)
    {
        var response = content.Required("response");
        response.CheckObject("family", "link", "successes", "trials");
        CheckWord(response, "family", Binomial);
        CheckWord(response, "link", Logit);
        var (successes, successesType) = ReadCounts("successes");
        var (trials, trialsType) = ReadCounts("trials");

        var intercept = content.Required("intercept").Boolean();
        var inputsField = content.Required("inputs");
        if (inputsField.Count() is 0)
        {
            throw inputsField.Invalid("at least one input");
        }

        var units = new List<(string, string)>();
        var inputs = inputsField.Items(item => ReadInput(item, units));
        var positions = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < inputs.Length; i++)
        {
            if (!positions.TryAdd(inputs[i].Name, i))
            {
                throw inputsField.Invalid("a different name for each input");
            }
        }

        if (inputs.Count(input => input.UsesIndicators) > (intercept ? 0 : 1))
        {
            throw inputsField.Invalid("at most one input with full indicators, and no intercept with it");
        }

        var terms = ReadTerms(content.Required("terms"), intercept, inputs, positions, maxColumns);
        var counts = new BinomialColumn(successes, trials, successesType.ItemType, trialsType.ItemType, frame =>
            new BinomialResponse(successesType.ReadCounts(frame, successes), trialsType.ReadCounts(frame, trials)));
        return (Build(content, "a different name for each count and input", () => counts.On(new TermSet(terms), Link.Logit)), units);

        (string Name, SavedNumberType Type) ReadCounts(string name)
        {
            var field = response.Required(name);
            field.CheckObject("name", "type");
            return (field.Required("name").NonblankText(), SavedNumberType.Find(field));
        }
    }

    private static void CheckWord(SavedField field, string name, string expected)
    {
        var word = field.Required(name);
        if (word.Text() != expected)
        {
            throw SavedFileError.Load(SavedFileError.UnknownType, $"Expected '{expected}' at {word.Path}.");
        }
    }

    private static Predictor ReadInput(SavedField field, List<(string Name, string Unit)> units)
    {
        var kind = field.Required("kind");
        switch (kind.Text())
        {
            case SchemaFormat.Categorical:
                field.CheckObject("name", "kind", "type", "keys", "coding", "reference");
                return SavedKeyType.Find(field).ReadPredictor(field.Required("name").NonblankText(), field);
            case SchemaFormat.Continuous:
                field.CheckObject("name", "kind", "type", "unit", "center", "divisor");
                var type = SavedNumberType.Find(field);
                var name = field.Required("name").NonblankText();
                if (field.Optional("unit") is { } unit)
                {
                    units.Add((name, unit.NonblankText()));
                }

                var center = field.Required("center");
                var divisor = field.Required("divisor");
                return type.CreatePredictor(name,
                    IsLearned(center, Mean) ? Center.Mean : Center.At(center.FiniteNumber()),
                    IsLearned(divisor, SampleStandardDeviation) ? Scale.SampleStandardDeviation
                        : divisor.FiniteNumber() is > 0 and var fixedDivisor ? Scale.By(fixedDivisor)
                        : throw divisor.Invalid("a positive number"));
            default:
                throw SavedFileError.Load(SavedFileError.UnknownType, $"The kind of input at {kind.Path} is unknown.");
        }

        static bool IsLearned(SavedField field, string word) => field.Value.ValueKind == JsonValueKind.String &&
            (field.Text() == word ? true : throw field.Invalid($"a finite number or '{word}'"));
    }

    private static FormulaTerm[] ReadTerms(SavedField field, bool intercept, Predictor[] inputs,
        Dictionary<string, int> positions, int maxColumns)
    {
        var terms = new List<FormulaTerm>(field.Count() + 1);
        if (intercept)
        {
            terms.Add(new FormulaTerm(null));
        }

        // Two small sets of keys can describe a very wide interaction, so compute the width before a study is bound.
        var width = (long)terms.Count;
        var mainEffects = 0;
        var pairs = new HashSet<(int, int)>();
        var index = 0;
        foreach (var element in field.Value.EnumerateArray())
        {
            var item = field.At(element, index++);
            var names = item.Items(name => name.Text());
            var found = Array.ConvertAll(names, name => positions.GetValueOrDefault(name, -1));
            if (found.Length is not (1 or 2) || found.Contains(-1))
            {
                throw item.Invalid("the names of one or two inputs");
            }

            var left = found[0];
            if (found.Length == 1)
            {
                // The formula takes its inputs from these terms, so another order would not give the same plan.
                if (left != mainEffects++)
                {
                    throw item.Invalid("one term for each input, in the order of the inputs");
                }

                terms.Add(new FormulaTerm(inputs[left]));
                width += Width(inputs[left]);
            }
            else
            {
                var right = found[1];
                if (left == right || pairs.Contains((right, left)) || !pairs.Add((left, right)))
                {
                    throw item.Invalid("a term that does not repeat an input or another term");
                }

                if (inputs[left].UsesIndicators || inputs[right].UsesIndicators)
                {
                    throw item.Invalid("an interaction without full indicators");
                }

                terms.Add(new FormulaTerm(inputs[left], inputs[right]));
                width += (long)Width(inputs[left]) * Width(inputs[right]);
            }

            if (width > maxColumns)
            {
                throw SavedFileError.Load(SavedFileError.LimitExceeded, $"The terms at {field.Path} go over the limit on columns.");
            }
        }

        return mainEffects == inputs.Length
            ? [.. terms]
            : throw SavedFileError.Load(SavedFileError.DimensionMismatch, $"Every input needs its own term at {field.Path}.");

        static int Width(Predictor input) => input.Levels is not { } keys ? 1 : keys.Length - (input.UsesIndicators ? 0 : 1);
    }

    private static SampleRule ReadSample(SavedField field, string trials)
    {
        field.CheckObject("rule", "idColumn", "grid");
        CheckWord(field, "rule", Complete);
        var rule = SampleRule.RequireComplete(field.Required("idColumn").NonblankText());
        if (field.Optional("grid") is not { } grid)
        {
            return rule;
        }

        grid.CheckObject("group", "age");
        return rule.RequireBinomialGrid(grid.Required("group").NonblankText(), grid.Required("age").NonblankText(), trials);
    }

    private static Estimand ReadEstimand(SavedField field, FormulaDescription formula)
    {
        field.CheckObject("id", "kind", "first", "second", "direction", "population", "allowsExtrapolation");
        CheckWord(field, "kind", LogOddsRatio);
        CheckWord(field, "direction", FirstMinusSecond);
        CheckWord(field, "population", FixedProfiles);
        var id = field.Required("id").NonblankText();
        var first = ReadProfile(field.Required("first"), formula);
        var second = ReadProfile(field.Required("second"), formula);
        var allows = field.Required("allowsExtrapolation").Boolean();
        var quantity = Build(field, "two profiles that differ", () => Estimand.LogOddsRatio(id, first, second));
        return allows ? quantity.AllowExtrapolation() : quantity;
    }

    private static Profile ReadProfile(SavedField field, FormulaDescription formula)
    {
        // The values can be in any order. Each one names its input, so look it up only once.
        var values = new Dictionary<string, StudyColumn>(StringComparer.Ordinal);
        foreach (var (name, value) in field.Members())
        {
            if (formula.Find(name) is not { } predictor)
            {
                throw SavedFileError.Load(SavedFileError.UnknownField, $"The formula has no input for a value at {field.Path}.");
            }

            StudyColumn column;
            if (predictor.IsNumeric)
            {
                column = SavedNumberType.Of(predictor.ItemType).ReadValue(predictor.Name, value);
            }
            else
            {
                column = SavedKeyType.Of(predictor.ItemType).ReadKey(predictor.Name, value);
                if (!predictor.HasLevel(column.KeyAt(0)!))
                {
                    throw value.Invalid("one of the keys of the input");
                }
            }

            if (!values.TryAdd(predictor.Name, column))
            {
                throw SavedFileError.Load(SavedFileError.RepeatedField, $"The profile at {field.Path} repeats an input.");
            }
        }

        return values.Count == formula.Predictors.Length
            ? new Profile([.. formula.Predictors.Select(predictor => values[predictor.Name])])
            : throw SavedFileError.Load(SavedFileError.MissingField, $"The profile at {field.Path} needs a value for each input.");
    }
}
