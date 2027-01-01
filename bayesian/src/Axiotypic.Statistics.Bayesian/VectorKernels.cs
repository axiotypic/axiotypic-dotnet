// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.Intrinsics;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Chooses between a <see cref="TensorPrimitives"/> kernel and a scalar loop by span length.</summary>
/// <remarks>
/// Both paths give the same result, so the choice affects only speed. The arithmetic kernels broadcast an
/// operand of length one. A sum of <see cref="MinimumLength"/> or more elements into a target of length one adds them
/// in the order of <see cref="InterleavedSums"/>, because in element order each addition would wait for the one before.
/// </remarks>
internal static class VectorKernels
{
    /// <summary>The shortest span for which a TensorPrimitives call is faster than a scalar loop.</summary>
    public const int MinimumLength = 16;

    /// <summary>Writes x + y.</summary>
    public static void Add(ReadOnlySpan<double> x, ReadOnlySpan<double> y, Span<double> destination)
    {
        if (destination.Length < MinimumLength)
        {
            var (sx, sy) = (Stride(x), Stride(y));
            for (var i = 0; i < destination.Length; i++)
            {
                destination[i] = x[i * sx] + y[i * sy];
            }
        }
        else if (x.Length == 1)
        {
            // Addition commutes exactly.
            PinnedPrimitives.Add(y, x[0], destination);
        }
        else if (y.Length == 1)
        {
            PinnedPrimitives.Add(x, y[0], destination);
        }
        else
        {
            PinnedPrimitives.Add(x, y, destination);
        }
    }

    /// <summary>Writes x − y.</summary>
    public static void Subtract(ReadOnlySpan<double> x, ReadOnlySpan<double> y, Span<double> destination)
    {
        if (destination.Length < MinimumLength)
        {
            var (sx, sy) = (Stride(x), Stride(y));
            for (var i = 0; i < destination.Length; i++)
            {
                destination[i] = x[i * sx] - y[i * sy];
            }
        }
        else if (x.Length == 1)
        {
            PinnedPrimitives.Subtract(x[0], y, destination);
        }
        else if (y.Length == 1)
        {
            PinnedPrimitives.Subtract(x, y[0], destination);
        }
        else
        {
            PinnedPrimitives.Subtract(x, y, destination);
        }
    }

    /// <summary>Writes x × y.</summary>
    public static void Multiply(ReadOnlySpan<double> x, ReadOnlySpan<double> y, Span<double> destination)
    {
        if (destination.Length < MinimumLength)
        {
            var (sx, sy) = (Stride(x), Stride(y));
            for (var i = 0; i < destination.Length; i++)
            {
                destination[i] = x[i * sx] * y[i * sy];
            }
        }
        else if (x.Length == 1)
        {
            // Multiplication commutes exactly.
            PinnedPrimitives.Multiply(y, x[0], destination);
        }
        else if (y.Length == 1)
        {
            PinnedPrimitives.Multiply(x, y[0], destination);
        }
        else
        {
            PinnedPrimitives.Multiply(x, y, destination);
        }
    }

    /// <summary>Writes x ÷ y.</summary>
    public static void Divide(ReadOnlySpan<double> x, ReadOnlySpan<double> y, Span<double> destination)
    {
        if (destination.Length < MinimumLength)
        {
            var (sx, sy) = (Stride(x), Stride(y));
            for (var i = 0; i < destination.Length; i++)
            {
                destination[i] = x[i * sx] / y[i * sy];
            }
        }
        else if (x.Length == 1)
        {
            PinnedPrimitives.Divide(x[0], y, destination);
        }
        else if (y.Length == 1)
        {
            PinnedPrimitives.Divide(x, y[0], destination);
        }
        else
        {
            PinnedPrimitives.Divide(x, y, destination);
        }
    }

    /// <summary>Writes the larger or smaller value of each pair, including the sign of a zero.</summary>
    public static void Extremum(ReadOnlySpan<double> x, ReadOnlySpan<double> y, Span<double> destination, bool maximum)
    {
        var (sx, sy) = (Stride(x), Stride(y));
        for (var i = 0; i < destination.Length; i++)
        {
            var left = x[i * sx];
            var right = y[i * sy];
            destination[i] = maximum ? Math.Max(left, right) : Math.Min(left, right);
        }
    }

    /// <summary>Adds each weight to the selected operand, or half to each at a tie.</summary>
    public static void AccumulateExtremumDerivatives(ReadOnlySpan<double> upstream, ReadOnlySpan<double> x,
        ReadOnlySpan<double> y, ReadOnlySpan<double> output, Span<double> dx, Span<double> dy)
    {
        // Both operands can be the same node. Splitting a tiny weight and adding the halves back can lose it.
        if (dx == dy)
        {
            Accumulate(dx, upstream);
            return;
        }

        var (sx, sy) = (Stride(x), Stride(y));
        for (var i = 0; i < upstream.Length; i++)
        {
            var left = x[i * sx];
            var right = y[i * sy];
            var weight = left == right ? 0.5 * upstream[i] : upstream[i];
            if (!dx.IsEmpty && left == output[i])
            {
                dx[i * sx] += weight;
            }

            if (!dy.IsEmpty && right == output[i])
            {
                dy[i * sy] += weight;
            }
        }
    }

    /// <summary>Writes −x.</summary>
    public static void Negate(ReadOnlySpan<double> x, Span<double> destination)
    {
        if (destination.Length < MinimumLength)
        {
            for (var i = 0; i < destination.Length; i++)
            {
                destination[i] = -x[i];
            }
        }
        else
        {
            PinnedPrimitives.Negate(x, destination);
        }
    }

    /// <summary>Adds each upstream value to the target, or the sum of the upstream values to a single target.</summary>
    public static void Accumulate(Span<double> target, ReadOnlySpan<double> upstream)
    {
        if (target.Length == 1 && upstream.Length != 1)
        {
            AddToSingle(target, 1, upstream, default);
        }
        else
        {
            Add(target, upstream, target);
        }
    }

    /// <summary>Subtracts each upstream value from the target, or their sum from a single target.</summary>
    public static void AccumulateNegated(Span<double> target, ReadOnlySpan<double> upstream)
    {
        if (target.Length == 1 && upstream.Length != 1)
        {
            AddToSingle(target, -1, upstream, default);
        }
        else
        {
            Subtract(target, upstream, target);
        }
    }

    // A slope at a tiny rate, scale or mean can overflow even when its weighted contribution fits.
    internal static double WeightedRatio(double weight, double numerator, double denominator)
    {
        var slope = numerator / denominator;
        if (double.IsFinite(slope))
        {
            return weight * slope;
        }

        // If the product would lose precision at the bottom of the range, divide the weight first.
        var product = weight * numerator;
        return double.IsNormal(product) ? product / denominator : weight / denominator * numerator;
    }

    /// <summary>Returns the sum of x × y, rounding each product, in the order of <see cref="InterleavedSums"/>.</summary>
    /// <param name="x">The first factor of each product.</param>
    /// <param name="y">The second factor of each product, or one for all of them.</param>
    public static double SumOfProducts(ReadOnlySpan<double> x, ReadOnlySpan<double> y) => y.Length == 1
        ? SumOfProducts<CommonFactor, No>(x, new CommonFactor(y[0]), out _)
        : SumOfProducts<FactorByElement, No>(x, new FactorByElement(y[..x.Length]), out _);

    // The magnitude is the sum of |x × y|, or zero if the caller does not want it. It costs little, because each sum
    // already waits for its own last addition.
    private static double SumOfProducts<TFactor, TWantsMagnitude>(ReadOnlySpan<double> x, TFactor y, out double magnitude)
        where TFactor : struct, IFactor, allows ref struct
        where TWantsMagnitude : struct, IAnswer
    {
        var i = 0;
        var total = 0.0;
        magnitude = 0;
        if (x.Length >= InterleavedSums.Lanes)
        {
            if (Vector256.IsHardwareAccelerated)
            {
                Vector256<double> low = default, high = default, lowSize = default, highSize = default;
                for (; i <= x.Length - InterleavedSums.Lanes; i += InterleavedSums.Lanes)
                {
                    var first = Vector256.Create(x.Slice(i, 4)) * y.Four(i);
                    var second = Vector256.Create(x.Slice(i + 4, 4)) * y.Four(i + 4);
                    low += first;
                    high += second;
                    if (TWantsMagnitude.IsYes)
                    {
                        lowSize += Vector256.Abs(first);
                        highSize += Vector256.Abs(second);
                    }
                }

                total = InterleavedSums.Combine(low[0], low[1], low[2], low[3], high[0], high[1], high[2], high[3]);
                magnitude = TWantsMagnitude.IsYes ? Vector256.Sum(lowSize + highSize) : 0;
            }
            else
            {
                Vector128<double> a = default, b = default, c = default, d = default, size = default, nextSize = default;
                for (; i <= x.Length - InterleavedSums.Lanes; i += InterleavedSums.Lanes)
                {
                    var first = Vector128.Create(x.Slice(i, 2)) * y.Two(i);
                    var second = Vector128.Create(x.Slice(i + 2, 2)) * y.Two(i + 2);
                    var third = Vector128.Create(x.Slice(i + 4, 2)) * y.Two(i + 4);
                    var fourth = Vector128.Create(x.Slice(i + 6, 2)) * y.Two(i + 6);
                    a += first;
                    b += second;
                    c += third;
                    d += fourth;
                    if (TWantsMagnitude.IsYes)
                    {
                        size += Vector128.Abs(first) + Vector128.Abs(second);
                        nextSize += Vector128.Abs(third) + Vector128.Abs(fourth);
                    }
                }

                total = InterleavedSums.Combine(a[0], a[1], b[0], b[1], c[0], c[1], d[0], d[1]);
                magnitude = TWantsMagnitude.IsYes ? Vector128.Sum(size + nextSize) : 0;
            }
        }

        var tail = 0.0;
        for (; i < x.Length; i++)
        {
            var product = x[i] * y.One(i);
            tail += product;
            magnitude += TWantsMagnitude.IsYes ? Math.Abs(product) : 0;
        }

        return total + tail;
    }

    /// <summary>Adds the sum of upstream × factor, times 1 or −1, to a single target.</summary>
    public static void AccumulateSumOfProducts(Span<double> target, double sign, ReadOnlySpan<double> upstream,
        ReadOnlySpan<double> factor) => AddToSingle(target, sign, upstream, factor);

    // Adds the sum of upstream × factor. No factor stands for one.
    private static void AddToSingle(Span<double> target, double sign, ReadOnlySpan<double> upstream, ReadOnlySpan<double> factor)
    {
        var start = target[0];
        // A short sum gains nothing from several lanes, so it keeps the order of its elements.
        if (upstream.Length >= MinimumLength)
        {
            var total = factor.Length <= 1
                ? SumOfProducts<CommonFactor, Yes>(upstream, new CommonFactor(factor.IsEmpty ? 1 : factor[0]), out var magnitude)
                : SumOfProducts<FactorByElement, Yes>(upstream, new FactorByElement(factor[..upstream.Length]), out magnitude);
            // Whether a partial sum overflows depends on the order, unless the magnitudes leave no room for it. Half of the
            // range allows for rounding. A magnitude that is not a number fails this test too.
            if (Math.Abs(start) + magnitude < double.MaxValue / 2)
            {
                target[0] = start + (sign * total);
                return;
            }
        }

        var stride = Stride(factor);
        for (var i = 0; i < upstream.Length; i++)
        {
            start += sign * upstream[i] * (factor.IsEmpty ? 1 : factor[i * stride]);
        }

        target[0] = start;
    }

    /// <summary>Adds upstream × factor to the target, rounding the product before the sum.</summary>
    public static void AccumulateProduct(Span<double> target, ReadOnlySpan<double> upstream, ReadOnlySpan<double> factor)
    {
        var sf = Stride(factor);
        if (target.Length == 1 && upstream.Length != 1)
        {
            AccumulateSumOfProducts(target, 1, upstream, factor);
        }
        else if (target.Length < MinimumLength)
        {
            for (var i = 0; i < target.Length; i++)
            {
                target[i] += upstream[i] * factor[i * sf];
            }
        }
        else if (factor.Length == 1)
        {
            // MultiplyAdd rounds the product, unlike FusedMultiplyAdd.
            PinnedPrimitives.MultiplyAdd(upstream, factor[0], target, target);
        }
        else
        {
            PinnedPrimitives.MultiplyAdd(upstream, factor, target, target);
        }
    }

    /// <summary>Writes the product of a matrix stored by column and a vector with one value per column.</summary>
    /// <remarks>
    /// Each row sums its terms in column order with fused multiply-adds. The stride is the distance between columns.
    /// It exceeds the length of the destination when the caller wants only some of the rows. The columns then start at
    /// the first of them.
    /// </remarks>
    public static void MultiplyByColumns(ReadOnlySpan<double> columns, int stride, ReadOnlySpan<double> vector,
        Span<double> destination)
    {
        var rows = destination.Length;
        if (rows < MinimumLength)
        {
            for (var i = 0; i < rows; i++)
            {
                var sum = columns[i] * vector[0];
                for (var j = 1; j < vector.Length; j++)
                {
                    sum = Math.FusedMultiplyAdd(columns[(j * stride) + i], vector[j], sum);
                }

                destination[i] = sum;
            }

            return;
        }

        PinnedPrimitives.Multiply(columns[..rows], vector[0], destination);
        for (var j = 1; j < vector.Length; j++)
        {
            PinnedPrimitives.FusedMultiplyAdd(columns.Slice(j * stride, rows), vector[j], destination, destination);
        }
    }

    private static int Stride(ReadOnlySpan<double> values) => values.Length == 1 ? 0 : 1;

    // The second factors of a sum of products from the given element on.
    private interface IFactor
    {
        Vector256<double> Four(int first);

        Vector128<double> Two(int first);

        double One(int index);
    }

    private readonly ref struct FactorByElement(ReadOnlySpan<double> values) : IFactor
    {
        private readonly ReadOnlySpan<double> _values = values;

        public Vector256<double> Four(int first) => Vector256.Create(_values.Slice(first, 4));

        public Vector128<double> Two(int first) => Vector128.Create(_values.Slice(first, 2));

        public double One(int index) => _values[index];
    }

    // An answer that the compiler knows, so that a loop can leave out what nobody asked for.
    private interface IAnswer
    {
        static abstract bool IsYes { get; }
    }

    private readonly struct Yes : IAnswer
    {
        public static bool IsYes => true;
    }

    private readonly struct No : IAnswer
    {
        public static bool IsYes => false;
    }

    private readonly struct CommonFactor(double value) : IFactor
    {
        public Vector256<double> Four(int first) => Vector256.Create(value);

        public Vector128<double> Two(int first) => Vector128.Create(value);

        public double One(int index) => value;
    }
}
