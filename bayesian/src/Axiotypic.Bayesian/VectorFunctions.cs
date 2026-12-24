// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Bayesian;

/// <summary>Elementwise functions built on the TensorPrimitives exponential and logarithm.</summary>
/// <remarks>
/// Each kernel applies the same formula as the scalar code it replaces. Only the exponential and logarithm
/// differ: their vector approximations are within a few units in the last place of <see cref="Math"/>.
/// The result for an element does not depend on the address of the data or on the values beside it.
/// </remarks>
internal static class VectorFunctions
{
    // Scratch for intermediate results, small enough for the stack.
    private const int Chunk = 256;

    // TensorPrimitives.Exp calculates a whole hardware vector with Math.Exp if any element in it is NaN or beyond
    // ±708. The two methods round differently, and the address decides which elements share a vector. This limit is
    // lower, in case another version of the library changes its own.
    private const double OrdinaryExponent = 700;

    /// <summary>
    /// Writes e raised to each value. The destination may be the input, but must not overlap it in any other way.
    /// </summary>
    public static void Exp(ReadOnlySpan<double> x, Span<double> destination)
    {
        // MaxMagnitude keeps the sign of the value. It returns NaN if there is one, which fails the comparison.
        if (x.IsEmpty || Math.Abs(TensorPrimitives.MaxMagnitude(x)) <= OrdinaryExponent)
        {
            TensorPrimitives.Exp(x, destination);
            return;
        }

        ExpWithExtremes(x, destination);
    }

    /// <summary>Writes the inverse logit, choosing the form that stays accurate in each tail.</summary>
    public static void Logistic(ReadOnlySpan<double> x, Span<double> destination)
    {
        Span<double> scratch = stackalloc double[Math.Min(Chunk, x.Length)];
        for (var start = 0; start < x.Length; start += Chunk)
        {
            var length = Math.Min(Chunk, x.Length - start);
            var logits = x.Slice(start, length);
            var output = destination.Slice(start, length);
            var denominator = scratch[..length];
            Tail(logits, output);
            TensorPrimitives.Add(output, 1.0, denominator);
            for (var i = 0; i < length; i++)
            {
                output[i] = logits[i] < 0 ? output[i] : 1;
            }

            TensorPrimitives.Divide(output, denominator, output);
        }
    }

    /// <summary>Writes min(x, 0) − log(1 + exp(−|x|)), the log probability of success.</summary>
    public static void LogLogistic(ReadOnlySpan<double> x, Span<double> destination)
    {
        Span<double> scratch = stackalloc double[2 * Math.Min(Chunk, x.Length)];
        for (var start = 0; start < x.Length; start += Chunk)
        {
            var length = Math.Min(Chunk, x.Length - start);
            var logits = x.Slice(start, length);
            var output = destination.Slice(start, length);
            var sum = scratch[..length];
            Tail(logits, output);
            LogOnePlus(output, sum, sum, scratch.Slice(length, length));
            TensorPrimitives.Min(logits, 0.0, output);
            TensorPrimitives.Subtract(output, sum, output);
        }
    }

    /// <summary>Writes log(1 + x). The destination may be the input.</summary>
    public static void LogOnePlus(ReadOnlySpan<double> x, Span<double> destination)
    {
        Span<double> scratch = stackalloc double[2 * Math.Min(Chunk, x.Length)];
        for (var start = 0; start < x.Length; start += Chunk)
        {
            var length = Math.Min(Chunk, x.Length - start);
            LogOnePlus(x.Slice(start, length), destination.Slice(start, length), scratch[..length], scratch.Slice(length, length));
        }
    }

    /// <summary>Returns the sum of exp(shift − x) over the values, or zero for none.</summary>
    public static double SumOfExponentials(double shift, ReadOnlySpan<double> x)
    {
        Span<double> scratch = stackalloc double[Math.Min(Chunk, x.Length)];
        var total = 0.0;
        for (var start = 0; start < x.Length; start += Chunk)
        {
            var terms = scratch[..Math.Min(Chunk, x.Length - start)];
            TensorPrimitives.Subtract(shift, x.Slice(start, terms.Length), terms);
            Exp(terms, terms);
            total += TensorPrimitives.Sum(terms);
        }

        return total;
    }

    /// <summary>Adds upstream × σ′(x) to the target, keeping small derivatives in the positive tail.</summary>
    public static void AccumulateLogisticDerivative(Span<double> target, ReadOnlySpan<double> upstream,
        ReadOnlySpan<double> x)
    {
        Span<double> scratch = stackalloc double[2 * Math.Min(Chunk, x.Length)];
        for (var start = 0; start < x.Length; start += Chunk)
        {
            var length = Math.Min(Chunk, x.Length - start);
            var tail = scratch[..length];
            var denominator = scratch.Slice(length, length);
            Tail(x.Slice(start, length), tail);
            TensorPrimitives.Add(tail, 1.0, denominator);
            TensorPrimitives.Multiply(denominator, denominator, denominator);
            TensorPrimitives.Divide(tail, denominator, tail);
            TensorPrimitives.MultiplyAdd(upstream.Slice(start, length), tail, target.Slice(start, length),
                target.Slice(start, length));
        }
    }

    /// <summary>Adds upstream × σ(−x), the derivative of the log probability of success, to the target.</summary>
    public static void AccumulateLogLogisticDerivative(Span<double> target, ReadOnlySpan<double> upstream,
        ReadOnlySpan<double> x)
    {
        Span<double> scratch = stackalloc double[2 * Math.Min(Chunk, x.Length)];
        for (var start = 0; start < x.Length; start += Chunk)
        {
            var length = Math.Min(Chunk, x.Length - start);
            var logits = x.Slice(start, length);
            var probability = scratch[..length];
            var denominator = scratch.Slice(length, length);
            Tail(logits, probability);
            TensorPrimitives.Add(probability, 1.0, denominator);
            for (var i = 0; i < length; i++)
            {
                probability[i] = logits[i] > 0 ? probability[i] : 1;
            }

            TensorPrimitives.Divide(probability, denominator, probability);
            TensorPrimitives.MultiplyAdd(upstream.Slice(start, length), probability, target.Slice(start, length),
                target.Slice(start, length));
        }
    }

    // log(1 + x), correcting the rounding error in 1 + x as CompiledModel.LogOnePlus does. The
    // destination may be the input or the sum, which is scratch like the correction.
    private static void LogOnePlus(ReadOnlySpan<double> x, Span<double> destination, Span<double> sum, Span<double> correction)
    {
        TensorPrimitives.Add(x, 1.0, sum);
        TensorPrimitives.Subtract(sum, 1.0, correction);
        TensorPrimitives.Subtract(correction, x, correction);
        TensorPrimitives.Divide(correction, sum, correction);
        TensorPrimitives.Log(sum, sum);
        TensorPrimitives.Subtract(sum, correction, destination);
    }

    // Writes exp(−|x|), which never overflows.
    private static void Tail(ReadOnlySpan<double> x, Span<double> destination)
    {
        TensorPrimitives.CopySign(x, -1.0, destination);
        Exp(destination, destination);
    }

    // Calculates each value beyond the limit alone, so that no ordinary value shares a vector with one.
    private static void ExpWithExtremes(ReadOnlySpan<double> x, Span<double> destination)
    {
        // TensorPrimitives.Exp uses Math.Exp for a span of one value. A second value keeps the last value of a
        // longer input on the vector path, wherever the chunks end.
        Span<double> scratch = stackalloc double[Math.Clamp(x.Length, 2, Chunk)];
        for (var start = 0; start < x.Length; start += Chunk)
        {
            var values = x.Slice(start, Math.Min(Chunk, x.Length - start));
            var output = destination.Slice(start, values.Length);
            var ordinary = scratch[..Math.Max(2, values.Length)];
            ordinary.Clear();
            for (var i = 0; i < values.Length; i++)
            {
                ordinary[i] = Math.Abs(values[i]) <= OrdinaryExponent ? values[i] : 0;
            }

            TensorPrimitives.Exp(ordinary, ordinary);
            for (var i = 0; i < values.Length; i++)
            {
                output[i] = Math.Abs(values[i]) <= OrdinaryExponent ? ordinary[i] : Math.Exp(values[i]);
            }
        }
    }
}
