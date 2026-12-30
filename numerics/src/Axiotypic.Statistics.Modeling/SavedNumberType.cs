// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Text.Json;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Statistics.Modeling;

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

    /// <summary>Gets the name of the type in a file.</summary>
    public string Name { get; } = name;

    /// <summary>Gets the .NET type of the elements.</summary>
    public abstract Type ItemType { get; }

    /// <summary>Finds the saved form of <typeparamref name="T"/>.</summary>
    /// <exception cref="NotSupportedException">The type has none.</exception>
    public static SavedNumberType<T> Of<T>(string input) where T : struct, INumberBase<T> =>
        s_all.OfType<SavedNumberType<T>>().FirstOrDefault() ?? throw SavedFileError.Save(SavedFileError.UnknownType,
            $"The numeric input '{MessageText.Describe(input)}' has the type {typeof(T).Name}, which cannot be saved.");

    /// <summary>Finds the saved form of a type, or returns null if it has none.</summary>
    public static SavedNumberType? Find(Type itemType) => Array.Find(s_all, type => type.ItemType == itemType);

    public static DesignInput Read(SavedField field)
    {
        field.CheckObject("name", "kind", "type", "center", "divisor");
        var found = Find(field.Required("type"));
        var divisor = field.Required("divisor");
        return divisor.FiniteNumber() > 0
            ? found.Create(field.Required("name").NonblankText(), field.Required("center").FiniteNumber(), divisor.FiniteNumber())
            : throw divisor.Invalid("a positive number");
    }

    /// <summary>Finds the type that a field names.</summary>
    /// <exception cref="FormatException">The name is unknown.</exception>
    public static SavedNumberType Find(SavedField type)
    {
        var name = type.Text();
        return Array.Find(s_all, candidate => candidate.Name == name) ?? throw SavedFileError.Load(
            SavedFileError.UnknownType, $"The type at {type.Path} is not one that a numeric input can have.");
    }

    /// <summary>Copies the values of a series with one of these types, or returns null for another type.</summary>
    public static ReadOnlySeries? TryCopy(IReadOnlySeries series) =>
        s_all.Select(type => type.TryCopyTyped(series)).FirstOrDefault(copy => copy is not null);

    /// <summary>Describes a numeric predictor of this type.</summary>
    public abstract PlanInput CreatePlanInput(string name, Center center, Scale scale);

    /// <summary>Describes a column of counts of this type.</summary>
    public abstract CountColumn CreateCounts(string name, string role);

    /// <summary>Copies the numbers of a column with this exact type. A missing one gives NaN.</summary>
    /// <exception cref="ArgumentException">The column has another type, or a number is not finite.</exception>
    public abstract double[] ReadNumbers(string name, IReadOnlySeries series, string parameter);

    /// <summary>Copies the counts of a column with this exact type.</summary>
    /// <exception cref="ArgumentException">The column has another type, or a value is not a count.</exception>
    public abstract Counts ReadCounts(string name, IReadOnlySeries series, string parameter);

    protected abstract DesignInput Create(string name, double center, double divisor);

    protected abstract ReadOnlySeries? TryCopyTyped(IReadOnlySeries series);
}

internal sealed class SavedNumberType<T>(string name) : SavedNumberType(name) where T : struct, INumberBase<T>
{
    public override Type ItemType => typeof(T);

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

    public override PlanInput CreatePlanInput(string name, Center center, Scale scale) =>
        new PlanNumber<T>(name, this, center, scale);

    public override CountColumn CreateCounts(string name, string role) => new CountColumn<T>(name, role);

    public override double[] ReadNumbers(string name, IReadOnlySeries series, string parameter) =>
        NumericInput.Copy(name, series.RequireType<T>(name, parameter), parameter);

    public override Counts ReadCounts(string name, IReadOnlySeries series, string parameter)
    {
        var typed = series.RequireType<T>(name, parameter);
        return typed.Length == 0 ? new Counts(name, typeof(T), [], []) : Counts.Read(name, typed, parameter);
    }

    protected override DesignInput Create(string name, double center, double divisor) =>
        new ContinuousInput<T>(name, [], Center.At(center), Scale.By(divisor));

    protected override ReadOnlySeries? TryCopyTyped(IReadOnlySeries series) =>
        series is IReadOnlySeries<T> typed ? ReadOnlySeries.Create(typed.AsReadOnlySpan(), typed.Name) : null;
}
