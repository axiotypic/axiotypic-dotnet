// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Axiotypic.Numerics;

public static partial class SpanPrimitives
{
    /// <summary>
    /// Divides the data into <c>destination.Length + 1</c> continuous intervals with equal
    /// probability and writes the cut points separating the intervals to
    /// <paramref name="destination"/>. A destination of three elements receives the quartiles.
    /// </summary>
    /// <remarks>
    /// <para>
    /// With <c>n</c> intervals, the i-th cut point is positioned at <c>(i/n) * (length + 1) - 1</c>
    /// in the sorted sequence. Positions outside the sample are clamped to its minimum or maximum;
    /// they are not extrapolated. A singleton therefore produces repeated copies of its value.
    /// </para>
    /// <para>
    /// Sorts a copy in a buffer rented from <see cref="ArrayPool{T}.Shared"/>.
    /// The destination may overlap the input.
    /// </para>
    /// </remarks>
    /// <exception cref="EmptySequenceException"><paramref name="span"/> is empty.</exception>
    /// <exception cref="ArgumentException"><paramref name="destination"/> is empty.</exception>
    public static void Quantiles<T>(ReadOnlySpan<T> span, Span<T> destination)
        where T : struct, IFloatingPointIeee754<T>
    {
        EmptySequenceException.ThrowIfEmpty(span);

        if (destination.IsEmpty)
        {
            throw new ArgumentException("The destination must hold at least one cut point.", nameof(destination));
        }

        var rented = ArrayPool<T>.Shared.Rent(span.Length);

        try
        {
            var sorted = rented.AsSpan(0, span.Length);
            span.CopyTo(sorted);
            sorted.Sort();
            QuantilesOfSorted(sorted, destination);
        }
        finally
        {
            // A number type can hold a reference, and the pool would keep it alive.
            ArrayPool<T>.Shared.Return(rented, clearArray: RuntimeHelpers.IsReferenceOrContainsReferences<T>());
        }
    }

    private static void QuantilesOfSorted<T>(ReadOnlySpan<T> sorted, Span<T> destination)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (T.IsNaN(sorted[0]))
        {
            destination.Fill(T.NaN);
            return;
        }

        // Index arithmetic is done in double to avoid overflowing narrow FP types
        // (e.g. Half) when sorted.Length or n exceeds the type's max finite value.
        // Only the final interpolation is performed in T.
        var n = destination.Length + 1.0;
        var lengthD = sorted.Length + 1.0;

        for (var i = 0; i < destination.Length; i++)
        {
            var h = (i + 1.0) * lengthD / n;
            var hFloor = Math.Floor(h);
            var j = (int)hFloor;
            var frac = h - hFloor;

            if (j < 1)
            {
                destination[i] = sorted[0];
            }
            else if (j >= sorted.Length)
            {
                destination[i] = sorted[^1];
            }
            else
            {
                var a = sorted[j - 1];
                var b = sorted[j];
                if (a == b || frac == 0.0)
                {
                    destination[i] = a;
                }
                else if (!T.IsFinite(a) || !T.IsFinite(b))
                {
                    // Interior weights can round to 0 or 1 in Half. Avoid
                    // multiplying a lone infinity by zero in that case.
                    destination[i] = a + b;
                }
                else
                {
                    var w = T.CreateChecked(frac);
                    var diff = b - a;
                    destination[i] = T.IsFinite(diff) ? a + (w * diff) : ((T.One - w) * a) + (w * b);
                }
            }
        }
    }
}
