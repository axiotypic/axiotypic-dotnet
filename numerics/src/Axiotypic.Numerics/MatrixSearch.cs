// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using Axiotypic.Numerics.LinearAlgebra;
using CommunityToolkit.HighPerformance;

namespace Axiotypic.Numerics;

/// <summary>
/// Searches a two-dimensional span by rows, for the matrix search extensions.
/// </summary>
internal static class MatrixSearch
{
    public static bool Contains<T>(ReadOnlySpan2D<T> span2D, T value)
        where T : struct, IEquatable<T>
    {
        if (span2D.TryGetSpan(out var span))
        {
            return span.Contains(value);
        }

        for (var r = 0; r < span2D.Height; r++)
        {
            if (span2D.GetRowSpan(r).Contains(value))
            {
                return true;
            }
        }

        return false;
    }

    public static bool ContainsAny<T>(ReadOnlySpan2D<T> span2D, ReadOnlySpan<T> values)
        where T : struct, IEquatable<T>
    {
        if (span2D.TryGetSpan(out var span))
        {
            return span.ContainsAny(values);
        }

        for (var r = 0; r < span2D.Height; r++)
        {
            if (span2D.GetRowSpan(r).ContainsAny(values))
            {
                return true;
            }
        }

        return false;
    }

    public static bool ContainsAny<T>(ReadOnlySpan2D<T> span2D, SearchValues<T> values)
        where T : struct, IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(values);
        if (span2D.TryGetSpan(out var span))
        {
            return span.ContainsAny(values);
        }

        for (var r = 0; r < span2D.Height; r++)
        {
            if (span2D.GetRowSpan(r).ContainsAny(values))
            {
                return true;
            }
        }

        return false;
    }

    public static MatrixIndex IndexOf<T>(ReadOnlySpan2D<T> span2D, T value)
        where T : struct, IEquatable<T>
    {
        if (span2D.TryGetSpan(out var span))
        {
            var index = span.IndexOf(value);

            if (index >= 0)
            {
                return new(index / span2D.Width, index % span2D.Width);
            }
        }
        else
        {
            for (var r = 0; r < span2D.Height; r++)
            {
                var index = span2D.GetRowSpan(r).IndexOf(value);

                if (index >= 0)
                {
                    return new(r, index);
                }
            }
        }

        return new(-1, -1);
    }

    public static ReadOnlySpan<MatrixIndex> RowIndexesOf<T>(ReadOnlySpan2D<T> span2D, T value)
        where T : struct, IEquatable<T>
    {
        var indexes = new MatrixIndex[span2D.Height];

        for (var r = 0; r < span2D.Height; r++)
        {
            indexes[r] = new(r, span2D.GetRowSpan(r).IndexOf(value));
        }

        return indexes;
    }

    public static ReadOnlySpan<MatrixIndex> RowIndexesOfAny<T>(ReadOnlySpan2D<T> span2D, ReadOnlySpan<T> values)
        where T : struct, IEquatable<T>
    {
        var indexes = new MatrixIndex[span2D.Height];

        for (var r = 0; r < span2D.Height; r++)
        {
            indexes[r] = new(r, span2D.GetRowSpan(r).IndexOfAny(values));
        }

        return indexes;
    }

    public static ReadOnlySpan<MatrixIndex> RowIndexesOfAny<T>(ReadOnlySpan2D<T> span2D, SearchValues<T> values)
        where T : struct, IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(values);
        var indexes = new MatrixIndex[span2D.Height];

        for (var r = 0; r < span2D.Height; r++)
        {
            indexes[r] = new(r, span2D.GetRowSpan(r).IndexOfAny(values));
        }

        return indexes;
    }
}
