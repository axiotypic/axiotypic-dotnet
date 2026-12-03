// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Axiotypic.Collections.Generic;

namespace Axiotypic.Numerics;

/// <summary>
/// Span access for contiguous enumerable sources used by Numerics.
/// </summary>
internal static class NumericsEnumerableExtensions
{
    // Adapted from https://github.com/dotnet/runtime/blob/21b4a8585362c1bc12d545b63e62a0d9dd4e8673/src/libraries/System.Linq/src/System/Linq/Enumerable.cs#L27C18-L27C18
    // Copyright (c) .NET Foundation and Contributors. Licensed under the MIT License. See THIRD-PARTY-NOTICES.txt.

    /// <summary>
    /// Validates that source is not null and then tries to extract a span from the source.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)] // fast type checks that don't add a lot of overhead
    public static bool TryGetSpan<TSource>(this IEnumerable<TSource> source, out ReadOnlySpan<TSource> span)
        where TSource : struct
    {
        ArgumentNullException.ThrowIfNull(source);

        var type = source.GetType();

        if (type == typeof(TSource[]))
        {
            span = (TSource[])source;
        }
        else if (type == typeof(List<TSource>))
        {
            span = CollectionsMarshal.AsSpan((List<TSource>)source);
        }
        else if (type == typeof(ListCollection<TSource>))
        {
            span = ((ListCollection<TSource>)source).AsSpan();
        }
        else if (type == typeof(ReadOnlyListCollection<TSource>))
        {
            span = ((ReadOnlyListCollection<TSource>)source).AsSpan();
        }
        else if (type == typeof(ValueCollection<TSource>))
        {
            span = ((ValueCollection<TSource>)source).AsSpan();
        }
        else if (type == typeof(ReadOnlyValueCollection<TSource>))
        {
            span = ((ReadOnlyValueCollection<TSource>)source).AsSpan();
        }
        else
        {
            span = default;
            return false;
        }

        return true;
    }

    /// <summary>
    /// Copies the data from a jagged array to a new 2-dimensional array.
    /// </summary>
    /// <exception cref="ArgumentException">A row is null or has a different length from the first row.</exception>
#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional
    public static T[,] ToArray2D<T>(this T[][] data)
    {
        ArgumentNullException.ThrowIfNull(data);

        if (data.Length == 0)
        {
            return new T[0, 0];
        }

        var rows = data.GetLength(0);
        var columns = data[0]?.Length
            ?? throw new ArgumentException("Every row must be non-null.", nameof(data));

        for (var i = 1; i < rows; i++)
        {
            if (data[i] is null || data[i].Length != columns)
            {
                throw new ArgumentException("Every row must be non-null and have the same length.", nameof(data));
            }
        }

        var result = new T[rows, columns];

        for (var i = 0; i < rows; i++)
        {
            var row = data[i];

            for (var j = 0; j < columns; j++)
            {
                result[i, j] = row[j];
            }
        }

        return result;
    }
#pragma warning restore CA1814
}
