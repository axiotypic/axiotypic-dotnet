// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>Identifies a column by its name and exact element type. Holds no series or values.</summary>
public sealed class ColumnRef<T> : ColumnRef where T : IEquatable<T>
{
    internal ColumnRef(string name) : base(name, typeof(T))
    {
    }

    internal override bool Accepts(IReadOnlySeries series) => series is IReadOnlySeries<T>;

    /// <summary>Selects rows where the value is neither null, NA nor floating-point NaN. Infinities are present.</summary>
    public RowPredicate IsPresent() => Matches(static value => !CategorySet.IsMissing(value));

    /// <summary>Tests each value once in row order, including missing values.</summary>
    /// <remarks>If the predicate throws, selection stops and propagates the exception.</remarks>
    public RowPredicate Matches(Func<T, bool> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return Test(value => predicate(value), null);
    }

    /// <summary>Tests values in order. A null result means unknown. The policy applies to the final condition.</summary>
    /// <remarks>The default policy throws <see cref="InvalidOperationException"/> at the first unknown final result.
    /// An exception from the predicate stops selection and propagates to the caller.</remarks>
    public RowPredicate MatchesNullable(Func<T, bool?> predicate, UnknownRowPolicy unknown = UnknownRowPolicy.Reject)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return Test(value => predicate(value), unknown);
    }

    private RowPredicate Test(Func<T, Trilean> test, UnknownRowPolicy? unknown) => new(columns =>
    {
        var values = columns.Bind(this);
        return i => test(values[i]);
    }, unknown);

    /// <summary>Calculates a replacement with the same name and type. The new values have no categories or labels.</summary>
    public ColumnExpression Map(Func<T, T> transform) => Map(Name, transform);

    /// <summary>Calculates a new named column. The function receives every value, including missing values.</summary>
    /// <remarks>The result has its own storage and no inherited categories or labels.
    /// If the transform throws, the operation stops and propagates the exception.</remarks>
    public ColumnExpression Map<TResult>(string name, Func<T, TResult> transform) where TResult : IEquatable<TResult>
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(transform);
        Series.ThrowIfNotSupported<TResult>();
        return new(name, index =>
        {
            var values = index.Values(this);
            var result = new TResult[values.Length];
            for (var i = 0; i < result.Length; i++)
            {
                result[i] = transform(values[i]);
            }

            return new ReadOnlySeries<TResult>(result, name);
        });
    }
}
