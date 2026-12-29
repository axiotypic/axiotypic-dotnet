// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Adds numbers that are stored as natural logarithms, and returns the logarithm of the total.</summary>
/// <remarks>
/// The largest term is taken out first, so each exponential is at most 1 and the total cannot overflow or round to zero.
/// See Blanchard, Higham and Higham, Accurately computing the log-sum-exp and softmax functions (2021),
/// https://doi.org/10.1093/imanum/draa038. Minus infinity stands for a zero and changes nothing. Infinite terms that are
/// equal to the largest one count as ties. A NaN gives NaN.
/// </remarks>
internal static class LogSumKernels
{
    private const double SmallestNormal = 2.2250738585072014e-308;

    // Scratch for exponentials, small enough for the stack.
    private const int Chunk = 256;

    /// <summary>Returns ln Σ exp(x). No terms give minus infinity, the logarithm of zero.</summary>
    public static double LogSumExp(ReadOnlySpan<double> x)
    {
        var (maximum, logRatioSum) = LogSumExpParts(x);
        return maximum + logRatioSum;
    }

    // Normalizing log weights needs both parts. Adding them first can round away the entire log ratio sum.
    internal static (double Maximum, double LogRatioSum) LogSumExpParts(ReadOnlySpan<double> x)
    {
        if (x.IsEmpty)
        {
            return (double.NegativeInfinity, 0);
        }

        // This finds a NaN if there is one.
        var largest = TensorPrimitives.IndexOfMax(x);
        return (x[largest], double.IsFinite(x[largest]) ? VectorFunctions.LogOnePlus(SumOfOthers(x, largest)) : 0);
    }

    /// <summary>Adds upstream × exp(x) / Σ exp(x) to the target. These weights add up to one, also between ties.</summary>
    public static void AccumulateLogSumExpDerivative(Span<double> target, double upstream, ReadOnlySpan<double> x)
    {
        // The weights use the same total as each other. Dividing by exp(LogSumExp(x)) instead would leave its rounding
        // error in their sum, which is large for a large x.
        var largest = TensorPrimitives.IndexOfMax(x);
        var total = 1 + SumOfOthers(x, largest);
        Span<double> scratch = stackalloc double[Math.Min(Chunk, x.Length)];
        for (int start = 0, length; start < x.Length; start += length)
        {
            length = ChunkLength(x.Length - start);
            var weights = scratch[..length];
            Ratios(x.Slice(start, length), x[largest], weights);
            var output = target.Slice(start, length);
            for (var i = 0; i < weights.Length; i++)
            {
                var share = weights[i] / total;
                output[i] += share < SmallestNormal ? ScaledExp(upstream, x[start + i] - x[largest]) / total : upstream * share;
            }
        }
    }

    /// <summary>Writes ln(exp(x) + exp(y)) for each row. An operand with one value has it in every row.</summary>
    public static void LogAddExp(ReadOnlySpan<double> x, ReadOnlySpan<double> y, Span<double> destination)
    {
        Span<double> scratch = stackalloc double[Math.Min(Chunk, destination.Length)];
        for (var start = 0; start < destination.Length; start += Chunk)
        {
            var output = destination.Slice(start, Math.Min(Chunk, destination.Length - start));
            var tail = scratch[..output.Length];
            var left = Rows(x, start, output.Length);
            var right = Rows(y, start, output.Length);
            Difference(left, right, tail);
            PinnedPrimitives.CopySign(tail, -1.0, tail);
            ExponentialKernels.Exp(tail, tail);
            VectorFunctions.LogOnePlus(tail, tail);
            for (var i = 0; i < output.Length; i++)
            {
                output[i] = Math.Max(left[left.Length == 1 ? 0 : i], right[right.Length == 1 ? 0 : i]) + tail[i];
            }
        }
    }

    /// <summary>Adds the derivatives of <see cref="LogAddExp"/>. An empty target needs none.</summary>
    public static void AccumulateLogAddExpDerivatives(ReadOnlySpan<double> upstream, ReadOnlySpan<double> x,
        ReadOnlySpan<double> y, Span<double> dx, Span<double> dy)
    {
        Span<double> scratch = stackalloc double[2 * Math.Min(Chunk, upstream.Length)];
        for (var start = 0; start < upstream.Length; start += Chunk)
        {
            var rows = upstream.Slice(start, Math.Min(Chunk, upstream.Length - start));
            // The weight of x is the inverse logit of x − y.
            Accumulate(dx, x, y, rows, start, scratch[..(2 * rows.Length)]);
            Accumulate(dy, y, x, rows, start, scratch[..(2 * rows.Length)]);
        }

        static void Accumulate(Span<double> target, ReadOnlySpan<double> own, ReadOnlySpan<double> other,
            ReadOnlySpan<double> upstream, int start, Span<double> scratch)
        {
            if (target.IsEmpty)
            {
                return;
            }

            var differences = scratch[..upstream.Length];
            var weights = scratch[upstream.Length..];
            Difference(Rows(own, start, weights.Length), Rows(other, start, weights.Length), differences);
            VectorFunctions.Logistic(differences, weights);
            var output = target.Length == 1 ? target : target.Slice(start, weights.Length);
            if (TensorPrimitives.Min(weights) < SmallestNormal)
            {
                for (var i = 0; i < weights.Length; i++)
                {
                    // The other share is then 1.
                    if (weights[i] < SmallestNormal)
                    {
                        output[output.Length == 1 ? 0 : i] += ScaledExp(upstream[i], differences[i]);
                        weights[i] = 0;
                    }
                }
            }

            VectorKernels.AccumulateProduct(output, upstream, weights);
        }
    }

    // Returns upstream × exp(difference) where the exponential alone is too small for a normal number. The scale can bring
    // the product back into range, and a later division by a tiny probability needs its digits. The difference is minus
    // infinity for a log of zero, which stays zero.
    internal static double ScaledExp(double upstream, double difference)
    {
        var root = Math.Exp(difference / 4);
        return upstream * root * root * root * root;
    }

    // Writes x − y, or 0 for equal values. The difference of two equal infinities is NaN.
    private static void Difference(ReadOnlySpan<double> x, ReadOnlySpan<double> y, Span<double> destination)
    {
        var (sx, sy) = (x.Length == 1 ? 0 : 1, y.Length == 1 ? 0 : 1);
        for (var i = 0; i < destination.Length; i++)
        {
            var (left, right) = (x[i * sx], y[i * sy]);
            destination[i] = left == right ? 0 : left - right;
        }
    }

    private static ReadOnlySpan<double> Rows(ReadOnlySpan<double> values, int start, int count) =>
        values.Length == 1 ? values : values.Slice(start, count);

    // Adds exp(x − largest) over every other term. Terms that tie with the largest are 1, so many small terms could each
    // round away beside them. Pairs within a chunk, and the correction between chunks, keep them.
    private static double SumOfOthers(ReadOnlySpan<double> x, int largest)
    {
        Span<double> scratch = stackalloc double[Math.Min(Chunk, x.Length)];
        double total = 0, correction = 0;
        for (int start = 0, length; start < x.Length; start += length)
        {
            length = ChunkLength(x.Length - start);
            var ratios = scratch[..length];
            Ratios(x.Slice(start, length), x[largest], ratios);
            if (largest >= start && largest - start < ratios.Length)
            {
                ratios[largest - start] = 0;
            }

            // The rounding error of an addition is itself a double (Knuth, The Art of Computer Programming, volume 2,
            // section 4.2.2).
            var sum = SumOfPairs(ratios);
            var next = total + sum;
            var part = next - total;
            correction += (total - (next - part)) + (sum - part);
            total = next;
        }

        return total + correction;
    }

    // Adds the second half of the values to the first until one is left. The values are overwritten.
    private static double SumOfPairs(Span<double> values)
    {
        while (values.Length > 1)
        {
            var half = values.Length / 2;
            if (values.Length % 2 == 1)
            {
                values[0] += values[^1];
            }

            VectorKernels.Add(values[..half], values.Slice(half, half), values[..half]);
            values = values[..half];
        }

        return values[0];
    }

    // An exponential taken alone can round differently from one in a vector, and equal elements must have equal shares.
    // So this never leaves one element at the end, unless it is the only one.
    private static int ChunkLength(int remaining) => remaining == Chunk + 1 ? Chunk - 1 : Math.Min(Chunk, remaining);

    // Writes exp(x − largest), which is 1 for each tie.
    private static void Ratios(ReadOnlySpan<double> x, double largest, Span<double> destination)
    {
        Difference(x, new ReadOnlySpan<double>(in largest), destination);
        ExponentialKernels.Exp(destination, destination);
    }
}
