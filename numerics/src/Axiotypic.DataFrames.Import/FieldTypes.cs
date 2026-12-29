// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Import;

// Close each typed reader at compile time, including the scalar path for NA columns.
// This avoids both reflection over record properties and runtime generic construction on Native AOT.
internal static class FieldTypes
{
    private static readonly Dictionary<Type, IFieldType> s_types = Create();

    internal static FieldType<T> For<T>() where T : IEquatable<T> => (FieldType<T>)s_types[typeof(T)];

    internal static IReaderField Resolve(ColumnRef column) =>
        column as IReaderField ?? s_types[column.ItemType].Default(column);

    private static Dictionary<Type, IFieldType> Create()
    {
        var types = new Dictionary<Type, IFieldType>();
        Integer<sbyte>();
        Integer<byte>();
        Integer<short>();
        Integer<ushort>();
        Integer<int>();
        Integer<uint>();
        Integer<long>();
        Integer<ulong>();
        Integer<Int128>();
        Integer<UInt128>();
        Integer<DateTime64>();
        Float<Half>();
        Float<float>();
        Float<double>();
        Value<bool>();
        Value<char>();
        Value<string>();
        Value<DateOnly>();
        Value<DateTime>();
        Value<DateTimeOffset>();
        Value<decimal>();
        return types;

        void Pair<T, TNa>(TNa missing, Func<T, TNa> wrap) where T : IEquatable<T> where TNa : IEquatable<TNa>
        {
            types.Add(typeof(T), new FieldType<T>(false, default!, null, null));
            types.Add(typeof(TNa), new FieldType<TNa>(true, missing, typeof(T),
                (ordinal, buffer) => new ReaderColumn<T, TNa>(ordinal, new(buffer, wrap))));
        }

        void Integer<T>() where T : struct, IBinaryInteger<T>, IMinMaxValue<T> =>
            Pair<T, NaInt<T>>(NaInt<T>.Na, static value =>
                NaInt<T>.TryFromValue(value, out var result) ? result : throw new OverflowException());

        void Float<T>() where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T> =>
            Pair<T, NaFloat<T>>(NaFloat<T>.Na, NaFloat<T>.FromValue);

        void Value<T>() where T : IEquatable<T>, IComparable<T>, ISpanParsable<T> =>
            Pair<T, NaValue<T>>(NaValue<T>.Na, static value => value);
    }
}

internal interface IFieldType
{
    IReaderField Default(ColumnRef column);
}

internal sealed record FieldType<T>(bool AllowsNull, T Missing, Type? Scalar,
    Func<int, ColumnBuffer<T>, ReaderColumn>? BindScalar) : IFieldType where T : IEquatable<T>
{
    public IReaderField Default(ColumnRef column) => ((ColumnRef<T>)column).Import();
}
