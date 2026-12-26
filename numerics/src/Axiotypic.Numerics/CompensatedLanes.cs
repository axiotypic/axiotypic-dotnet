// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;

namespace Axiotypic.Numerics;

/// <summary>
/// Compensated sums and products evaluated for several independent results at once, one per vector lane.
/// Each lane rounds the same values in the same order as the scalar code it replaces, so the bits do not
/// depend on the vector width.
/// </summary>
internal static class CompensatedLanes
{
    /// <summary>
    /// Whether vectors with hardware fused multiply–add are available, and so whether <see cref="Combine"/>
    /// evaluates any element. Without hardware fused multiply–add the vector operation is emulated one lane
    /// at a time, and scalar code is faster.
    /// </summary>
    public static bool IsHardwareAccelerated
        => Vector128.IsHardwareAccelerated && (Fma.IsSupported || AdvSimd.Arm64.IsSupported);

    /// <summary>
    /// Writes Σₖ <paramref name="rows"/>[k × <paramref name="stride"/> + j] × <paramref name="scalars"/>[k] to
    /// each destination element j with the compensated products and sums of <see cref="SpectralProduct.Combine"/>.
    /// Sets <paramref name="recompute"/>[j] where that method would use its exact path instead, and for any
    /// element after the last full vector. The caller evaluates those elements with it.
    /// </summary>
    /// <param name="rows">Finite entries.</param>
    /// <param name="stride">The distance between rows.</param>
    /// <param name="scalars">One finite scalar per row.</param>
    /// <param name="smallest">The smallest nonzero magnitude in each row, or zero for a row of zeros.</param>
    /// <param name="destination">The results.</param>
    /// <param name="recompute">Where the caller must evaluate the result instead.</param>
    public static void Combine(ReadOnlySpan<double> rows, int stride, ReadOnlySpan<double> scalars,
        ReadOnlySpan<double> smallest, Span<double> destination, Span<bool> recompute)
    {
        var done = 0;
        if (IsHardwareAccelerated)
        {
            done = Vector256.IsHardwareAccelerated
                ? Combine<Vector256<double>, Lanes256>(rows, stride, scalars, smallest, destination, recompute)
                : Combine<Vector128<double>, Lanes128>(rows, stride, scalars, smallest, destination, recompute);
        }

        recompute[done..destination.Length].Fill(true);
    }

    private static int Combine<TVector, TLanes>(ReadOnlySpan<double> rows, int stride, ReadOnlySpan<double> scalars,
        ReadOnlySpan<double> smallest, Span<double> destination, Span<bool> recompute)
        where TVector : struct where TLanes : IDoubleLanes<TVector>
    {
        var count = TLanes.Count;
        var j = 0;
        for (; j <= destination.Length - count; j += count)
        {
            TVector sum = TLanes.Zero, correction = TLanes.Zero;
            // The exact path handles a product of nonzero factors that is not normal. An infinite
            // product or sum makes the result nonfinite, so only an underflow needs a check here.
            var usable = TLanes.AllBitsSet;
            for (var k = 0; k < scalars.Length; k++)
            {
                var scalar = TLanes.Create(scalars[k]);
                var entries = TLanes.Load(rows.Slice(k * stride + j, count));
                var product = TLanes.Multiply(scalar, entries);
                if (scalars[k] != 0 && Math.Abs(scalars[k]) * smallest[k] < SafeMinimum)
                {
                    usable = TLanes.And(usable, TLanes.Or(TLanes.IsNormal(product), TLanes.IsZero(entries)));
                }

                Add<TVector, TLanes>(ref sum, ref correction, product);
                Add<TVector, TLanes>(ref sum, ref correction,
                    TLanes.FusedMultiplyAdd(scalar, entries, TLanes.Negate(product)));
            }

            var result = TLanes.Add(sum, correction);
            // A sum that cancels to zero or a subnormal value depends on smaller product errors.
            usable = TLanes.And(usable, TLanes.IsNormal(result));
            TLanes.Store(result, destination.Slice(j, count));
            var bits = TLanes.ExtractMostSignificantBits(usable);
            for (var lane = 0; lane < count; lane++)
            {
                recompute[j + lane] = (bits & (1u << lane)) == 0;
            }
        }

        return j;
    }

    /// <summary>Gets Σᵢ xᵢ yᵢ with a rounding error that does not grow with the length.</summary>
    /// <remarks>
    /// A plain sum rounds after each term. If a long column repeats a value, every rounding can go the same way, and
    /// the error then grows with the number of rows. Here each step first adds up at most eight products in pairs, which
    /// hardly rounds if they are equal. Only the total carries its rounding error. The last bits can depend on the vector
    /// width. A result near the largest double can be NaN, so callers that accept such inputs must retry a nonfinite
    /// result another way.
    /// </remarks>
    public static double Dot(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        double sum = 0, correction = 0;
        var done = Vector512.IsHardwareAccelerated ? AddProducts<Vector512<double>, Lanes512>(x, y, out sum, out correction)
            : Vector256.IsHardwareAccelerated ? AddProducts<Vector256<double>, Lanes256>(x, y, out sum, out correction)
            : Vector128.IsHardwareAccelerated ? AddProducts<Vector128<double>, Lanes128>(x, y, out sum, out correction)
            : 0;
        for (; done <= x.Length - 8; done += 8)
        {
            Compensate(MultiplyFour(x, y, done) + MultiplyFour(x, y, done + 4));
        }

        var rest = 0.0;
        if (done <= x.Length - 4)
        {
            rest = MultiplyFour(x, y, done);
            done += 4;
        }

        for (; done < x.Length; done++)
        {
            rest += x[done] * y[done];
        }

        Compensate(rest);
        return sum + correction;

        void Compensate(double value)
        {
            var next = sum + value;
            correction += FloatingPointSummation<double>.RoundingError(sum, value, next);
            sum = next;
        }

        static double MultiplyFour(ReadOnlySpan<double> x, ReadOnlySpan<double> y, int i) =>
            x[i] * y[i] + x[i + 1] * y[i + 1] + (x[i + 2] * y[i + 2] + x[i + 3] * y[i + 3]);
    }

    // Adds the products that fill whole vectors, and returns how many there are.
    private static int AddProducts<TVector, TLanes>(ReadOnlySpan<double> x, ReadOnlySpan<double> y, out double sum,
        out double correction)
        where TVector : struct where TLanes : IDoubleLanes<TVector>
    {
        var count = TLanes.Count;
        if (x.Length < count)
        {
            sum = correction = 0;
            return 0;
        }

        TVector sums = TLanes.Zero, corrections = TLanes.Zero;
        var i = 0;
        // A slice of a known length lets the JIT leave out the bounds checks.
        for (; i <= x.Length - 8 * count; i += 8 * count)
        {
            var left = x.Slice(i, 8 * count);
            var right = y.Slice(i, 8 * count);
            Add<TVector, TLanes>(ref sums, ref corrections,
                TLanes.Add(MultiplyFour(left, right, 0), MultiplyFour(left, right, 4 * count)));
        }

        // At most seven vectors are left.
        var rest = TLanes.Zero;
        if (i <= x.Length - 4 * count)
        {
            rest = MultiplyFour(x.Slice(i, 4 * count), y.Slice(i, 4 * count), 0);
            i += 4 * count;
        }

        for (; i <= x.Length - count; i += count)
        {
            rest = TLanes.Add(rest, Multiply(x.Slice(i, count), y.Slice(i, count), 0));
        }

        Add<TVector, TLanes>(ref sums, ref corrections, rest);
        sum = TLanes.Sum(sums);
        correction = TLanes.Sum(corrections);
        return i;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static TVector Multiply(ReadOnlySpan<double> x, ReadOnlySpan<double> y, int offset) =>
            TLanes.Multiply(TLanes.Load(x[offset..]), TLanes.Load(y[offset..]));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static TVector MultiplyFour(ReadOnlySpan<double> x, ReadOnlySpan<double> y, int offset)
        {
            var count = TLanes.Count;
            return TLanes.Add(
                TLanes.Add(Multiply(x, y, offset), Multiply(x, y, offset + count)),
                TLanes.Add(Multiply(x, y, offset + 2 * count), Multiply(x, y, offset + 3 * count)));
        }
    }

    // Twice the smallest normal double. A computed product at least this large comes from an exact
    // product above the normal threshold, so every product with a larger factor is normal too.
    private const double SafeMinimum = 2 * DoubleConstants.SmallestNormal;

    /// <summary>
    /// Adds a value in each lane as <see cref="FloatingPointSummation{T}"/> does with Kahan–Babuška–Neumaier
    /// compensation, but with the branch-free TwoSum error. Both formulas give the exact rounding error, which is
    /// unique, and give zero as +0. Reconstructing an addend near the largest double can overflow even if the
    /// sum is finite. Callers that accept such inputs must retry a nonfinite result with the scalar or exact path.
    /// </summary>
    public static void Add<TVector, TLanes>(ref TVector sum, ref TVector correction, TVector value)
        where TVector : struct where TLanes : IDoubleLanes<TVector>
    {
        var next = TLanes.Add(sum, value);
        var addend = TLanes.Subtract(next, sum);
        var error = TLanes.Add(TLanes.Subtract(sum, TLanes.Subtract(next, addend)), TLanes.Subtract(value, addend));
        correction = TLanes.Add(correction, error);
        sum = next;
    }
}
