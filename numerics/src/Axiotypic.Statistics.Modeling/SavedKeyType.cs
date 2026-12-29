// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Statistics.Modeling;

/// <summary>A type that saved category keys can have.</summary>
internal abstract class SavedKeyType(string name)
{
    protected const string Ordinal = "ordinal";
    protected const string OrdinalIgnoreCase = "ordinalIgnoreCase";
    protected const string Default = "default";

    // The closed list. A file can only name one of these, and never a .NET type.
    private static readonly SavedKeyType[] s_all =
    [
        new SavedKeyType<string>(SeriesDataTypeLabel.String, field => field.Text(), (writer, key) => writer.WriteStringValue(key)),
        new SavedKeyType<NaValue<string>>(SeriesDataTypeLabel.NaString, field => field.Text(),
            (writer, key) => writer.WriteStringValue(key.Value)),
        new SavedKeyType<bool>(SeriesDataTypeLabel.Bool, field => field.Boolean(), (writer, key) => writer.WriteBooleanValue(key)),
        new SavedKeyType<NaValue<bool>>(SeriesDataTypeLabel.NaBool, field => field.Boolean(),
            (writer, key) => writer.WriteBooleanValue(key.Value)),
        Integer<sbyte>(SeriesDataTypeLabel.Int8),
        Integer<short>(SeriesDataTypeLabel.Int16),
        Integer<int>(SeriesDataTypeLabel.Int32),
        Integer<long>(SeriesDataTypeLabel.Int64),
        Integer<byte>(SeriesDataTypeLabel.UInt8),
        Integer<ushort>(SeriesDataTypeLabel.UInt16),
        Integer<uint>(SeriesDataTypeLabel.UInt32),
        Integer<ulong>(SeriesDataTypeLabel.UInt64),
        OptionalInteger<sbyte>(SeriesDataTypeLabel.NaInt8),
        OptionalInteger<short>(SeriesDataTypeLabel.NaInt16),
        OptionalInteger<int>(SeriesDataTypeLabel.NaInt32),
        OptionalInteger<long>(SeriesDataTypeLabel.NaInt64),
        OptionalInteger<byte>(SeriesDataTypeLabel.NaUInt8),
        OptionalInteger<ushort>(SeriesDataTypeLabel.NaUInt16),
        OptionalInteger<uint>(SeriesDataTypeLabel.NaUInt32),
        OptionalInteger<ulong>(SeriesDataTypeLabel.NaUInt64),
    ];

    /// <summary>Gets the name of the type in a file.</summary>
    public string Name { get; } = name;

    /// <summary>Finds the saved form of <typeparamref name="T"/>.</summary>
    /// <exception cref="NotSupportedException">The type has none.</exception>
    public static SavedKeyType<T> Of<T>(string input) where T : notnull, IEquatable<T> =>
        s_all.OfType<SavedKeyType<T>>().FirstOrDefault() ?? throw SavedFileError.Save(SavedFileError.UnknownType,
            $"The keys of '{MessageText.Describe(input)}' have the type {typeof(T).Name}, which cannot be saved.");

    /// <summary>Checks the type, the comparer and the text of every key.</summary>
    public static void Check<T>(string input, CategoryLookup<T> levels) where T : notnull, IEquatable<T>
    {
        _ = Of<T>(input);
        _ = SavedKeyType<T>.ComparerOf(input, levels);
        if (typeof(T) == typeof(string) || typeof(T) == typeof(NaValue<string>))
        {
            var place = $"A key of '{MessageText.Describe(input)}'";
            foreach (var key in levels.Keys)
            {
                SavedJson.CheckText(key.ToString()!, place);
            }
        }
    }

    public static DesignInput ReadInput(SavedField field)
    {
        field.CheckObject("name", "kind", "type", "comparer", "keys", "coding", "reference");
        return Find(field).CreateInput(field);
    }

    public static GroupIndex ReadGroup(SavedField field)
    {
        field.CheckObject("name", "type", "comparer", "keys");
        return Find(field).CreateGroup(field);
    }

    /// <summary>Reads a predictor of a plan, which has the same fields as an input of a design schema.</summary>
    public static PlanInput ReadPlanInput(SavedField field)
    {
        field.CheckObject("name", "kind", "type", "comparer", "keys", "coding", "reference");
        return Find(field).CreatePlanInput(field);
    }

    /// <summary>Copies the values of a series with one of these types, or returns null for another type.</summary>
    public static ReadOnlySeries? TryCopy(IReadOnlySeries series) =>
        s_all.Select(type => type.TryCopyTyped(series)).FirstOrDefault(copy => copy is not null);

    /// <summary>Gets the text of each key in a series, or null for a series of another type. A missing key gives null.</summary>
    /// <remarks>Two keys have the same text only if they are equal.</remarks>
    public static string?[]? TryReadLabels(IReadOnlySeries series) =>
        s_all.Select(type => type.TryReadLabelsTyped(series)).FirstOrDefault(labels => labels is not null);

    protected abstract DesignInput CreateInput(SavedField field);

    protected abstract PlanInput CreatePlanInput(SavedField field);

    protected abstract ReadOnlySeries? TryCopyTyped(IReadOnlySeries series);

    protected abstract string?[]? TryReadLabelsTyped(IReadOnlySeries series);

    protected abstract GroupIndex CreateGroup(SavedField field);

    private static SavedKeyType Find(SavedField field)
    {
        var type = field.Required("type");
        var name = type.Text();
        return Array.Find(s_all, candidate => candidate.Name == name) ?? throw SavedFileError.Load(
            SavedFileError.UnknownType, $"The type at {type.Path} is not one that category keys can have.");
    }

    private static SavedKeyType<T> Integer<T>(string name) where T : struct, IBinaryInteger<T> =>
        new(name, field => field.Integer<T>(), WriteInteger);

    // The largest value of each integer type stands for a missing one, so it cannot be a key.
    private static SavedKeyType<NaInt<T>> OptionalInteger<T>(string name) where T : struct, IBinaryInteger<T>, IMinMaxValue<T> =>
        new(name, field => field.Integer<T>() is var key && key != NaInt<T>.Sentinel
            ? new NaInt<T>(key)
            : throw field.Invalid("a key that does not stand for a missing value"), (writer, key) => WriteInteger(writer, (T)key));

    private static void WriteInteger<T>(Utf8JsonWriter writer, T key) where T : struct, IBinaryInteger<T>
    {
        if (T.IsNegative(key))
        {
            writer.WriteNumberValue(long.CreateChecked(key));
        }
        else
        {
            writer.WriteNumberValue(ulong.CreateChecked(key));
        }
    }
}

internal sealed class SavedKeyType<T>(string name, Func<SavedField, T> read, Action<Utf8JsonWriter, T> write)
    : SavedKeyType(name) where T : notnull, IEquatable<T>
{
    /// <summary>Names the comparer of a lookup.</summary>
    /// <exception cref="NotSupportedException">It is not one of the three that a file can name.</exception>
    public static string ComparerOf(string input, CategoryLookup<T> levels)
    {
        var (equality, sort, _) = levels.Comparers;
        if (typeof(T) == typeof(string))
        {
            // The ordinal comparers of .NET both sort and compare, so this also accepts a set that they sort.
            if ((sort ?? (object?)equality) is IEqualityComparer<string?> text &&
                StringComparer.IsWellKnownOrdinalComparer(text, out var ignoreCase))
            {
                return ignoreCase ? OrdinalIgnoreCase : Ordinal;
            }
        }
        else if (sort is null)
        {
            if (equality is SeededEqualityComparer<T> || EqualityComparer<T>.Default.Equals(equality))
            {
                return DefaultName;
            }
        }
        else if (typeof(T) != typeof(NaValue<string>) && Comparer<T>.Default.Equals(sort))
        {
            // The default order of text that can be missing uses the current culture. Every other one here agrees with equality.
            return DefaultName;
        }

        throw SavedFileError.Save(SavedFileError.UnsupportedComparer,
            $"The keys of '{MessageText.Describe(input)}' use the comparer " +
            $"{(sort ?? (object?)equality)?.GetType().Name}, which cannot be saved.");
    }

    public T ReadKey(SavedField field) => read(field);

    public void WriteKey(Utf8JsonWriter writer, T key) => write(writer, key);

    public void Write(Utf8JsonWriter writer, CategoricalInput<T> input)
    {
        writer.WriteStartObject();
        writer.WriteString("name", input.Name);
        writer.WriteString("kind", SchemaFormat.Categorical);
        WriteLevels(writer, input.Name, input.Levels);
        writer.WriteString("coding", input.Kind switch
        {
            CodingKind.Treatment => SchemaFormat.Treatment,
            CodingKind.Sum => SchemaFormat.Sum,
            CodingKind.Indicators => SchemaFormat.Indicators,
            _ => throw SavedFileError.Save(SavedFileError.UnknownType,
                $"The coding of '{MessageText.Describe(input.Name)}' cannot be saved."),
        });
        if (input.ReferenceIndex is { } reference)
        {
            writer.WriteNumber("reference", reference);
        }

        writer.WriteEndObject();
    }

    public void Write(Utf8JsonWriter writer, GroupIndex<T> group)
    {
        writer.WriteStartObject();
        writer.WriteString("name", group.Name);
        WriteLevels(writer, group.Name, group.Levels);
        writer.WriteEndObject();
    }

    // Every plan compares keys exactly, because a formula with its own levels does.
    protected override PlanInput CreatePlanInput(SavedField field) =>
        field.Required("comparer") is var comparer && comparer.Text() == DefaultComparerName
            ? new PlanCategory<T>(this, CreateInput(field))
            : throw SavedFileError.Load(SavedFileError.UnsupportedComparer, $"A plan needs \"{DefaultComparerName}\" at {comparer.Path}.");

    protected override ReadOnlySeries? TryCopyTyped(IReadOnlySeries series) =>
        series is IReadOnlySeries<T> typed ? ReadOnlySeries.Create(typed.AsReadOnlySpan(), typed.Name) : null;

    protected override string?[]? TryReadLabelsTyped(IReadOnlySeries series)
    {
        if (series is not IReadOnlySeries<T> typed)
        {
            return null;
        }

        var keys = typed.AsReadOnlySpan();
        var labels = new string?[keys.Length];
        for (var i = 0; i < labels.Length; i++)
        {
            labels[i] = CategorySet.IsMissing(keys[i]) ? null
                : keys[i] is IFormattable number ? number.ToString(null, CultureInfo.InvariantCulture) : keys[i].ToString();
        }

        return labels;
    }

    protected override CategoricalInput<T> CreateInput(SavedField field)
    {
        var name = field.Required("name").NonblankText();
        var levels = ReadLevels(field);
        var coding = field.Required("coding");
        var reference = field.Optional("reference");
        var kind = coding.Text() switch
        {
            SchemaFormat.Treatment => CodingKind.Treatment,
            SchemaFormat.Sum => CodingKind.Sum,
            SchemaFormat.Indicators => CodingKind.Indicators,
            _ => throw SavedFileError.Load(SavedFileError.UnknownType, $"The coding at {coding.Path} is unknown."),
        };
        if (levels.Keys.Count < (kind == CodingKind.Indicators ? 1 : 2))
        {
            throw SavedFileError.Load(SavedFileError.DimensionMismatch, $"The coding at {coding.Path} needs more keys.");
        }

        if (kind != CodingKind.Treatment)
        {
            return reference is null
                ? new CategoricalInput<T>(name, levels, kind == CodingKind.Sum ? Coding.Sum() : Coding.Indicators())
                : throw SavedFileError.Load(SavedFileError.UnknownField, $"Only treatment coding has a reference. See {field.Path}.");
        }

        var position = field.Required("reference");
        var index = position.Integer<int>();
        return index >= 0 && index < levels.Keys.Count
            ? new CategoricalInput<T>(name, levels, Coding.Treatment(levels.Keys[index]))
            : throw SavedFileError.Load(SavedFileError.DimensionMismatch, $"No key has the position at {position.Path}.");
    }

    protected override GroupIndex CreateGroup(SavedField field) =>
        new GroupIndex<T>(field.Required("name").NonblankText(), ReadLevels(field), []);

    private void WriteLevels(Utf8JsonWriter writer, string input, CategoryLookup<T> levels)
    {
        writer.WriteString("type", Name);
        writer.WriteString("comparer", ComparerOf(input, levels));
        writer.WriteStartArray("keys");
        foreach (var key in levels.Keys)
        {
            write(writer, key);
        }

        writer.WriteEndArray();
    }

    private CategoryLookup<T> ReadLevels(SavedField field)
    {
        var name = field.Required("comparer");
        var comparer = ReadComparer(name);
        var array = field.Required("keys");
        var keys = new T[array.Count()];
        if (keys.Length == 0)
        {
            throw array.Invalid("at least one key");
        }

        var index = 0;
        foreach (var item in array.Value.EnumerateArray())
        {
            keys[index] = read(array.At(item, index));
            index++;
        }

        try
        {
            return new CategoryLookup<T>(keys, comparer);
        }
        catch (ArgumentException)
        {
            throw SavedFileError.Load(SavedFileError.RepeatedKey, $"The comparer finds two keys equal at {array.Path}.");
        }
    }

    // Null selects the default comparer. The seeded one gives the same answers, with hash codes that the author of a
    // file cannot predict. Text has seeded hash codes already.
    private static IEqualityComparer<T>? ReadComparer(SavedField field)
    {
        var name = field.Text();
        if (typeof(T) == typeof(string))
        {
            switch (name)
            {
                case Ordinal:
                    return (IEqualityComparer<T>)StringComparer.Ordinal;
                case OrdinalIgnoreCase:
                    return (IEqualityComparer<T>)StringComparer.OrdinalIgnoreCase;
            }
        }
        else if (name == DefaultName)
        {
            return SeededEqualityComparer<T>.Instance;
        }

        throw SavedFileError.Load(SavedFileError.UnsupportedComparer, $"The type of the keys does not allow the comparer at {field.Path}.");
    }

    private static string DefaultName => typeof(T) == typeof(NaValue<string>) ? Ordinal : Default;

    private static string DefaultComparerName => typeof(T) == typeof(string) ? Ordinal : DefaultName;
}
