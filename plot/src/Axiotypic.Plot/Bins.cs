// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Plot;

/// <summary>Explicit histogram intervals. Each includes its left edge. Only the last includes its right edge.</summary>
public sealed class Bins
{
    private Bins(ImmutableArray<ExactNumber> limits, bool fromDouble, PreparedColumn lower, PreparedColumn upper)
    {
        Limits = limits;
        FromDouble = fromDouble;
        Lower = lower;
        Upper = upper;
    }

    internal ImmutableArray<ExactNumber> Limits { get; }

    /// <summary>Gets whether the edges are doubles. A density calculated from them is then rounded in the summary.</summary>
    internal bool FromDouble { get; }

    internal PreparedColumn Lower { get; }

    internal PreparedColumn Upper { get; }

    /// <summary>Copies two or more finite edges in strictly increasing order.</summary>
    /// <exception cref="ArgumentException">The edges do not meet these conditions.</exception>
    public static Bins Edges(ReadOnlySpan<double> edges) => Create(edges);

    /// <summary>Copies the edges without converting the numbers to doubles.</summary>
    /// <exception cref="ArgumentException">Supply at least two finite, strictly increasing numbers of a supported type.</exception>
    public static Bins Edges<T>(T[] edges)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(edges);
        return Create<T>(edges);
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return obj is Bins other && Lower.Equals(other.Lower) && Upper.Equals(other.Upper);
    }

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Lower, Upper);

    private static Bins Create<T>(ReadOnlySpan<T> edges)
        where T : notnull
    {
        if (edges.Length < 2 || NumberReader.Find<T>() is not { } reader)
        {
            throw new ArgumentException("Give at least two numeric edges.", nameof(edges));
        }

        var limits = ImmutableArray.CreateBuilder<ExactNumber>(edges.Length);
        foreach (var edge in edges)
        {
            if (!reader.IsFinite(edge))
            {
                throw new ArgumentException("Edges must be finite.", nameof(edges));
            }

            var limit = reader.ToExact(edge);
            if (limits.Count > 0 && limits[^1].CompareTo(limit) >= 0)
            {
                throw new ArgumentException("Edges must be strictly increasing.", nameof(edges));
            }

            limits.Add(limit);
        }

        return new(limits.MoveToImmutable(), reader.IsBinaryFloat, new PreparedColumn<T>("lower", Column.Copy(edges[..^1])),
            new PreparedColumn<T>("upper", Column.Copy(edges[1..])));
    }
}
