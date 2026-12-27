// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Modeling;

/// <summary>Writes and reads the <c>axiotypic.design-schema</c> format, alone or inside the file of another library.</summary>
/// <remarks>
/// A schema has no arrays, so it can be a value at any place in another manifest. The library that embeds one calls
/// <see cref="Check"/> before it starts to save, <see cref="Write"/> for the value, and <see cref="Read"/> to load it.
/// </remarks>
internal static class SchemaFormat
{
    public const string Continuous = "continuous";
    public const string Categorical = "categorical";
    public const string Treatment = "treatment";
    public const string Sum = "sum";
    public const string Indicators = "indicators";

    private const string Unstructured = "unstructured";
    private const string Diagonal = "diagonal";

    private static readonly SavedFormat s_format = new("axiotypic.design-schema", 1);

    public static string NameOf(CodingKind coding) => coding switch
    {
        CodingKind.Treatment => Treatment,
        CodingKind.Sum => Sum,
        CodingKind.Indicators => Indicators,
        _ => throw SavedFileError.Save(SavedFileError.UnknownType, "A coding cannot be saved."),
    };

    /// <summary>Saves a schema alone.</summary>
    public static void Save(Stream destination, ModelSchema schema, SavedFileLimits limits)
    {
        ArgumentNullException.ThrowIfNull(destination);
        Check(schema, limits);
        SavedFile.Write(destination, s_format, SavedTrainingData.None, writer => Write(writer, schema), [], limits);
    }

    /// <summary>Loads a schema that was saved alone.</summary>
    public static ModelSchema Load(Stream source, SavedFileLimits limits)
    {
        var file = SavedFile.Read(source, s_format, limits);
        return file.TrainingData == SavedTrainingData.None
            ? Read(file.Content, limits.MaxColumns)
            : throw SavedFileError.Load(SavedFileError.InvalidValue, "A schema holds no training data, but this file says that it does.");
    }

    /// <summary>Checks that a schema has a saved form, before the caller writes any part of a file.</summary>
    /// <exception cref="NotSupportedException">A type, a comparer, a name or the number of columns cannot be saved.</exception>
    public static void Check(ModelSchema schema, SavedFileLimits limits)
    {
        foreach (var design in LocalDesigns(schema).Prepend(schema.Population))
        {
            if (design is null)
            {
                continue;
            }

            if (design.ColumnCount > limits.MaxColumns)
            {
                throw SavedFileError.Save(SavedFileError.LimitExceeded, "The design has too many columns.");
            }

            foreach (var input in design.Inputs)
            {
                SavedJson.CheckText(input.Name, "The name of an input");
                input.CheckSaved();
            }

            foreach (var column in design.Columns)
            {
                SavedJson.CheckText(column.DisplayName, "The name of a column");
            }
        }

        foreach (var group in schema.Groups)
        {
            SavedJson.CheckText(group.Name, "The name of a group");
            group.CheckSaved();
        }

        if (FindConflict(schema, limits.MaxColumns) is var (word, message))
        {
            throw SavedFileError.Save(word, message);
        }
    }

    /// <summary>Writes a schema as one JSON object. Call <see cref="Check"/> first.</summary>
    public static void Write(Utf8JsonWriter writer, ModelSchema schema)
    {
        writer.WriteStartObject();
        s_format.Write(writer);
        WriteDesign(writer, schema.Population);
        if (schema.Groups.Count != 0)
        {
            writer.WriteStartArray("groups");
            foreach (var group in schema.Groups)
            {
                group.Write(writer);
            }

            writer.WriteEndArray();
        }

        if (schema.Varying.Count != 0)
        {
            WriteVarying(writer, schema);
        }

        writer.WriteEndObject();
    }

    /// <summary>Reads a schema from its place in a manifest, and checks all of it.</summary>
    /// <param name="field">The place of the schema.</param>
    /// <param name="maxColumns">The limit on columns. A file with several schemas can lower it after each one.</param>
    /// <exception cref="FormatException">The schema is unknown, inconsistent or larger than a limit.</exception>
    public static ModelSchema Read(SavedField field, int maxColumns)
    {
        _ = s_format.Check(field);
        field.CheckObject("format", "version", "intercept", "inputs", "terms", "columns", "groups", "designs", "varying");
        var population = ReadDesign(field, maxColumns);
        var groups = ReadList(field, "groups", SavedKeyType.ReadGroup);
        if (groups.DistinctBy(group => group.Name).Count() != groups.Length)
        {
            throw field.Required("groups").Invalid("a different name for each group");
        }

        var schema = new ModelSchema(population, groups, ReadVarying(field, population, groups, maxColumns));
        if (population is null && groups.Length == 0)
        {
            throw field.Invalid("columns or groups");
        }

        return FindConflict(schema, maxColumns) is var (word, message) ? throw SavedFileError.Load(word, message) : schema;
    }

    private static void WriteDesign(Utf8JsonWriter writer, DesignSchema? design)
    {
        writer.WriteBoolean("intercept", design?.Terms[0].Kind == TermKind.Intercept);
        writer.WriteStartArray("inputs");
        var positions = new Dictionary<DesignInput, int>();
        foreach (var input in design?.Inputs ?? [])
        {
            positions.Add(input, positions.Count);
            input.Write(writer);
        }

        writer.WriteEndArray();
        writer.WriteStartArray("terms");
        foreach (var term in design?.Terms ?? [])
        {
            if (term.Kind == TermKind.Intercept)
            {
                continue;
            }

            writer.WriteStartArray();
            foreach (var input in term.Inputs)
            {
                writer.WriteNumberValue(positions[input]);
            }

            writer.WriteEndArray();
        }

        writer.WriteEndArray();
        writer.WriteStartArray("columns");
        foreach (var column in design?.Columns ?? [])
        {
            writer.WriteStringValue(column.DisplayName);
        }

        writer.WriteEndArray();
    }

    // Several blocks can share one design, and a block can use the population design. Libraries compare these objects
    // by identity, so the file holds each one once.
    private static void WriteVarying(Utf8JsonWriter writer, ModelSchema schema)
    {
        var designs = LocalDesigns(schema);
        var positions = new Dictionary<DesignSchema, int>();
        if (designs.Length != 0)
        {
            writer.WriteStartArray("designs");
            foreach (var design in designs)
            {
                positions.Add(design, positions.Count);
                writer.WriteStartObject();
                WriteDesign(writer, design);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        }

        var groups = schema.Groups.Index().ToDictionary(item => item.Item, item => item.Index);
        writer.WriteStartArray("varying");
        foreach (var block in schema.Varying)
        {
            writer.WriteStartObject();
            writer.WriteNumber("group", groups[block.Groups]);
            if (block.Design != schema.Population)
            {
                writer.WriteNumber("design", positions[block.Design]);
            }

            writer.WriteString("covariance", block.Covariance switch
            {
                Covariance.Unstructured => Unstructured,
                Covariance.Diagonal => Diagonal,
                _ => throw SavedFileError.Save(SavedFileError.UnknownType, "A covariance structure cannot be saved."),
            });
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    private static DesignSchema[] LocalDesigns(ModelSchema schema) =>
        [.. schema.Varying.Select(block => block.Design).Where(design => design != schema.Population).Distinct()];

    /// <summary>Reads the four fields of a design, or returns null if it has no columns.</summary>
    private static DesignSchema? ReadDesign(SavedField field, int maxColumns)
    {
        var intercept = field.Required("intercept").Boolean();
        var inputsField = field.Required("inputs");
        var termsField = field.Required("terms");
        var columnsField = field.Required("columns");
        var columns = columnsField.Count();
        if (columns > maxColumns || inputsField.Count() > maxColumns)
        {
            throw SavedFileError.Load(SavedFileError.LimitExceeded, $"The design at {field.Path} goes over the limit on columns.");
        }

        var inputs = ReadInputs(inputsField, intercept);
        var terms = ReadTerms(termsField, inputs);

        // Two small sets of keys can describe a very wide interaction. Compute the width before building any column.
        var width = intercept ? 1L : 0;
        foreach (var (left, right) in terms)
        {
            width += (long)inputs[left].ColumnCount * (right < 0 ? 1 : inputs[right].ColumnCount);
            if (width > maxColumns)
            {
                throw SavedFileError.Load(SavedFileError.LimitExceeded, $"The design at {field.Path} goes over the limit on columns.");
            }
        }

        if (width != columns)
        {
            throw SavedFileError.Load(SavedFileError.DimensionMismatch,
                $"The terms and the names at {columnsField.Path} give different numbers of columns.");
        }

        if (columns == 0)
        {
            return null;
        }

        var names = columnsField.Items(item => item.NonblankText());
        return new DesignSchema(inputs, intercept, terms, names);
    }

    private static DesignInput[] ReadInputs(SavedField field, bool intercept)
    {
        var inputs = field.Items(item =>
        {
            var kind = item.Required("kind");
            return kind.Text() switch
            {
                Continuous => SavedNumberType.Read(item),
                Categorical => SavedKeyType.ReadInput(item),
                _ => throw SavedFileError.Load(SavedFileError.UnknownType, $"The kind of input at {kind.Path} is unknown."),
            };
        });
        if (inputs.DistinctBy(input => input.Name).Count() != inputs.Length)
        {
            throw field.Invalid("a different name for each input");
        }

        // The builder has the same rule, so no design that it makes fails here. Its rule for a category with no chosen
        // coding does not apply, because a file states every coding.
        return inputs.Count(input => input.UsesIndicators) <= (intercept ? 0 : 1)
            ? inputs
            : throw field.Invalid("at most one input with full indicators, and no intercept with it");
    }

    private static List<(int Left, int Right)> ReadTerms(SavedField field, DesignInput[] inputs)
    {
        var terms = new List<(int Left, int Right)>(field.Count());
        var seen = new HashSet<(int Left, int Right)>();
        var index = 0;
        foreach (var element in field.Value.EnumerateArray())
        {
            var item = field.At(element, index++);
            var count = item.Count();
            if (count is not (1 or 2))
            {
                throw item.Invalid("one or two inputs");
            }

            var left = ReadPosition(item.At(0), inputs.Length);
            var right = count == 1 ? -1 : ReadPosition(item.At(1), inputs.Length);
            if (left == right || seen.Contains((right, left)) || !seen.Add((left, right)))
            {
                throw item.Invalid("a term that does not repeat an input or another term");
            }

            if (right >= 0 && (inputs[left].UsesIndicators || inputs[right].UsesIndicators))
            {
                throw item.Invalid("an interaction without full indicators");
            }

            terms.Add((left, right));
        }

        return terms.Count(term => term.Right < 0) == inputs.Length
            ? terms
            : throw SavedFileError.Load(SavedFileError.DimensionMismatch, $"Every input needs its own term at {field.Path}.");
    }

    private static VaryingSchema[] ReadVarying(SavedField field, DesignSchema? population, GroupIndex[] groups,
        int maxColumns)
    {
        // Each design needs a block, so the limit on the total width of the blocks also applies to the designs. Check it
        // before each design is built.
        var columnsLeft = maxColumns;
        var designs = ReadList(field, "designs", item =>
        {
            item.CheckObject("intercept", "inputs", "terms", "columns");
            var design = ReadDesign(item, columnsLeft) ?? throw item.Invalid("a design with columns");
            columnsLeft -= design.ColumnCount;
            return design;
        });
        var used = new bool[designs.Length];
        var varying = ReadList(field, "varying", item =>
        {
            item.CheckObject("group", "design", "covariance");
            var group = groups[ReadPosition(item.Required("group"), groups.Length)];
            var design = population;
            if (item.Optional("design") is { } reference)
            {
                var position = ReadPosition(reference, designs.Length);
                used[position] = true;
                design = designs[position];
            }

            if (design is null)
            {
                throw SavedFileError.Load(SavedFileError.MissingField, $"No population design can replace the one missing at {item.Path}.");
            }

            var covariance = item.Required("covariance");
            return new VaryingSchema(group, design, covariance.Text() switch
            {
                Unstructured => Covariance.Unstructured,
                Diagonal => Covariance.Diagonal,
                _ => throw SavedFileError.Load(SavedFileError.UnknownType, $"The covariance at {covariance.Path} is unknown."),
            });
        });
        return Array.TrueForAll(used, value => value)
            ? varying
            : throw field.Required("designs").Invalid("designs that a varying block uses");
    }

    /// <summary>Finds a varying block that no regression specification accepts.</summary>
    private static (string Word, string Message)? FindConflict(ModelSchema schema, int maxColumns)
    {
        // Blocks can share a design and its names can be long, so number the names of each design once. The blocks below
        // compare the numbers.
        var inputs = new Dictionary<string, (int Number, DesignInput Input)>(StringComparer.Ordinal);
        foreach (var input in schema.Population?.Inputs ?? [])
        {
            inputs.Add(input.Name, (inputs.Count, input));
        }

        const int Intercept = -1;
        var numbers = new Dictionary<DesignSchema, int[]>();
        foreach (var design in schema.Varying.Select(block => block.Design).Distinct())
        {
            if (design.Terms.Any(term => term.Kind is not (TermKind.Intercept or TermKind.Continuous)))
            {
                return (SavedFileError.InvalidValue, "Only intercepts and continuous main effects can vary.");
            }

            var terms = new int[design.Terms.Count];
            for (var i = 0; i < terms.Length; i++)
            {
                if (design.Terms[i].Kind == TermKind.Intercept)
                {
                    terms[i] = Intercept;
                    continue;
                }

                var input = design.Terms[i].Inputs[0];
                if (!inputs.TryGetValue(input.Name, out var known))
                {
                    known = (inputs.Count, input);
                    inputs.Add(input.Name, known);
                }
                else if (!input.SameTransform(known.Input))
                {
                    return (SavedFileError.InvalidValue, "Two designs transform one input in different ways.");
                }

                terms[i] = known.Number;
            }

            numbers.Add(design, terms);
        }

        // A group can have the name of a predictor only if a row can agree with both.
        foreach (var group in schema.Varying.Select(block => block.Groups).Distinct())
        {
            if (inputs.TryGetValue(group.Name, out var shared) && !group.CanMatch(shared.Input))
            {
                return (SavedFileError.InvalidValue, "A group and a predictor of the same name have no key in common.");
            }
        }

        // Many blocks can share one wide design, so limit their total width as well.
        var width = 0L;
        var used = new HashSet<(GroupIndex Group, int Term)>();
        foreach (var block in schema.Varying)
        {
            width += block.Design.ColumnCount;
            if (width > maxColumns)
            {
                return (SavedFileError.LimitExceeded, "The varying blocks have too many columns.");
            }

            foreach (var term in numbers[block.Design])
            {
                if (!used.Add((block.Groups, term)))
                {
                    return (SavedFileError.InvalidValue, "Two varying blocks of one group have the same term.");
                }
            }
        }

        return null;
    }

    private static int ReadPosition(SavedField field, int count)
    {
        var position = field.Integer<int>();
        return position >= 0 && position < count
            ? position
            : throw SavedFileError.Load(SavedFileError.DimensionMismatch, $"Nothing has the position at {field.Path}.");
    }

    /// <summary>Reads an optional list, which is left out when it is empty.</summary>
    private static T[] ReadList<T>(SavedField field, string name, Func<SavedField, T> read)
    {
        if (field.Optional(name) is not { } list)
        {
            return [];
        }

        return list.Count() != 0 ? list.Items(read) : throw list.Invalid("at least one item");
    }
}
