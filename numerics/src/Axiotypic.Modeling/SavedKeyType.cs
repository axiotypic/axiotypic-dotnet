// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Modeling;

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

    public abstract Type ItemType { get; }

    protected string Name { get; } = name;

    public static bool CanHold(Type type) => Array.Exists(s_all, candidate => candidate.ItemType == type);

    /// <summary>Finds the saved form of a type that <see cref="CanHold"/> accepts.</summary>
    public static SavedKeyType Of(Type type) => Array.Find(s_all, candidate => candidate.ItemType == type)!;

    /// <summary>Finds the saved form of <typeparamref name="T"/>.</summary>
    /// <exception cref="NotSupportedException">The type has none.</exception>
    public static SavedKeyType<T> Of<T>(string input) where T : notnull, IEquatable<T> =>
        s_all.OfType<SavedKeyType<T>>().FirstOrDefault() ?? throw SavedFileError.Save(SavedFileError.UnknownType,
            $"The keys of '{input}' have the type {typeof(T).Name}, which cannot be saved.");

    /// <summary>Checks the type, the comparer and the text of every key.</summary>
    public static void Check<T>(string input, CategoryLookup<T> levels) where T : notnull, IEquatable<T>
    {
        _ = Of<T>(input);
        _ = SavedKeyType<T>.ComparerOf(input, levels);
        if (typeof(T) == typeof(string) || typeof(T) == typeof(NaValue<string>))
        {
            foreach (var key in levels.Keys)
            {
                SavedJson.CheckText(key.ToString()!, $"A key of '{input}'");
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

    /// <summary>Finds the type that a file names.</summary>
    public static SavedKeyType Find(SavedField field)
    {
        var type = field.Required("type");
        var name = type.Text();
        return Array.Find(s_all, candidate => candidate.Name == name) ?? throw SavedFileError.Load(
            SavedFileError.UnknownType, $"The type at {type.Path} is not one that category keys can have.");
    }

    /// <summary>Writes a key that is not missing.</summary>
    public abstract void WriteKey(Utf8JsonWriter writer, object key);

    /// <summary>Reads one key as the value of a profile.</summary>
    public abstract StudyColumn ReadKey(string name, SavedField value);

    /// <summary>Reads the keys and the coding of an input that no study has supplied values for.</summary>
    public abstract Predictor ReadPredictor(string name, SavedField field);

    protected abstract DesignInput CreateInput(SavedField field);

    protected abstract GroupIndex CreateGroup(SavedField field);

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
    public override Type ItemType => typeof(T);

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
            $"The keys of '{input}' use the comparer {(sort ?? (object?)equality)?.GetType().Name}, which cannot be saved.");
    }

    public void Write(Utf8JsonWriter writer, CategoricalInput<T> input)
    {
        writer.WriteStartObject();
        writer.WriteString("name", input.Name);
        writer.WriteString("kind", SchemaFormat.Categorical);
        WriteLevels(writer, input.Name, input.Levels);
        writer.WriteString("coding", SchemaFormat.NameOf(input.Kind));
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

    protected override DesignInput CreateInput(SavedField field)
    {
        var name = field.Required("name").NonblankText();
        var levels = ReadLevels(field);
        return new CategoricalInput<T>(name, levels, ReadCoding(field, levels, position =>
        {
            var index = position.Integer<int>();
            return index >= 0 && index < levels.Keys.Count
                ? levels.Keys[index]
                : throw SavedFileError.Load(SavedFileError.DimensionMismatch, $"No key has the position at {position.Path}.");
        }));
    }

    // People read a plan, so it gives the reference as a key. A schema gives the position of the key.
    public override Predictor ReadPredictor(string name, SavedField field)
    {
        var levels = ReadKeys(field.Required("keys"), null);
        var coding = ReadCoding(field, levels, reference => read(reference) is var key && levels.IndexOf(key) >= 0
            ? key
            : throw reference.Invalid("one of the keys"));
        return Predictor.Categorical(name, null, coding, levels.Keys.ToArray());
    }

    public override void WriteKey(Utf8JsonWriter writer, object key) => write(writer, (T)key);

    public override StudyColumn ReadKey(string name, SavedField value) => StudyColumn.Single(name, read(value))!;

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

    private static Coding ReadCoding(SavedField field, CategoryLookup<T> levels, Func<SavedField, T> readReference)
    {
        var coding = field.Required("coding");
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

        if (kind == CodingKind.Treatment)
        {
            return Coding.Treatment(readReference(field.Required("reference")));
        }

        return field.Optional("reference") is not null
            ? throw SavedFileError.Load(SavedFileError.UnknownField, $"Only treatment coding has a reference. See {field.Path}.")
            : kind == CodingKind.Sum ? Coding.Sum() : Coding.Indicators();
    }

    private CategoryLookup<T> ReadLevels(SavedField field)
    {
        var comparer = ReadComparer(field.Required("comparer"));
        return ReadKeys(field.Required("keys"), comparer);
    }

    // With no comparer, the lookup uses the default one with hash codes that the author of a file cannot predict.
    private CategoryLookup<T> ReadKeys(SavedField array, IEqualityComparer<T>? comparer)
    {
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
}
