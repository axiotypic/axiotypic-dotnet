// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Numerics;

namespace Axiotypic.Plot;

/// <summary>
/// A figure's own copy of a list of values. Make one with a method of <see cref="Column"/>. A column never changes, and
/// threads can share one.
/// </summary>
/// <remarks>
/// A column keeps every value in its original place, including the missing ones, so the position of a value is also its
/// row in the source. Null, a floating-point NaN and the NA of a type such as <see cref="NaInt{T}"/> are missing.
/// </remarks>
/// <typeparam name="T">The type of the values. Two columns drawn together can have different types.</typeparam>
public sealed class Column<T>
    where T : notnull
{
    // Null when every value is present, which is the usual case.
    private readonly bool[]? _isMissing;

    internal Column(ImmutableArray<T> values)
    {
        Values = values;
        for (var row = 0; row < values.Length; row++)
        {
            if (CategorySet.IsMissing(values[row]))
            {
                _isMissing ??= new bool[values.Length];
                _isMissing[row] = true;
            }
        }
    }

    /// <summary>Gets every value in source order. Check <see cref="IsValid"/> before using one.</summary>
    internal ImmutableArray<T> Values { get; }

    /// <summary>Says whether a source row has a value.</summary>
    internal bool IsValid(int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, Values.Length);
        return _isMissing is null || !_isMissing[row];
    }
}
