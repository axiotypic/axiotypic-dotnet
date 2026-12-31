// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Elementwise functions built on the TensorPrimitives exponential and logarithm.</summary>
/// <remarks>
/// The vector approximations of the exponential and the logarithm are within a few units in the last place of
/// <see cref="Math"/>.
/// The result for an element does not depend on the address of the data or on the values beside it, because
/// <see cref="ExponentialKernels"/> takes the exponentials. An element that is alone in its span can round differently from
/// one in a longer span.
/// </remarks>
internal static class VectorFunctions
{
    // Scratch for intermediate results, small enough for the stack.
    private const int Chunk = 256;

    /// <summary>Writes the inverse logit, choosing the form that stays accurate in each tail.</summary>
    public static void Logistic(ReadOnlySpan<double> x, Span<double> destination)
    {
        for (var start = 0; start < x.Length; start += Chunk)
        {
            var length = Math.Min(Chunk, x.Length - start);
            Logistic(x.Slice(start, length), destination.Slice(start, length), complement: false);
        }
    }

    // Both σ(x) and σ(−x) divide by 1 + exp(−|x|). Select the numerator and divide in one pass.
    private static void Logistic(ReadOnlySpan<double> x, Span<double> output, bool complement)
    {
        Tail(x, output);
        var i = 0;
        if (Vector.IsHardwareAccelerated)
        {
            for (; i <= x.Length - Vector<double>.Count; i += Vector<double>.Count)
            {
                var logits = new Vector<double>(x[i..]);
                var tail = new Vector<double>(output[i..]);
                var small = complement
                    ? Vector.GreaterThan(logits, Vector<double>.Zero)
                    : Vector.LessThan(logits, Vector<double>.Zero);
                var numerator = Vector.ConditionalSelect(small, tail, Vector<double>.One);
                (numerator / (Vector<double>.One + tail)).CopyTo(output[i..]);
            }
        }

        for (; i < x.Length; i++)
        {
            var tail = output[i];
            var small = complement ? x[i] > 0 : x[i] < 0;
            output[i] = (small ? tail : 1) / (1 + tail);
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
            PinnedPrimitives.Min(logits, 0.0, output);
            PinnedPrimitives.Subtract(output, sum, output);
        }
    }

    /// <summary>
    /// Returns log(1 + x). Unlike double.LogP1, it corrects the rounding error in 1 + x, including when the sum rounds to 1.
    /// </summary>
    public static double LogOnePlus(double x)
    {
        var sum = 1 + x;
        return Math.Log(sum) - (((sum - 1) - x) / sum);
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
            PinnedPrimitives.Subtract(shift, x.Slice(start, terms.Length), terms);
            ExponentialKernels.Exp(terms, terms);
            total += PinnedPrimitives.Sum(terms);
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
            PinnedPrimitives.Add(tail, 1.0, denominator);
            PinnedPrimitives.Multiply(denominator, denominator, denominator);
            PinnedPrimitives.Divide(tail, denominator, tail);
            AccumulateExponentialSlopes(target.Slice(start, length), upstream.Slice(start, length), x.Slice(start, length), tail);
        }
    }

    /// <summary>Adds upstream × σ(−x), the derivative of the log probability of success, to the target.</summary>
    public static void AccumulateLogLogisticDerivative(Span<double> target, ReadOnlySpan<double> upstream,
        ReadOnlySpan<double> x)
    {
        Span<double> scratch = stackalloc double[Math.Min(Chunk, x.Length)];
        for (var start = 0; start < x.Length; start += Chunk)
        {
            var length = Math.Min(Chunk, x.Length - start);
            var logits = x.Slice(start, length);
            var probability = scratch[..length];
            Logistic(logits, probability, complement: true);
            AccumulateExponentialSlopes(target.Slice(start, length), upstream.Slice(start, length), logits, probability);
        }
    }

    // For exp(x), σ(x), ln σ(x) and the shares of a log-sum, a subnormal or zero slope is exp(−|x|)
    // to working precision. A large weight can bring the product back into range even if the slope rounded to zero.
    internal static void AccumulateExponentialSlopes(Span<double> target, ReadOnlySpan<double> upstream,
        ReadOnlySpan<double> x, ReadOnlySpan<double> slopes)
    {
        if (slopes.Length >= VectorKernels.MinimumLength && TensorPrimitives.IsNormalAll(slopes))
        {
            VectorKernels.AccumulateProduct(target, upstream, slopes);
            return;
        }

        for (var i = 0; i < slopes.Length; i++)
        {
            target[target.Length == 1 ? 0 : i] += slopes[i] < DoubleConstants.SmallestNormal
                ? GammaFunctions.ScaledExp(-Math.Abs(x[i]), upstream[i], 1) : upstream[i] * slopes[i];
        }
    }

    // log(1 + x), correcting the rounding error in 1 + x as the scalar method does. The
    // destination may be the input or the sum, which is scratch like the correction.
    private static void LogOnePlus(ReadOnlySpan<double> x, Span<double> destination, Span<double> sum, Span<double> correction)
    {
        PinnedPrimitives.Add(x, 1.0, sum);
        PinnedPrimitives.Subtract(sum, 1.0, correction);
        PinnedPrimitives.Subtract(correction, x, correction);
        PinnedPrimitives.Divide(correction, sum, correction);
        PinnedPrimitives.Log(sum, sum);
        PinnedPrimitives.Subtract(sum, correction, destination);
    }

    // Writes exp(−|x|), which never overflows.
    internal static void Tail(ReadOnlySpan<double> x, Span<double> destination)
    {
        PinnedPrimitives.CopySign(x, -1.0, destination);
        ExponentialKernels.Exp(destination, destination);
    }
}
