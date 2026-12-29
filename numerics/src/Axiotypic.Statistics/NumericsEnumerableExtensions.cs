// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Axiotypic.Collections.Generic;
using Axiotypic.DataFrames;

namespace Axiotypic.Statistics;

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
        where TSource : struct, IEquatable<TSource>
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
        else if (source is IReadOnlySeries<TSource> series)
        {
            span = series.AsReadOnlySpan();
        }
        else
        {
            span = default;
            return false;
        }

        return true;
    }
}
