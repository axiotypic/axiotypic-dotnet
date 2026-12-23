// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Modeling;

/// <summary>A type that a saved numeric input can have.</summary>
internal abstract class SavedNumberType(string name)
{
    // The closed list. A file can only name one of these, and never a .NET type.
    private static readonly SavedNumberType[] s_all =
    [
        new SavedNumberType<Half>(SeriesDataTypeLabel.Float16),
        new SavedNumberType<float>(SeriesDataTypeLabel.Float32),
        new SavedNumberType<double>(SeriesDataTypeLabel.Float64),
        new SavedNumberType<decimal>(SeriesDataTypeLabel.Decimal),
        new SavedNumberType<sbyte>(SeriesDataTypeLabel.Int8),
        new SavedNumberType<short>(SeriesDataTypeLabel.Int16),
        new SavedNumberType<int>(SeriesDataTypeLabel.Int32),
        new SavedNumberType<long>(SeriesDataTypeLabel.Int64),
        new SavedNumberType<byte>(SeriesDataTypeLabel.UInt8),
        new SavedNumberType<ushort>(SeriesDataTypeLabel.UInt16),
        new SavedNumberType<uint>(SeriesDataTypeLabel.UInt32),
        new SavedNumberType<ulong>(SeriesDataTypeLabel.UInt64),
        new SavedNumberType<NaFloat<Half>>(SeriesDataTypeLabel.NaFloat16),
        new SavedNumberType<NaFloat<float>>(SeriesDataTypeLabel.NaFloat32),
        new SavedNumberType<NaFloat<double>>(SeriesDataTypeLabel.NaFloat64),
        new SavedNumberType<NaInt<sbyte>>(SeriesDataTypeLabel.NaInt8),
        new SavedNumberType<NaInt<short>>(SeriesDataTypeLabel.NaInt16),
        new SavedNumberType<NaInt<int>>(SeriesDataTypeLabel.NaInt32),
        new SavedNumberType<NaInt<long>>(SeriesDataTypeLabel.NaInt64),
        new SavedNumberType<NaInt<byte>>(SeriesDataTypeLabel.NaUInt8),
        new SavedNumberType<NaInt<ushort>>(SeriesDataTypeLabel.NaUInt16),
        new SavedNumberType<NaInt<uint>>(SeriesDataTypeLabel.NaUInt32),
        new SavedNumberType<NaInt<ulong>>(SeriesDataTypeLabel.NaUInt64),
    ];

    protected string Name { get; } = name;

    /// <summary>Finds the saved form of <typeparamref name="T"/>.</summary>
    /// <exception cref="NotSupportedException">The type has none.</exception>
    public static SavedNumberType<T> Of<T>(string input) where T : struct, INumberBase<T> =>
        s_all.OfType<SavedNumberType<T>>().FirstOrDefault() ?? throw SavedFileError.Save(SavedFileError.UnknownType,
            $"The numeric input '{input}' has the type {typeof(T).Name}, which cannot be saved.");

    public static DesignInput Read(SavedField field)
    {
        field.CheckObject("name", "kind", "type", "center", "divisor");
        var type = field.Required("type");
        var name = type.Text();
        var found = Array.Find(s_all, candidate => candidate.Name == name) ?? throw SavedFileError.Load(
            SavedFileError.UnknownType, $"The type at {type.Path} is not one that a numeric input can have.");
        var divisor = field.Required("divisor");
        return divisor.FiniteNumber() > 0
            ? found.Create(field.Required("name").NonblankText(), field.Required("center").FiniteNumber(), divisor.FiniteNumber())
            : throw divisor.Invalid("a positive number");
    }

    protected abstract DesignInput Create(string name, double center, double divisor);
}

internal sealed class SavedNumberType<T>(string name) : SavedNumberType(name) where T : struct, INumberBase<T>
{
    public void Write(Utf8JsonWriter writer, ContinuousInput<T> input)
    {
        writer.WriteStartObject();
        writer.WriteString("name", input.Name);
        writer.WriteString("kind", SchemaFormat.Continuous);
        writer.WriteString("type", Name);
        SavedJson.WriteFiniteNumber(writer, "center", input.Center);
        SavedJson.WriteFiniteNumber(writer, "divisor", input.Divisor);
        writer.WriteEndObject();
    }

    protected override DesignInput Create(string name, double center, double divisor) =>
        new ContinuousInput<T>(name, [], Center.At(center), Scale.By(divisor));
}
