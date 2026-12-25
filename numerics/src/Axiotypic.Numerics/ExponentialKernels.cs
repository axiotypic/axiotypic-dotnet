// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

/// <summary>
/// <see cref="TensorPrimitives"/> calls that take exponentials, with results that do not depend on the address of the
/// data.
/// </summary>
/// <remarks>
/// <para>
/// For <see cref="double"/>, TensorPrimitives calculates a whole hardware vector with <see cref="Math.Exp"/> if any
/// element in it is NaN or beyond ±708. The two methods round differently, and the address decides which elements share a
/// vector. These kernels calculate each such element alone with <see cref="Math.Exp"/>, so it does not affect the others.
/// TensorPrimitives has no such step for <see cref="float"/>, and does not use vectors of the other types that a series
/// holds, except to calculate <see cref="Half"/> in <see cref="float"/>.
/// </para>
/// <para>
/// .NET 11.0.1 has this fault, reported at https://github.com/dotnet/runtime/issues/139831. Once all supported runtimes
/// give the same bits regardless of neighboring values, only the sigmoid overflow check will still be needed.
/// </para>
/// </remarks>
internal static class ExponentialKernels
{
    // Lower than the 708 of TensorPrimitives, in case another version changes it.
    private const double OrdinaryExponent = 700;

    // How many values to copy to the stack at a time.
    private const int Chunk = 256;

    /// <summary>
    /// Writes e raised to each value. The destination may be the input, but must not overlap it in any other way.
    /// </summary>
    public static void Exp<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : struct, IExponentialFunctions<T>
    {
        if (typeof(T) == typeof(double))
        {
            var values = SpanViews.As<T, double>(x);
            if (!AllOrdinary(values))
            {
                ExpWithExtremes(values, SpanViews.As<T, double>(destination));
                return;
            }
        }

        TensorPrimitives.Exp(x, destination);
    }

    /// <summary>
    /// Writes <c>1 / (1 + exp(-x))</c> for each value. The input must not be empty or overlap the destination.
    /// </summary>
    public static void Sigmoid<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : struct, IExponentialFunctions<T>
    {
        if (typeof(T) == typeof(double))
        {
            var values = SpanViews.As<T, double>(x);
            if (!AllOrdinary(values))
            {
                SigmoidWithExtremes(values, SpanViews.As<T, double>(destination));
                return;
            }
        }

        TensorPrimitives.Sigmoid(x, destination);
        if (typeof(T) == typeof(float))
        {
            // exp(-x) can overflow while exp(x) still fits. In that tail 1 + exp(x) rounds to one.
            var values = SpanViews.As<T, float>(x);
            var output = SpanViews.As<T, float>(destination)[..x.Length];
            for (var i = output.IndexOf(0f); i >= 0; i = output.IndexOf(0f))
            {
                output[i] = (float)Math.Exp(values[i]);
                output = output[(i + 1)..];
                values = values[(i + 1)..];
            }
        }
    }

    // MaxAbs returns NaN if there is one, which is not ordinary.
    private static bool AllOrdinary(ReadOnlySpan<double> x) => VectorKernels.MaxAbs(x) <= OrdinaryExponent;

    private static bool IsOrdinary(double value) => Math.Abs(value) <= OrdinaryExponent;

    private static void ExpWithExtremes(ReadOnlySpan<double> x, Span<double> destination)
    {
        // Refuse a short destination before writing to it.
        destination = destination[..x.Length];

        // The destination may be the input, so keep the extreme values.
        Span<double> scratch = stackalloc double[Math.Min(x.Length, Chunk)];
        while (!x.IsEmpty)
        {
            // TensorPrimitives.Exp uses Math.Exp for a span of one value, so do not leave one alone at the end.
            var length = x.Length == Chunk + 1 ? Chunk - 1 : Math.Min(x.Length, Chunk);
            var values = scratch[..length];
            var output = destination[..length];
            x[..length].CopyTo(values);
            CopyOrdinary(values, output);
            TensorPrimitives.Exp(output, output);
            for (var i = NextExtreme(values, 0); i < length; i = NextExtreme(values, i + 1))
            {
                output[i] = Math.Exp(values[i]);
            }

            x = x[length..];
            destination = destination[length..];
        }
    }

    private static void SigmoidWithExtremes(ReadOnlySpan<double> x, Span<double> destination)
    {
        // As for Exp. A longer destination keeps the values after the results.
        destination = destination[..x.Length];
        CopyOrdinary(x, destination);
        TensorPrimitives.Sigmoid(destination, destination);
        for (var i = NextExtreme(x, 0); i < x.Length; i = NextExtreme(x, i + 1))
        {
            // In the negative tail 1 + exp(x) rounds to one, and exp(-x) can overflow.
            destination[i] = x[i] < 0 ? Math.Exp(x[i]) : 1 / (1 + Math.Exp(-x[i]));
        }
    }

    // Copies each ordinary value, and writes zero in place of the others.
    private static void CopyOrdinary(ReadOnlySpan<double> x, Span<double> destination)
    {
        var limit = new Vector<double>(OrdinaryExponent);
        var i = 0;
        for (; i <= x.Length - Vector<double>.Count; i += Vector<double>.Count)
        {
            var values = new Vector<double>(x[i..]);
            var ordinary = Vector.LessThanOrEqual(Vector.Abs(values), limit);
            Vector.ConditionalSelect(ordinary, values, Vector<double>.Zero).CopyTo(destination[i..]);
        }

        for (; i < x.Length; i++)
        {
            destination[i] = IsOrdinary(x[i]) ? x[i] : 0;
        }
    }

    // Returns the index of the first extreme value from the start index on, or the length if there is none.
    private static int NextExtreme(ReadOnlySpan<double> x, int start)
    {
        var limit = new Vector<double>(OrdinaryExponent);
        while (start <= x.Length - Vector<double>.Count
            && Vector.LessThanOrEqualAll(Vector.Abs(new Vector<double>(x[start..])), limit))
        {
            start += Vector<double>.Count;
        }

        while (start < x.Length && IsOrdinary(x[start]))
        {
            start++;
        }

        return start;
    }
}
