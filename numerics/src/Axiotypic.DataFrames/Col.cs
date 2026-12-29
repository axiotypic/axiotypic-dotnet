// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>Makes typed column references, calculations and row conditions for use with any frame.</summary>
/// <remarks>Each operation binds all its inputs by name and exact type before the first row.
/// Functions receive values in row order, including missing values. If a function throws, the operation
/// stops and propagates the exception.</remarks>
public static class Col
{
    /// <summary>Requires one column with this name and element type. Names are compared ordinally without trimming.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    /// <exception cref="ArgumentException">The name is blank or a series cannot hold <typeparamref name="T"/>.</exception>
    public static ColumnRef<T> Named<T>(string name) where T : IEquatable<T>
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Series.ThrowIfNotSupported<T>();
        return new(name);
    }

    /// <summary>Calculates a named column from two values per row. The result owns its values and has no categories or labels.</summary>
    /// <exception cref="ArgumentNullException">A reference, the name or the function is null.</exception>
    /// <exception cref="ArgumentException">The name is blank or the result type is unsupported.</exception>
    public static ColumnExpression Map<TFirst, TSecond, TResult>(
        ColumnRef<TFirst> first, ColumnRef<TSecond> second, string name, Func<TFirst, TSecond, TResult> transform)
        where TFirst : IEquatable<TFirst> where TSecond : IEquatable<TSecond> where TResult : IEquatable<TResult>
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(transform);
        Series.ThrowIfNotSupported<TResult>();
        return new(name, index =>
        {
            var firstColumn = index.Typed(first);
            var secondColumn = index.Typed(second);
            var a = FrameSeries<TFirst>.Values(firstColumn, "frame");
            var b = FrameSeries<TSecond>.Values(secondColumn, "frame");
            var result = new TResult[index.RowCount];
            for (var i = 0; i < result.Length; i++)
            {
                result[i] = transform(a[i], b[i]);
            }

            return new ReadOnlySeries<TResult>(result, name);
        });
    }

    /// <summary>Calculates a named column from three values per row. The result owns its values and has no categories or labels.</summary>
    /// <exception cref="ArgumentNullException">A reference, the name or the function is null.</exception>
    /// <exception cref="ArgumentException">The name is blank or the result type is unsupported.</exception>
    public static ColumnExpression Map<TFirst, TSecond, TThird, TResult>(
        ColumnRef<TFirst> first, ColumnRef<TSecond> second, ColumnRef<TThird> third,
        string name, Func<TFirst, TSecond, TThird, TResult> transform)
        where TFirst : IEquatable<TFirst> where TSecond : IEquatable<TSecond>
        where TThird : IEquatable<TThird> where TResult : IEquatable<TResult>
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        ArgumentNullException.ThrowIfNull(third);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(transform);
        Series.ThrowIfNotSupported<TResult>();
        return new(name, index =>
        {
            var firstColumn = index.Typed(first);
            var secondColumn = index.Typed(second);
            var thirdColumn = index.Typed(third);
            var a = FrameSeries<TFirst>.Values(firstColumn, "frame");
            var b = FrameSeries<TSecond>.Values(secondColumn, "frame");
            var c = FrameSeries<TThird>.Values(thirdColumn, "frame");
            var result = new TResult[index.RowCount];
            for (var i = 0; i < result.Length; i++)
            {
                result[i] = transform(a[i], b[i], c[i]);
            }

            return new ReadOnlySeries<TResult>(result, name);
        });
    }

    /// <summary>Tests two values per row, including missing values.</summary>
    /// <exception cref="ArgumentNullException">A reference or the predicate is null.</exception>
    public static RowPredicate Matches<TFirst, TSecond>(
        ColumnRef<TFirst> first, ColumnRef<TSecond> second, Func<TFirst, TSecond, bool> predicate)
        where TFirst : IEquatable<TFirst> where TSecond : IEquatable<TSecond>
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return Test(first, second, (a, b) => predicate(a, b), null);
    }

    /// <summary>Tests three values per row, including missing values.</summary>
    /// <exception cref="ArgumentNullException">A reference or the predicate is null.</exception>
    public static RowPredicate Matches<TFirst, TSecond, TThird>(
        ColumnRef<TFirst> first, ColumnRef<TSecond> second, ColumnRef<TThird> third,
        Func<TFirst, TSecond, TThird, bool> predicate)
        where TFirst : IEquatable<TFirst> where TSecond : IEquatable<TSecond> where TThird : IEquatable<TThird>
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return Test(first, second, third, (a, b, c) => predicate(a, b, c), null);
    }

    /// <summary>Tests two values per row. Rejects an unknown final result.</summary>
    /// <exception cref="ArgumentNullException">A reference or the predicate is null.</exception>
    public static RowPredicate MatchesNullable<TFirst, TSecond>(
        ColumnRef<TFirst> first, ColumnRef<TSecond> second, Func<TFirst, TSecond, bool?> predicate)
        where TFirst : IEquatable<TFirst> where TSecond : IEquatable<TSecond> =>
        MatchesNullable(first, second, predicate, UnknownRowPolicy.Reject);

    /// <summary>Tests two values per row. A null result means unknown. The policy applies to the final condition.</summary>
    /// <exception cref="ArgumentNullException">A reference or the predicate is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The policy is undefined.</exception>
    public static RowPredicate MatchesNullable<TFirst, TSecond>(
        ColumnRef<TFirst> first, ColumnRef<TSecond> second, Func<TFirst, TSecond, bool?> predicate,
        UnknownRowPolicy unknown)
        where TFirst : IEquatable<TFirst> where TSecond : IEquatable<TSecond>
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return Test(first, second, (a, b) => predicate(a, b), unknown);
    }

    /// <summary>Tests three values per row. Rejects an unknown final result.</summary>
    /// <exception cref="ArgumentNullException">A reference or the predicate is null.</exception>
    public static RowPredicate MatchesNullable<TFirst, TSecond, TThird>(
        ColumnRef<TFirst> first, ColumnRef<TSecond> second, ColumnRef<TThird> third,
        Func<TFirst, TSecond, TThird, bool?> predicate)
        where TFirst : IEquatable<TFirst> where TSecond : IEquatable<TSecond> where TThird : IEquatable<TThird> =>
        MatchesNullable(first, second, third, predicate, UnknownRowPolicy.Reject);

    /// <summary>Tests three values per row. A null result means unknown. The policy applies to the final condition.</summary>
    /// <exception cref="ArgumentNullException">A reference or the predicate is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The policy is undefined.</exception>
    public static RowPredicate MatchesNullable<TFirst, TSecond, TThird>(
        ColumnRef<TFirst> first, ColumnRef<TSecond> second, ColumnRef<TThird> third,
        Func<TFirst, TSecond, TThird, bool?> predicate, UnknownRowPolicy unknown)
        where TFirst : IEquatable<TFirst> where TSecond : IEquatable<TSecond> where TThird : IEquatable<TThird>
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return Test(first, second, third, (a, b, c) => predicate(a, b, c), unknown);
    }

    private static RowPredicate Test<TFirst, TSecond>(
        ColumnRef<TFirst> first, ColumnRef<TSecond> second, Func<TFirst, TSecond, Trilean> test, UnknownRowPolicy? unknown)
        where TFirst : IEquatable<TFirst> where TSecond : IEquatable<TSecond>
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        return new(columns =>
        {
            var a = columns.Bind(first);
            var b = columns.Bind(second);
            return i => test(a[i], b[i]);
        }, unknown);
    }

    private static RowPredicate Test<TFirst, TSecond, TThird>(
        ColumnRef<TFirst> first, ColumnRef<TSecond> second, ColumnRef<TThird> third,
        Func<TFirst, TSecond, TThird, Trilean> test, UnknownRowPolicy? unknown)
        where TFirst : IEquatable<TFirst> where TSecond : IEquatable<TSecond> where TThird : IEquatable<TThird>
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        ArgumentNullException.ThrowIfNull(third);
        return new(columns =>
        {
            var a = columns.Bind(first);
            var b = columns.Bind(second);
            var c = columns.Bind(third);
            return i => test(a[i], b[i], c[i]);
        }, unknown);
    }
}
