// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace Axiotypic.DataFrames;

/// <summary>An ordered list of zero-based positions in an input of a given length. Positions may repeat.</summary>
/// <remarks>The selection owns its positions. It checks lengths, but cannot tell two inputs of equal length apart.</remarks>
public sealed class RowSelection
{
    private readonly int[] _indices;

    private RowSelection(int inputLength, int[] indices)
    {
        InputLength = inputLength;
        _indices = indices;
        // Each caller transfers a fresh array. Array.AsReadOnly would expose it through ICollection.SyncRoot.
        Indices = ImmutableCollectionsMarshal.AsImmutableArray(indices);
    }

    /// <summary>Gets the number of rows expected in the input.</summary>
    public int InputLength { get; }

    /// <summary>Gets the number of output rows, including repeats.</summary>
    public int Count => _indices.Length;

    /// <summary>Gets the original position of each output row.</summary>
    public IReadOnlyList<int> Indices { get; }

    /// <summary>Validates and copies the positions. The caller can then change the array.</summary>
    public static RowSelection Create(int inputLength, int[] indices)
    {
        ArgumentNullException.ThrowIfNull(indices);
        return Create(inputLength, indices.AsSpan());
    }

    /// <summary>Validates and copies the positions in output order.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The length is negative or a position lies outside the input.</exception>
    public static RowSelection Create(int inputLength, ReadOnlySpan<int> indices)
    {
        Validate(inputLength, indices);
        return new(inputLength, indices.ToArray());
    }

    /// <summary>Returns the positions of the true entries, in input order.</summary>
    public static RowSelection FromMask(bool[] mask)
    {
        ArgumentNullException.ThrowIfNull(mask);
        return FromMask(mask.AsSpan());
    }

    /// <summary>Returns the positions of the true entries, in input order.</summary>
    public static RowSelection FromMask(ReadOnlySpan<bool> mask)
    {
        // Native data can use any nonzero byte for true. Count zeros so the size agrees with the branch below.
        var indices = new int[mask.Length - mask.Count(false)];
        var next = 0;
        for (var i = 0; i < mask.Length; i++)
        {
            if (mask[i])
            {
                indices[next++] = i;
            }
        }

        return new(mask.Length, indices);
    }

    /// <summary>Combines this selection with a selection of its result. Returns positions in the original input.</summary>
    /// <exception cref="ArgumentException">The next selection expects a different number of rows.</exception>
    public RowSelection Then(RowSelection next)
    {
        ArgumentNullException.ThrowIfNull(next);
        next.RequireLength(Count, nameof(next));
        return new(InputLength, Gather<int>(_indices, next._indices));
    }

    /// <summary>Copies the selected elements of an aligned array, such as weights or source row numbers.</summary>
    public T[] Apply<T>(T[] values)
    {
        ArgumentNullException.ThrowIfNull(values);
        return Apply<T>(values.AsSpan());
    }

    /// <summary>Copies the selected elements in output order.</summary>
    /// <exception cref="ArgumentException">The input length differs from <see cref="InputLength"/>.</exception>
    public T[] Apply<T>(ReadOnlySpan<T> values)
    {
        RequireLength(values.Length, nameof(values));
        return Gather(values, _indices);
    }

    internal static (RowSelection Selected, RowSelection Remaining) Partition(ReadOnlySpan<bool> mask)
    {
        var remaining = new int[mask.Count(false)];
        var selected = new int[mask.Length - remaining.Length];
        int take = 0;
        int skip = 0;
        for (int i = 0; i < mask.Length; i++)
        {
            if (mask[i])
            {
                selected[take++] = i;
            }
            else
            {
                remaining[skip++] = i;
            }
        }

        return (new(mask.Length, selected), new(mask.Length, remaining));
    }

    internal void RequireLength(int length, string parameter)
    {
        if (length != InputLength)
        {
            throw new ArgumentException($"The selection expects {InputLength} input rows but received {length}.", parameter);
        }
    }

    internal static void Validate(int inputLength, ReadOnlySpan<int> indices)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(inputLength);
        for (var i = 0; i < indices.Length; i++)
        {
            if (indices[i] < 0 || indices[i] >= inputLength)
            {
                throw new ArgumentOutOfRangeException(nameof(indices), indices[i],
                    $"Position {i} must refer to a row in [0, {inputLength}).");
            }
        }
    }

    internal static T[] Gather<T>(ReadOnlySpan<T> values, ReadOnlySpan<int> indices)
    {
        var result = new T[indices.Length];
        for (var i = 0; i < indices.Length; i++)
        {
            result[i] = values[indices[i]];
        }

        return result;
    }

    internal ReadOnlySpan<int> Positions => _indices;

    internal static RowSelection Where(int rowCount, Func<int, Trilean> predicate, UnknownRowHandling unknown)
    {
        // A byte per row lets us size the position array without calling the predicate twice.
        var mask = new bool[rowCount];
        for (var i = 0; i < rowCount; i++)
        {
            mask[i] = predicate(i).ToNullableBoolean() ?? (unknown switch
            {
                UnknownRowHandling.Keep => true,
                UnknownRowHandling.Discard => false,
                _ => throw new InvalidOperationException($"The predicate returned an unknown result at row {i}."),
            });
        }

        return FromMask(mask);
    }
}
