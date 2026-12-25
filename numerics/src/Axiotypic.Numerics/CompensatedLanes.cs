// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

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
