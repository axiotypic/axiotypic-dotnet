// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Reads and writes the rows of a kernel one vector at a time.</summary>
/// <remarks>
/// The count is the number of rows in the vector. At the end it can be less than the vector holds, and then the other
/// lanes read zeros and write nothing. Every row therefore takes the same steps, wherever it is.
/// </remarks>
internal static class Lanes
{
    /// <summary>Loads consecutive rows.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector<double> Load(ReadOnlySpan<double> values, int first, int count) =>
        count == Vector<double>.Count ? new(values[first..]) : LoadLast(values.Slice(first, count));

    /// <summary>Loads consecutive rows, or a single value that all rows share.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector<double> LoadShared(ReadOnlySpan<double> values, int first, int count) =>
        values.Length == 1 ? new(values[0]) : Load(values, first, count);

    /// <summary>Writes consecutive rows.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Store(Vector<double> vector, Span<double> destination, int first, int count)
    {
        if (count == Vector<double>.Count)
        {
            vector.CopyTo(destination[first..]);
            return;
        }

        for (var lane = 0; lane < count; lane++)
        {
            destination[first + lane] = vector[lane];
        }
    }

    /// <summary>Adds each row to its target. A target that all rows share takes them in row order.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Accumulate(Span<double> target, int first, int count, Vector<double> values)
    {
        if (target.Length != 1)
        {
            Store(Load(target, first, count) + values, target, first, count);
            return;
        }

        var sum = target[0];
        for (var lane = 0; lane < count; lane++)
        {
            sum += values[lane];
        }

        target[0] = sum;
    }

    // Selects one value at a time. A vector load from values that were just written to the stack would have to wait for them.
    private static Vector<double> LoadLast(ReadOnlySpan<double> values)
    {
        var vector = Vector<double>.Zero;
        for (var lane = 0; lane < values.Length; lane++)
        {
            vector = Vector.ConditionalSelect(
                Vector.Equals(Vector<long>.Indices, new Vector<long>(lane)), new Vector<double>(values[lane]), vector);
        }

        return vector;
    }
}
