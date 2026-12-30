// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Import;

// The type that a reader supplies for each type of column. SQL Server, PostgreSQL and SQLite can all store each one, and
// it holds every value of the column exactly. The README lists them. As in FieldTypes, each generic type is closed at
// compile time, which Native AOT needs.
internal static class OutputTypes
{
    private static readonly Dictionary<Type, Func<IReadOnlySeries, string, bool, OutputColumn>> s_types = Create();

    internal static bool TryBind(IReadOnlySeries series, string name, bool keepNaN, [NotNullWhen(true)] out OutputColumn? column)
    {
        column = s_types.TryGetValue(series.ItemType, out var bind) ? bind(series, name, keepNaN) : null;
        return column is not null;
    }

    private static Dictionary<Type, Func<IReadOnlySeries, string, bool, OutputColumn>> Create()
    {
        var types = new Dictionary<Type, Func<IReadOnlySeries, string, bool, OutputColumn>>();
        Integer<sbyte, short>(static value => value);
        Integer<byte, byte>(static value => value);
        Integer<short, short>(static value => value);
        Integer<ushort, int>(static value => value);
        Integer<int, int>(static value => value);
        Integer<uint, long>(static value => value);
        Integer<long, long>(static value => value);
        Integer<ulong, decimal>(static value => value);
        Integer<DateTime64, DateTime>(static value => value.UtcDateTime);
        Float<Half, float>(static value => (float)value);
        Float<float, float>(static value => value);
        Float<double, double>(static value => value);
        Value<bool, bool>(static value => value);
        Value<char, string>(static value => value.ToString());
        Value<string, string>(static value => value);
        Value<DateOnly, DateOnly>(static value => value);
        Value<DateTime, DateTime>(static value => value);
        Value<DateTimeOffset, DateTimeOffset>(static value => value);
        Value<decimal, decimal>(static value => value);
        return types;

        // No common type holds the range of a 128-bit integer. A decimal stops near 7.9e28.

        void Integer<T, [DynamicallyAccessedMembers(OutputColumn.FieldMembers)] TValue>(Func<T, TValue> convert)
            where T : struct, IBinaryInteger<T>, IMinMaxValue<T> where TValue : notnull
        {
            Add(static _ => null, convert);
            Add<NaInt<T>, TValue>(static _ => static value => value.IsNa, value => convert((T)value));
        }

        // NaN in a NaFloat<T> means missing, so only a plain column can keep it.
        void Float<T, [DynamicallyAccessedMembers(OutputColumn.FieldMembers)] TValue>(Func<T, TValue> convert)
            where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T> where TValue : notnull
        {
            Add(static keepNaN => keepNaN ? null : T.IsNaN, convert);
            Add<NaFloat<T>, TValue>(static _ => static value => value.IsNa, value => convert(value));
        }

        // A series of strings can hold a null reference.
        void Value<T, [DynamicallyAccessedMembers(OutputColumn.FieldMembers)] TValue>(Func<T, TValue> convert)
            where T : IEquatable<T>, IComparable<T>, ISpanParsable<T> where TValue : notnull
        {
            Add(static _ => default(T) is null ? static value => value is null : null, convert);
            Add<NaValue<T>, TValue>(static _ => static value => value.IsNa, value => convert(value.Value));
        }

        void Add<T, [DynamicallyAccessedMembers(OutputColumn.FieldMembers)] TValue>(
            Func<bool, Func<T, bool>?> isNull, Func<T, TValue> convert) where T : IEquatable<T> where TValue : notnull =>
            types.Add(typeof(T), (series, name, keepNaN) =>
                new OutputColumn<T, TValue>((IReadOnlySeries<T>)series, name, isNull(keepNaN), convert));
    }
}
