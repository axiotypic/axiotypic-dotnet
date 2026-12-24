// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Numerics;

namespace Axiotypic.Plot;

/// <summary>The edges between the bins of a histogram. They never change, and threads can share them.</summary>
/// <remarks>
/// A bin includes its left edge and not its right one. The last bin includes both. Two values of this type are equal when they
/// have equal edges in the same number type.
/// </remarks>
public sealed class Bins
{
    private readonly Func<string, Range, PreparedColumn> _slice;

    private Bins(Type valueType, ImmutableArray<ExactNumber> exact, Func<string, Range, PreparedColumn> slice)
    {
        ValueType = valueType;
        Exact = exact;
        _slice = slice;
    }

    internal Type ValueType { get; }

    /// <summary>Gets the edges without rounding, from the lowest to the highest. There are at least two.</summary>
    internal ImmutableArray<ExactNumber> Exact { get; }

    internal int Count => Exact.Length - 1;

    /// <summary>Makes bins from their edges, and copies them.</summary>
    /// <typeparam name="T">A number type that a linear axis takes. The values can have another one.</typeparam>
    /// <param name="edges">The edges, from the lowest to the highest. Each must be greater than the one before.</param>
    /// <exception cref="ArgumentNullException"><paramref name="edges"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// There are fewer than two edges, one is missing or infinite, they do not increase, or a linear axis does not take their type.
    /// </exception>
    public static Bins Edges<T>(T[] edges)
        where T : INumber<T>
    {
        ArgumentNullException.ThrowIfNull(edges);
        return Create(Column.Copy(edges));
    }

    /// <inheritdoc cref="Edges{T}(T[])"/>
    public static Bins Edges<T>(ReadOnlySpan<T> edges)
        where T : INumber<T>
    {
        return Create(Column.Copy(edges));
    }

    /// <summary>Says whether other bins have equal edges in the same number type.</summary>
    public override bool Equals(object? obj)
    {
        return ReferenceEquals(this, obj)
            || (obj is Bins other && ValueType == other.ValueType && Exact.AsSpan().SequenceEqual(other.Exact.AsSpan()));
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return HashCode.Combine(ValueType, Exact.Length, Exact[0], Exact[^1]);
    }

    /// <summary>Returns the lower edge of each bin, in the caller's own type.</summary>
    internal PreparedColumn Lower(string name)
    {
        return _slice(name, ..^1);
    }

    /// <summary>Returns the upper edge of each bin, in the caller's own type.</summary>
    internal PreparedColumn Upper(string name)
    {
        return _slice(name, 1..);
    }

    private static Bins Create<T>(Column<T> edges)
        where T : INumber<T>
    {
        if (NumberReader.Find<T>() is not { } reader)
        {
            throw new ArgumentException($"A linear axis takes no {typeof(T).Name} values, so they cannot be edges.", nameof(edges));
        }

        var values = edges.Values;
        if (values.Length < 2)
        {
            throw new ArgumentException($"A histogram needs at least two edges, but there are {values.Length}.", nameof(edges));
        }

        var exact = ImmutableArray.CreateBuilder<ExactNumber>(values.Length);
        for (var i = 0; i < values.Length; i++)
        {
            if (!edges.IsValid(i) || !reader.IsFinite(values[i]))
            {
                throw new ArgumentException($"Edge {i} is missing or infinite.", nameof(edges));
            }

            exact.Add(reader.ToExact(values[i]));
            if (i > 0 && exact[i].CompareTo(exact[i - 1]) <= 0)
            {
                throw new ArgumentException(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Each edge must be greater than the one before, but edge {i} is {values[i]} and edge {i - 1} is {values[i - 1]}."),
                    nameof(edges));
            }
        }

        return new(typeof(T), exact.MoveToImmutable(), (name, part) => new PreparedColumn<T>(name, Column.Share(values[part])));
    }
}
