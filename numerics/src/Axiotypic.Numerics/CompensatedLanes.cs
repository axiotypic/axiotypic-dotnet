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
    private const double SafeMinimum = 2 * 2.2250738585072014E-308;

    // Adds a value in each lane as FloatingPointSummation does with Kahan–Babuška–Neumaier compensation,
    // but with the branch-free TwoSum error. Both formulas give the exact rounding error, which is unique,
    // and give zero as +0. The steps differ only when an operation overflows, and the sum then stays
    // nonfinite either way, so a caller that rejects a nonfinite result sees no difference.
    private static void Add<TVector, TLanes>(ref TVector sum, ref TVector correction, TVector value)
        where TVector : struct where TLanes : IDoubleLanes<TVector>
    {
        var next = TLanes.Add(sum, value);
        var addend = TLanes.Subtract(next, sum);
        var error = TLanes.Add(TLanes.Subtract(sum, TLanes.Subtract(next, addend)), TLanes.Subtract(value, addend));
        correction = TLanes.Add(correction, error);
        sum = next;
    }
}

/// <summary>Operations on one hardware vector of doubles, so that a kernel serves 256-bit and 128-bit vectors.</summary>
internal interface IDoubleLanes<TVector> where TVector : struct
{
    static abstract int Count { get; }

    static abstract TVector Zero { get; }

    static abstract TVector AllBitsSet { get; }

    static abstract TVector Create(double value);

    static abstract TVector Load(ReadOnlySpan<double> values);

    /// <summary>Loads values[offset], values[offset + stride] and so on, one per lane.</summary>
    static abstract TVector Gather(ReadOnlySpan<double> values, int offset, int stride);

    static abstract void Store(TVector vector, Span<double> destination);

    static abstract TVector Add(TVector x, TVector y);

    static abstract TVector Subtract(TVector x, TVector y);

    static abstract TVector Multiply(TVector x, TVector y);

    static abstract TVector Negate(TVector x);

    static abstract TVector FusedMultiplyAdd(TVector x, TVector y, TVector addend);

    static abstract TVector Abs(TVector x);

    static abstract TVector GreaterThanOrEqual(TVector x, TVector y);

    static abstract TVector ConditionalSelect(TVector mask, TVector x, TVector y);

    static abstract TVector And(TVector x, TVector y);

    static abstract TVector Or(TVector x, TVector y);

    static abstract TVector IsZero(TVector x);

    static abstract TVector IsFinite(TVector x);

    static abstract TVector IsNormal(TVector x);

    static abstract uint ExtractMostSignificantBits(TVector x);
}

internal readonly struct Lanes256 : IDoubleLanes<Vector256<double>>
{
    public static int Count => Vector256<double>.Count;

    public static Vector256<double> Zero => Vector256<double>.Zero;

    public static Vector256<double> AllBitsSet => Vector256<double>.AllBitsSet;

    public static Vector256<double> Create(double value) => Vector256.Create(value);

    public static Vector256<double> Load(ReadOnlySpan<double> values) => Vector256.Create(values);

    public static Vector256<double> Gather(ReadOnlySpan<double> values, int offset, int stride)
        => Vector256.Create(values[offset], values[offset + stride], values[offset + 2 * stride],
            values[offset + 3 * stride]);

    public static void Store(Vector256<double> vector, Span<double> destination) => vector.CopyTo(destination);

    public static Vector256<double> Add(Vector256<double> x, Vector256<double> y) => x + y;

    public static Vector256<double> Subtract(Vector256<double> x, Vector256<double> y) => x - y;

    public static Vector256<double> Multiply(Vector256<double> x, Vector256<double> y) => x * y;

    public static Vector256<double> Negate(Vector256<double> x) => -x;

    public static Vector256<double> FusedMultiplyAdd(Vector256<double> x, Vector256<double> y,
        Vector256<double> addend) => Vector256.FusedMultiplyAdd(x, y, addend);

    public static Vector256<double> Abs(Vector256<double> x) => Vector256.Abs(x);

    public static Vector256<double> GreaterThanOrEqual(Vector256<double> x, Vector256<double> y)
        => Vector256.GreaterThanOrEqual(x, y);

    public static Vector256<double> ConditionalSelect(Vector256<double> mask, Vector256<double> x,
        Vector256<double> y) => Vector256.ConditionalSelect(mask, x, y);

    public static Vector256<double> And(Vector256<double> x, Vector256<double> y) => x & y;

    public static Vector256<double> Or(Vector256<double> x, Vector256<double> y) => x | y;

    public static Vector256<double> IsZero(Vector256<double> x) => Vector256.Equals(x, Vector256<double>.Zero);

    public static Vector256<double> IsFinite(Vector256<double> x) => Vector256.IsFinite(x);

    public static Vector256<double> IsNormal(Vector256<double> x) => Vector256.IsNormal(x);

    public static uint ExtractMostSignificantBits(Vector256<double> x) => x.ExtractMostSignificantBits();
}

internal readonly struct Lanes128 : IDoubleLanes<Vector128<double>>
{
    public static int Count => Vector128<double>.Count;

    public static Vector128<double> Zero => Vector128<double>.Zero;

    public static Vector128<double> AllBitsSet => Vector128<double>.AllBitsSet;

    public static Vector128<double> Create(double value) => Vector128.Create(value);

    public static Vector128<double> Load(ReadOnlySpan<double> values) => Vector128.Create(values);

    public static Vector128<double> Gather(ReadOnlySpan<double> values, int offset, int stride)
        => Vector128.Create(values[offset], values[offset + stride]);

    public static void Store(Vector128<double> vector, Span<double> destination) => vector.CopyTo(destination);

    public static Vector128<double> Add(Vector128<double> x, Vector128<double> y) => x + y;

    public static Vector128<double> Subtract(Vector128<double> x, Vector128<double> y) => x - y;

    public static Vector128<double> Multiply(Vector128<double> x, Vector128<double> y) => x * y;

    public static Vector128<double> Negate(Vector128<double> x) => -x;

    public static Vector128<double> FusedMultiplyAdd(Vector128<double> x, Vector128<double> y,
        Vector128<double> addend) => Vector128.FusedMultiplyAdd(x, y, addend);

    public static Vector128<double> Abs(Vector128<double> x) => Vector128.Abs(x);

    public static Vector128<double> GreaterThanOrEqual(Vector128<double> x, Vector128<double> y)
        => Vector128.GreaterThanOrEqual(x, y);

    public static Vector128<double> ConditionalSelect(Vector128<double> mask, Vector128<double> x,
        Vector128<double> y) => Vector128.ConditionalSelect(mask, x, y);

    public static Vector128<double> And(Vector128<double> x, Vector128<double> y) => x & y;

    public static Vector128<double> Or(Vector128<double> x, Vector128<double> y) => x | y;

    public static Vector128<double> IsZero(Vector128<double> x) => Vector128.Equals(x, Vector128<double>.Zero);

    public static Vector128<double> IsFinite(Vector128<double> x) => Vector128.IsFinite(x);

    public static Vector128<double> IsNormal(Vector128<double> x) => Vector128.IsNormal(x);

    public static uint ExtractMostSignificantBits(Vector128<double> x) => x.ExtractMostSignificantBits();
}
