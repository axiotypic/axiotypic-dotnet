// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

public static partial class FrameColumnExtensions
{
    /// <summary>Copies a column into a type that can hold missing values, keeping its name, categories and labels.</summary>
    /// <remarks>Integers and DateTime64 become NaInt values. Text, characters, Booleans, decimals, DateOnly, DateTime and
    /// DateTimeOffset become NaValue values. Null text becomes NA. Types that already support NA or NaN stay the same.
    /// The copy retains the category order and comparison rules, including those of unused levels.</remarks>
    /// <exception cref="ArgumentNullException">The column reference is null.</exception>
    /// <exception cref="OverflowException">When evaluated, a value, category or label key is the maximum integer
    /// of its type, which NaInt reserves for NA.</exception>
    public static ColumnExpression AllowMissing(this ColumnRef column)
    {
        ArgumentNullException.ThrowIfNull(column);
        column = column.Destination;
        return column switch
        {
            ColumnRef<sbyte> c => AllowMissingInteger(c),
            ColumnRef<byte> c => AllowMissingInteger(c),
            ColumnRef<short> c => AllowMissingInteger(c),
            ColumnRef<ushort> c => AllowMissingInteger(c),
            ColumnRef<int> c => AllowMissingInteger(c),
            ColumnRef<uint> c => AllowMissingInteger(c),
            ColumnRef<long> c => AllowMissingInteger(c),
            ColumnRef<ulong> c => AllowMissingInteger(c),
            ColumnRef<Int128> c => AllowMissingInteger(c),
            ColumnRef<UInt128> c => AllowMissingInteger(c),
            ColumnRef<DateTime64> c => AllowMissingInteger(c),
            ColumnRef<string> c => AllowMissingValue(c),
            ColumnRef<char> c => AllowMissingValue(c),
            ColumnRef<bool> c => AllowMissingValue(c),
            ColumnRef<decimal> c => AllowMissingValue(c),
            ColumnRef<DateOnly> c => AllowMissingValue(c),
            ColumnRef<DateTime> c => AllowMissingValue(c),
            ColumnRef<DateTimeOffset> c => AllowMissingValue(c),
            _ => new(column.Name, index =>
            {
                var source = index[index.Require(column, "frame")].Series;
                return Series.OperationsFor(source).Copy(source, [], snapshot: true);
            }),
        };
    }

    private static ColumnExpression AllowMissingInteger<T>(ColumnRef<T> column)
        where T : struct, IBinaryInteger<T>, IMinMaxValue<T> =>
        Wrap<T, NaInt<T>>(column, value => NaInt<T>.TryFromValue(value, out var result) ? result :
            throw new OverflowException($"Column '{MessageText.Describe(column.Name)}' contains {T.MaxValue}, which is reserved for NA."));

    private static ColumnExpression AllowMissingValue<T>(ColumnRef<T> column)
        where T : IEquatable<T>, IComparable<T>, ISpanParsable<T> =>
        Wrap<T, NaValue<T>>(column, static value => value);

    private static ColumnExpression Wrap<T, TResult>(ColumnRef<T> column, Func<T, TResult> convert)
        where T : IEquatable<T>
        where TResult : struct, INaValue<TResult, T> =>
        new(column.Name, index =>
        {
            var source = index.Typed(column);
            var categories = FrameSeries<T>.Categories(source, "frame");
            var rules = FrameKeys.Rules(categories, "frame");
            // Normalize before wrapping so a sorted set and a hash set with the same text rules still match.
            var membership = FrameSeries<T>.Membership(rules);
            CategoryComparers<TResult> wrapped = membership switch
            {
                { Sort: { } order } => new(Sort: new WrappedOrder<T, TResult>(order)),
                { Equality: var equality } when equality == EqualityComparer<T>.Default =>
                    new(SeededEqualityComparer<TResult>.Instance ?? EqualityComparer<TResult>.Default),
                { Equality: IComparer<T> order } => new(new WrappedComparison<T, TResult>(membership.Equality, order)),
                _ => new(new WrappedEquality<T, TResult>(membership.Equality!)),
            };
            return TranslateValues(source, categories, wrapped with { IsExplicit = rules.IsExplicit }, convert, merge: false);
        });

    // Two independent conversions with the same comparer must still be usable as a pair of join keys.
    private record WrappedEquality<T, TResult>(IEqualityComparer<T> Inner) : IEqualityComparer<TResult>
        where T : IEquatable<T>
        where TResult : struct, INaValue<TResult, T>
    {
        public bool Equals(TResult x, TResult y) =>
            x.IsNa || y.IsNa ? x.IsNa == y.IsNa : Inner.Equals(x.Value, y.Value);

        public int GetHashCode(TResult obj) => obj.IsNa ? 0 : Inner.GetHashCode(obj.Value);
    }

    private sealed record WrappedComparison<T, TResult>(IEqualityComparer<T> Inner, IComparer<T> Order)
        : WrappedEquality<T, TResult>(Inner), IComparer<TResult>
        where T : IEquatable<T>
        where TResult : struct, INaValue<TResult, T>
    {
        public int Compare(TResult x, TResult y) =>
            x.IsNa || y.IsNa ? y.IsNa.CompareTo(x.IsNa) : Order.Compare(x.Value, y.Value);
    }

    private sealed record WrappedOrder<T, TResult>(IComparer<T> Inner) : IComparer<TResult>
        where T : IEquatable<T>
        where TResult : struct, INaValue<TResult, T>
    {
        public int Compare(TResult x, TResult y) =>
            x.IsNa || y.IsNa ? y.IsNa.CompareTo(x.IsNa) : Inner.Compare(x.Value, y.Value);
    }
}
