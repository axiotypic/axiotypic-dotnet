// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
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
        new SavedNumberType<Half>(SeriesDataTypeLabel.Float16, NumberStyles.Float),
        new SavedNumberType<float>(SeriesDataTypeLabel.Float32, NumberStyles.Float),
        new SavedNumberType<double>(SeriesDataTypeLabel.Float64, NumberStyles.Float),
        new SavedNumberType<decimal>(SeriesDataTypeLabel.Decimal, NumberStyles.Float),
        new SavedNumberType<sbyte>(SeriesDataTypeLabel.Int8, NumberStyles.AllowLeadingSign),
        new SavedNumberType<short>(SeriesDataTypeLabel.Int16, NumberStyles.AllowLeadingSign),
        new SavedNumberType<int>(SeriesDataTypeLabel.Int32, NumberStyles.AllowLeadingSign),
        new SavedNumberType<long>(SeriesDataTypeLabel.Int64, NumberStyles.AllowLeadingSign),
        new SavedNumberType<byte>(SeriesDataTypeLabel.UInt8, NumberStyles.AllowLeadingSign),
        new SavedNumberType<ushort>(SeriesDataTypeLabel.UInt16, NumberStyles.AllowLeadingSign),
        new SavedNumberType<uint>(SeriesDataTypeLabel.UInt32, NumberStyles.AllowLeadingSign),
        new SavedNumberType<ulong>(SeriesDataTypeLabel.UInt64, NumberStyles.AllowLeadingSign),
        new SavedNumberType<NaFloat<Half>>(SeriesDataTypeLabel.NaFloat16, NumberStyles.Float),
        new SavedNumberType<NaFloat<float>>(SeriesDataTypeLabel.NaFloat32, NumberStyles.Float),
        new SavedNumberType<NaFloat<double>>(SeriesDataTypeLabel.NaFloat64, NumberStyles.Float),
        new SavedNumberType<NaInt<sbyte>>(SeriesDataTypeLabel.NaInt8, NumberStyles.AllowLeadingSign),
        new SavedNumberType<NaInt<short>>(SeriesDataTypeLabel.NaInt16, NumberStyles.AllowLeadingSign),
        new SavedNumberType<NaInt<int>>(SeriesDataTypeLabel.NaInt32, NumberStyles.AllowLeadingSign),
        new SavedNumberType<NaInt<long>>(SeriesDataTypeLabel.NaInt64, NumberStyles.AllowLeadingSign),
        new SavedNumberType<NaInt<byte>>(SeriesDataTypeLabel.NaUInt8, NumberStyles.AllowLeadingSign),
        new SavedNumberType<NaInt<ushort>>(SeriesDataTypeLabel.NaUInt16, NumberStyles.AllowLeadingSign),
        new SavedNumberType<NaInt<uint>>(SeriesDataTypeLabel.NaUInt32, NumberStyles.AllowLeadingSign),
        new SavedNumberType<NaInt<ulong>>(SeriesDataTypeLabel.NaUInt64, NumberStyles.AllowLeadingSign),
    ];

    public abstract Type ItemType { get; }

    protected string Name { get; } = name;

    /// <summary>Finds the saved form of a type that <see cref="StudyColumn.CanHold"/> accepts as a number.</summary>
    public static SavedNumberType Of(Type type) => Array.Find(s_all, candidate => candidate.ItemType == type)!;

    /// <summary>Finds the saved form of <typeparamref name="T"/>.</summary>
    /// <exception cref="NotSupportedException">The type has none.</exception>
    public static SavedNumberType<T> Of<T>(string input) where T : struct, INumberBase<T> =>
        s_all.OfType<SavedNumberType<T>>().FirstOrDefault() ?? throw SavedFileError.Save(SavedFileError.UnknownType,
            $"The numeric input '{input}' has the type {typeof(T).Name}, which cannot be saved.");

    public static DesignInput Read(SavedField field)
    {
        field.CheckObject("name", "kind", "type", "center", "divisor");
        var found = Find(field);
        var divisor = field.Required("divisor");
        return divisor.FiniteNumber() > 0
            ? found.Create(field.Required("name").NonblankText(), field.Required("center").FiniteNumber(), divisor.FiniteNumber())
            : throw divisor.Invalid("a positive number");
    }

    /// <summary>Finds the type that a file names.</summary>
    public static SavedNumberType Find(SavedField field)
    {
        var type = field.Required("type");
        var name = type.Text();
        return Array.Find(s_all, candidate => candidate.Name == name) ?? throw SavedFileError.Load(
            SavedFileError.UnknownType, $"The type at {type.Path} is not one that a numeric input can have.");
    }

    /// <summary>Writes a finite number in the shortest form that gives the same value back.</summary>
    public abstract void WriteValue(Utf8JsonWriter writer, object value);

    /// <summary>Reads one number as the value of a profile.</summary>
    public abstract StudyColumn ReadValue(string name, SavedField value);

    /// <summary>Declares an input that no study has supplied values for.</summary>
    public abstract Predictor CreatePredictor(string name, Center center, Scale scale);

    /// <summary>Copies the counts in a column of a study.</summary>
    public abstract Counts ReadCounts(IReadOnlyDataFrame frame, string name);

    protected abstract DesignInput Create(string name, double center, double divisor);
}

// The style is the text that a number of the type can have. A whole number has no fraction or exponent.
internal sealed class SavedNumberType<T>(string name, NumberStyles style) : SavedNumberType(name) where T : struct, INumberBase<T>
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

    public override void WriteValue(Utf8JsonWriter writer, object value) =>
        writer.WriteRawValue(((T)value).ToString(null, CultureInfo.InvariantCulture));

    public override StudyColumn ReadValue(string name, SavedField value)
    {
        // An optional integer does not parse from its largest value, which stands for a missing one.
        if (value.Value.ValueKind == JsonValueKind.Number &&
            T.TryParse(JsonMarshal.GetRawUtf8Value(value.Value), style, CultureInfo.InvariantCulture, out var number) &&
            T.IsFinite(number))
        {
            return StudyColumn.Single(name, number)!;
        }

        throw value.Invalid($"a number that fits in {Name}");
    }

    public override Predictor CreatePredictor(string name, Center center, Scale scale) =>
        Predictor.Continuous<T>(name, null, center, scale);

    public override Counts ReadCounts(IReadOnlyDataFrame frame, string name) =>
        Counts.Read(name, frame.RequireUniqueSeries<T>(name), nameof(frame));

    protected override DesignInput Create(string name, double center, double divisor) =>
        new ContinuousInput<T>(name, [], Center.At(center), Scale.By(divisor));
}
