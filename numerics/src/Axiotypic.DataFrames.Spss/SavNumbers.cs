// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Spss;

// A column as numbers, which is how SPSS stores whole numbers, dates and times too. A missing value is NaN.
internal sealed class SavNumbers
{
    // SPSS stores every number as a double. Each whole number up to this one has a double of its own.
    private const long MaxWhole = 1L << 53;

    private SavNumbers(SavKind kind, string format, Func<int, double?> at, IEnumerable<(double? Value, string Label)> labels)
    {
        Kind = kind;
        DefaultFormat = format;
        At = at;
        Labels = labels;
    }

    internal SavKind Kind { get; }

    internal string DefaultFormat { get; }

    // Null if no double is close enough to the value.
    internal Func<int, double?> At { get; }

    internal IEnumerable<(double? Value, string Label)> Labels { get; }

    // Null if this is not a column of numbers.
    internal static SavNumbers? Of(ReadOnlySeries column) => column switch
    {
        ReadOnlySeries<double> values => Numbers(values, value => value),
        ReadOnlySeries<float> values => Numbers(values, value => value),
        ReadOnlySeries<Half> values => Numbers(values, value => (double)value),
        ReadOnlySeries<NaFloat<double>> values => Numbers(values, value => value.IsNa ? double.NaN : (double)value),
        ReadOnlySeries<NaFloat<float>> values => Numbers(values, value => value.IsNa ? double.NaN : (float)value),
        ReadOnlySeries<NaFloat<Half>> values => Numbers(values, value => value.IsNa ? double.NaN : (double)(Half)value),
        ReadOnlySeries<decimal> values => Numbers(values, Near),
        ReadOnlySeries<NaValue<decimal>> values => Numbers(values, value => value.IsNa ? double.NaN : Near(value.Value)),
        ReadOnlySeries<sbyte> values => Whole(values),
        ReadOnlySeries<short> values => Whole(values),
        ReadOnlySeries<int> values => Whole(values),
        ReadOnlySeries<long> values => Whole(values),
        ReadOnlySeries<byte> values => Whole(values),
        ReadOnlySeries<ushort> values => Whole(values),
        ReadOnlySeries<uint> values => Whole(values),
        ReadOnlySeries<ulong> values => Whole(values),
        ReadOnlySeries<NaInt<sbyte>> values => Whole(values),
        ReadOnlySeries<NaInt<short>> values => Whole(values),
        ReadOnlySeries<NaInt<int>> values => Whole(values),
        ReadOnlySeries<NaInt<long>> values => Whole(values),
        ReadOnlySeries<NaInt<byte>> values => Whole(values),
        ReadOnlySeries<NaInt<ushort>> values => Whole(values),
        ReadOnlySeries<NaInt<uint>> values => Whole(values),
        ReadOnlySeries<NaInt<ulong>> values => Whole(values),
        ReadOnlySeries<bool> values => Create(values, SavKind.Number, "F1.0", value => value ? 1 : 0),
        ReadOnlySeries<NaValue<bool>> values =>
            Create(values, SavKind.Number, "F1.0", value => value.IsNa ? double.NaN : value.Value ? 1 : 0),
        ReadOnlySeries<DateOnly> values => Create(values, SavKind.Date, "DATE11", value => SavTime.ToSeconds(value)),
        ReadOnlySeries<NaValue<DateOnly>> values =>
            Create(values, SavKind.Date, "DATE11", value => value.IsNa ? double.NaN : SavTime.ToSeconds(value.Value)),
        ReadOnlySeries<DateTime> values => Create(values, SavKind.DateTime, "DATETIME20", value => SavTime.ToSeconds(value)),
        ReadOnlySeries<NaValue<DateTime>> values =>
            Create(values, SavKind.DateTime, "DATETIME20", value => value.IsNa ? double.NaN : SavTime.ToSeconds(value.Value)),
        _ => null,
    };

    // Null if this cannot be the code of a column of numbers.
    internal static double? OfCode(SeriesValue code) => code.DataType switch
    {
        SeriesDataType.Float64 => code.ToFloat64(),
        SeriesDataType.Float32 => code.ToFloat32(),
        SeriesDataType.Int8 => code.ToInt8(),
        SeriesDataType.Int16 => code.ToInt16(),
        SeriesDataType.Int32 => code.ToInt32(),
        SeriesDataType.Int64 => Near(code.ToInt64()),
        SeriesDataType.UInt8 => code.ToUInt8(),
        SeriesDataType.UInt16 => code.ToUInt16(),
        SeriesDataType.UInt32 => code.ToUInt32(),
        SeriesDataType.UInt64 => Near(code.ToUInt64()),
        SeriesDataType.Decimal => Near(code.ToDecimal()),
        SeriesDataType.Bool => code.ToBoolean() ? 1 : 0,
        SeriesDataType.DateOnly => SavTime.ToSeconds(code.ToDateOnly()),
        SeriesDataType.DateTime => SavTime.ToSeconds(code.ToDateTime()),
        _ => null,
    };

    private static SavNumbers Numbers<T>(ReadOnlySeries<T> values, Func<T, double?> convert) where T : IEquatable<T> =>
        Create(values, SavKind.Number, "F8.2", convert);

    private static SavNumbers Whole<T>(ReadOnlySeries<T> values) where T : struct, IBinaryInteger<T> =>
        Create(values, SavKind.Number, WholeFormat<T>(), Near);

    private static SavNumbers Whole<T>(ReadOnlySeries<NaInt<T>> values)
        where T : struct, IBinaryInteger<T>, IMinMaxValue<T> =>
        Create(values, SavKind.Number, WholeFormat<T>(), value => value.IsNa ? double.NaN : Near((T)value));

    // Wide enough for each number of the type.
    private static string WholeFormat<T>() where T : IBinaryInteger<T> => T.Zero.GetByteCount() > sizeof(int) ? "F20.0" : "F11.0";

    private static SavNumbers Create<T>(ReadOnlySeries<T> values, SavKind kind, string format, Func<T, double?> convert)
        where T : IEquatable<T> => new(kind, format, row => convert(values[row]),
            values.HasValueLabels ? values.ValueLabels.Select(label => (convert(label.Value), label.Label)) : []);

    private static double? Near<T>(T value) where T : IBinaryInteger<T>
    {
        double number = double.CreateSaturating(value);
        return Math.Abs(number) < MaxWhole || new BigInteger(number) == BigInteger.CreateChecked(value) ? number : null;
    }

    // A decimal of up to 15 digits is the shortest text that gives its double, so whoever reads the file sees the same digits.
    // A cast back to decimal would give all the digits of the double instead.
    private static double? Near(decimal value)
    {
        double number = (double)value;
        return Math.Abs(number) < (double)decimal.MaxValue
            && decimal.Parse(number.ToString(CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture) == value
                ? number
                : null;
    }
}
