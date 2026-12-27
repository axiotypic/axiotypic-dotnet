// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Modeling;

/// <summary>An owned copy of a column of a study, or of the single value that a profile gives for one.</summary>
/// <remarks>The copy has none of the category rules of its source, so a key matches only by its default equality.</remarks>
internal abstract class StudyColumn(string name, int length)
{
    // The closed list of types, which are those that a saved schema can have.
    private static readonly Kind[] s_kinds =
    [
        new Kind<string>(SeriesDataTypeLabel.String, null),
        new Kind<NaValue<string>>(SeriesDataTypeLabel.NaString, null),
        new Kind<bool>(SeriesDataTypeLabel.Bool, null),
        new Kind<NaValue<bool>>(SeriesDataTypeLabel.NaBool, null),
        Number<sbyte>(SeriesDataTypeLabel.Int8),
        Number<short>(SeriesDataTypeLabel.Int16),
        Number<int>(SeriesDataTypeLabel.Int32),
        Number<long>(SeriesDataTypeLabel.Int64),
        Number<byte>(SeriesDataTypeLabel.UInt8),
        Number<ushort>(SeriesDataTypeLabel.UInt16),
        Number<uint>(SeriesDataTypeLabel.UInt32),
        Number<ulong>(SeriesDataTypeLabel.UInt64),
        Number<Half>(SeriesDataTypeLabel.Float16),
        Number<float>(SeriesDataTypeLabel.Float32),
        Number<double>(SeriesDataTypeLabel.Float64),
        Number<decimal>(SeriesDataTypeLabel.Decimal),
        Number<NaInt<sbyte>>(SeriesDataTypeLabel.NaInt8),
        Number<NaInt<short>>(SeriesDataTypeLabel.NaInt16),
        Number<NaInt<int>>(SeriesDataTypeLabel.NaInt32),
        Number<NaInt<long>>(SeriesDataTypeLabel.NaInt64),
        Number<NaInt<byte>>(SeriesDataTypeLabel.NaUInt8),
        Number<NaInt<ushort>>(SeriesDataTypeLabel.NaUInt16),
        Number<NaInt<uint>>(SeriesDataTypeLabel.NaUInt32),
        Number<NaInt<ulong>>(SeriesDataTypeLabel.NaUInt64),
        Number<NaFloat<Half>>(SeriesDataTypeLabel.NaFloat16),
        Number<NaFloat<float>>(SeriesDataTypeLabel.NaFloat32),
        Number<NaFloat<double>>(SeriesDataTypeLabel.NaFloat64),
    ];

    public string Name { get; } = name;
    public int Length { get; } = length;
    public abstract Type ItemType { get; }

    /// <summary>Gets whether the values are numbers, and not text or true or false.</summary>
    public abstract bool IsNumeric { get; }

    /// <summary>Gets the values as a series that has no categories.</summary>
    public abstract ReadOnlySeries Series { get; }

    /// <summary>Gets a value as a key, or null if it is missing.</summary>
    public abstract object? KeyAt(int row);

    /// <summary>Gets whether every value is present and different from the others.</summary>
    public abstract bool HasDistinctKeys { get; }

    /// <summary>Gets whether a value equals a key of the same type. The first call builds a lookup for the others.</summary>
    public abstract bool Contains(object key);

    /// <summary>Gets a value as a number, or NaN if it is missing. Text and true or false have no number.</summary>
    public abstract double NumberAt(int row);

    /// <summary>Adds the values of a column of the same name and type.</summary>
    public abstract StudyColumn Append(StudyColumn other);

    public static bool CanHold(Type type) => Array.Exists(s_kinds, kind => kind.Type == type);

    /// <summary>Names a type as a saved file does, or by its .NET name if a file cannot hold it.</summary>
    public static string Label(Type type) => Array.Find(s_kinds, kind => kind.Type == type)?.Label ?? type.Name;

    /// <summary>Copies a series, or returns null if its type is not in the list.</summary>
    public static StudyColumn? Copy(string name, IReadOnlySeries series)
    {
        foreach (var kind in s_kinds)
        {
            if (kind.Copy(name, series) is { } column)
            {
                return column;
            }
        }

        return null;
    }

    /// <summary>Copies an array whose element type is in the list.</summary>
    /// <remarks>The type decides, because the runtime also treats an array of int as an array of uint.</remarks>
    public static StudyColumn Copy(string name, Type type, Array values) =>
        Array.Find(s_kinds, kind => kind.Type == type)!.Copy(name, values);

    /// <summary>Holds one value, or returns null if its type is not in the list.</summary>
    public static StudyColumn? Single<T>(string name, T value) where T : notnull, IEquatable<T> =>
        s_kinds.OfType<Kind<T>>().FirstOrDefault()?.Create(name, [value]);

    private static Kind<T> Number<T>(string label) where T : struct, INumberBase<T> => new(label, double.CreateChecked);

    private abstract class Kind(string label, Type type)
    {
        public string Label { get; } = label;
        public Type Type { get; } = type;
        public abstract StudyColumn? Copy(string name, IReadOnlySeries series);
        public abstract StudyColumn Copy(string name, Array values);
    }

    private sealed class Kind<T>(string label, Func<T, double>? number) : Kind(label, typeof(T)) where T : notnull, IEquatable<T>
    {
        public StudyColumn<T> Create(string name, T[] values) => new(name, values, number);

        public override StudyColumn? Copy(string name, IReadOnlySeries series) =>
            series is IReadOnlySeries<T> typed ? Create(name, typed.AsReadOnlySpan().ToArray()) : null;

        public override StudyColumn Copy(string name, Array values) => Create(name, [.. (T[])values]);
    }
}

internal sealed class StudyColumn<T>(string name, T[] values, Func<T, double>? number) : StudyColumn(name, values.Length)
    where T : notnull, IEquatable<T>
{
    private HashSet<T>? _keys;

    public override Type ItemType => typeof(T);

    public override bool HasDistinctKeys => Keys.Count == values.Length;

    // The author of a file can choose the keys, so the hash codes must not be predictable.
    private HashSet<T> Keys => _keys ??= new(values.Where(value => !CategorySet.IsMissing(value)), SeededEqualityComparer<T>.Instance);

    public override bool IsNumeric => number is not null;

    public override ReadOnlySeries Series { get; } = ReadOnlySeries.Create(values, name: name);

    public override object? KeyAt(int row) => CategorySet.IsMissing(values[row]) ? null : values[row];

    public override bool Contains(object key) => key is T typed && Keys.Contains(typed);

    public override double NumberAt(int row)
    {
        if (number is null)
        {
            throw new InvalidOperationException($"The column '{Name}' has no numbers.");
        }

        return CategorySet.IsMissing(values[row]) ? double.NaN : number(values[row]);
    }

    public override StudyColumn Append(StudyColumn other) =>
        new StudyColumn<T>(Name, [.. values, .. ((StudyColumn<T>)other).Series.CastToSeriesWithElementType<T>().AsReadOnlySpan()], number);
}
