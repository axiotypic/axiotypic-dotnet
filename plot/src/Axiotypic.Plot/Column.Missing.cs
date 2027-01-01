// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Axiotypic.Plot;

public static partial class Column
{
    /// <summary>Copies an array, with a flag for each value that says whether it is present.</summary>
    /// <remarks>
    /// Use this when the values have no way to say that one is missing, or to leave some of them out. A value with a false flag
    /// is missing, whatever it is. A value that is missing in itself, such as NaN, stays missing with a true flag.
    /// </remarks>
    /// <typeparam name="T">The type of the values.</typeparam>
    /// <param name="values">
    /// The values. One with a false flag is copied, but comparing and plotting the column ignore it, so it can be a placeholder.
    /// </param>
    /// <param name="present">True for each value that is present, and false for each one that is missing.</param>
    /// <exception cref="ArgumentNullException">An array is null.</exception>
    /// <exception cref="ArgumentException">The arrays have different lengths.</exception>
    // C# prefers a span for a collection expression and an array for an array. Without this, a call with one of each is ambiguous.
    [OverloadResolutionPriority(1)]
    public static Column<T> Copy<T>(T[] values, bool[] present)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(present);

        // AsSpan rejects an array whose own type is more derived, such as a string[] passed as an object[].
        return Copy(new ReadOnlySpan<T>(values), present);
    }

    /// <summary>Copies a span, with a flag for each value that says whether it is present.</summary>
    /// <inheritdoc cref="Copy{T}(T[], bool[])" path="/remarks"/>
    /// <typeparam name="T">The type of the values.</typeparam>
    /// <param name="values">
    /// The values. One with a false flag is copied, but comparing and plotting the column ignore it, so it can be a placeholder.
    /// </param>
    /// <param name="present">True for each value that is present, and false for each one that is missing.</param>
    /// <exception cref="ArgumentException">The spans have different lengths.</exception>
    public static Column<T> Copy<T>(ReadOnlySpan<T> values, ReadOnlySpan<bool> present)
        where T : notnull
    {
        return values.Length == present.Length
            ? new([.. values], present: present)
            : throw new ArgumentException(
                $"Give one flag for each value. The number of values is {values.Length}, and the number of flags is {present.Length}.", nameof(present));
    }

    /// <summary>Copies an array of values that can be null. A null is a missing value.</summary>
    /// <typeparam name="T">The type of the values without null.</typeparam>
    /// <exception cref="ArgumentNullException"><paramref name="values"/> is null.</exception>
    public static Column<T> FromNullable<T>(T?[] values)
        where T : struct
    {
        ArgumentNullException.ThrowIfNull(values);
        return FromNullable<T>(values.AsSpan());
    }

    /// <summary>Copies a span of values that can be null. A null is a missing value.</summary>
    /// <typeparam name="T">The type of the values without null.</typeparam>
    public static Column<T> FromNullable<T>(ReadOnlySpan<T?> values)
        where T : struct
    {
        var copy = new T[values.Length];
        var present = new bool[values.Length];
        for (var row = 0; row < values.Length; row++)
        {
            copy[row] = values[row].GetValueOrDefault();
            present[row] = values[row].HasValue;
        }

        return new(ImmutableCollectionsMarshal.AsImmutableArray(copy), present: present);
    }

    /// <summary>Copies an array of objects or text that can be null. A null is a missing value.</summary>
    /// <remarks>Empty text is present.</remarks>
    /// <typeparam name="T">The type of the values without null.</typeparam>
    /// <exception cref="ArgumentNullException"><paramref name="values"/> is null.</exception>
    public static Column<T> FromNullable<T>(T?[] values)
        where T : class
    {
        // A column can hold a null, which is then a missing value.
        return Copy<T>(values!);
    }

    /// <summary>Copies a span of objects or text that can be null. A null is a missing value.</summary>
    /// <remarks>Empty text is present.</remarks>
    /// <typeparam name="T">The type of the values without null.</typeparam>
    public static Column<T> FromNullable<T>(ReadOnlySpan<T?> values)
        where T : class
    {
        // A column can hold a null, which is then a missing value.
        return Copy<T>(values!);
    }
}
