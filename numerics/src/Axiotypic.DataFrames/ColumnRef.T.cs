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

    /// <summary>Selects rows where the value is null, NA or floating-point NaN, as <see cref="ColumnProfile.MissingCount"/>
    /// counts them. Infinities are present.</summary>
    public RowPredicate IsMissing() => Matches(static value => CategorySet.IsMissing(value));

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

    /// <summary>Builds a named summary from the present values of each group, in input order.</summary>
    /// <remarks>The function receives a nonempty span valid only during the call. Its result has no inherited
    /// categories or labels. A missing input skips the call and gives a missing result unless you specify
    /// <see cref="Missing.Omit"/>. A group with no present values always skips the call. If the result type
    /// cannot hold a required missing value, evaluation throws <see cref="InvalidOperationException"/>.
    /// An exception from the function stops evaluation and propagates to the caller.</remarks>
    /// <exception cref="ArgumentException">The name is blank or the result type is unsupported.</exception>
    /// <exception cref="ArgumentNullException">The name or function is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The missing value rule is unknown.</exception>
    public GroupSummary Summarize<TResult>(string name, Func<ReadOnlySpan<T>, TResult> calculate,
        Missing missing = Missing.Propagate) where TResult : IEquatable<TResult>
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(calculate);
        Series.ThrowIfNotSupported<TResult>();
        return FrameColumnExtensions.Reduce(this, name, missing, static value => value, calculate, numeric: false);
    }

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
