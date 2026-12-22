// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.Intrinsics;

namespace Axiotypic.Numerics;

/// <summary>
/// The compensated sums of least-squares refinement and evaluation for several rows or columns at once, one
/// per vector lane. Each lane adds the same values in the same order as <see cref="FloatingPointSummation{T}"/>
/// with <see cref="SummationCompensation.KahanBabushkaNeumaier"/>, so the bits do not depend on the vector width.
/// </summary>
internal static class LeastSquaresLanes
{
    /// <summary>The number of rows or columns in each vector, or one without the vector kernels.</summary>
    public static int Count => !CompensatedLanes.IsHardwareAccelerated ? 1
        : Vector256.IsHardwareAccelerated ? Vector256<double>.Count : Vector128<double>.Count;

    /// <summary>
    /// Adds to each column's gradient sum the terms of the leading rows that fill whole vectors, as
    /// <see cref="AddGradient"/> does for one row, and returns the number of rows added.
    /// </summary>
    /// <param name="design">The scaled design in row-major order.</param>
    /// <param name="columns">The number of columns.</param>
    /// <param name="response">The scaled response.</param>
    /// <param name="weights">The solution to refine.</param>
    /// <param name="sums">The sum for each column, padded to a whole number of vectors.</param>
    /// <param name="corrections">The compensation for each sum, padded the same way.</param>
    /// <param name="entries">Space for one row, padded the same way and zero after the row.</param>
    public static int AddGradients(ReadOnlySpan<double> design, int columns, ReadOnlySpan<double> response,
        ReadOnlySpan<double> weights, Span<double> sums, Span<double> corrections, Span<double> entries)
    {
        if (!CompensatedLanes.IsHardwareAccelerated)
        {
            return 0;
        }

        return Vector256.IsHardwareAccelerated
            ? AddGradients<Vector256<double>, Lanes256>(design, columns, response, weights, sums, corrections, entries)
            : AddGradients<Vector128<double>, Lanes128>(design, columns, response, weights, sums, corrections, entries);
    }

    /// <summary>
    /// Adds row[j] × (high + low) to the sum for each column j, with the rounding error of the first product.
    /// </summary>
    public static void AddGradient(ReadOnlySpan<double> row, double high, double low, Span<double> sums,
        Span<double> corrections, Span<double> entries)
    {
        if (CompensatedLanes.IsHardwareAccelerated)
        {
            row.CopyTo(entries);
            if (Vector256.IsHardwareAccelerated)
            {
                AddGradient<Vector256<double>, Lanes256>(entries, high, low, sums, corrections);
            }
            else
            {
                AddGradient<Vector128<double>, Lanes128>(entries, high, low, sums, corrections);
            }

            return;
        }

        for (var j = 0; j < row.Length; j++)
        {
            var product = row[j] * high;
            Add(ref sums[j], ref corrections[j], product);
            Add(ref sums[j], ref corrections[j], Math.FusedMultiplyAdd(row[j], high, -product));
            Add(ref sums[j], ref corrections[j], row[j] * low);
        }
    }

    /// <summary>
    /// Writes the fitted value, residual and model term of LeastSquares.Evaluate for the leading rows that
    /// fill whole vectors, and returns the number of rows written.
    /// </summary>
    public static int Evaluate(ReadOnlySpan<double> design, int columns, ReadOnlySpan<double> weights,
        ReadOnlySpan<double> response, double origin, double mean, Span<double> fitted, Span<double> residuals,
        Span<double> models)
    {
        if (!CompensatedLanes.IsHardwareAccelerated)
        {
            return 0;
        }

        return Vector256.IsHardwareAccelerated
            ? Evaluate<Vector256<double>, Lanes256>(design, columns, weights, response, origin, mean, fitted,
                residuals, models)
            : Evaluate<Vector128<double>, Lanes128>(design, columns, weights, response, origin, mean, fitted,
                residuals, models);
    }

    private static int AddGradients<TVector, TLanes>(ReadOnlySpan<double> design, int columns,
        ReadOnlySpan<double> response, ReadOnlySpan<double> weights, Span<double> sums, Span<double> corrections,
        Span<double> entries)
        where TVector : struct where TLanes : IDoubleLanes<TVector>
    {
        var count = TLanes.Count;
        Span<double> parts = stackalloc double[2 * count];
        var highs = parts[..count];
        var lows = parts[count..];
        var i = 0;
        for (; i <= response.Length - count; i += count)
        {
            // The residual of each row, b - A x, split into a sum and its rounding error.
            var (sum, correction) = Accumulate<TVector, TLanes>(design, columns, i, weights,
                TLanes.Load(response.Slice(i, count)));
            var high = TLanes.Add(sum, correction);
            Add<TVector, TLanes>(ref sum, ref correction, TLanes.Negate(high));
            TLanes.Store(high, highs);
            TLanes.Store(TLanes.Add(sum, correction), lows);
            // The gradient takes the rows in order.
            for (var row = 0; row < count; row++)
            {
                design.Slice((i + row) * columns, columns).CopyTo(entries);
                AddGradient<TVector, TLanes>(entries, highs[row], lows[row], sums, corrections);
            }
        }

        return i;
    }

    private static void AddGradient<TVector, TLanes>(ReadOnlySpan<double> entries, double high, double low,
        Span<double> sums, Span<double> corrections)
        where TVector : struct where TLanes : IDoubleLanes<TVector>
    {
        var count = TLanes.Count;
        var highs = TLanes.Create(high);
        var lows = TLanes.Create(low);
        for (var j = 0; j < entries.Length; j += count)
        {
            var row = TLanes.Load(entries.Slice(j, count));
            var sum = TLanes.Load(sums.Slice(j, count));
            var correction = TLanes.Load(corrections.Slice(j, count));
            var product = TLanes.Multiply(row, highs);
            Add<TVector, TLanes>(ref sum, ref correction, product);
            Add<TVector, TLanes>(ref sum, ref correction,
                TLanes.FusedMultiplyAdd(row, highs, TLanes.Negate(product)));
            Add<TVector, TLanes>(ref sum, ref correction, TLanes.Multiply(row, lows));
            TLanes.Store(sum, sums.Slice(j, count));
            TLanes.Store(correction, corrections.Slice(j, count));
        }
    }

    private static int Evaluate<TVector, TLanes>(ReadOnlySpan<double> design, int columns,
        ReadOnlySpan<double> weights, ReadOnlySpan<double> response, double origin, double mean,
        Span<double> fitted, Span<double> residuals, Span<double> models)
        where TVector : struct where TLanes : IDoubleLanes<TVector>
    {
        var count = TLanes.Count;
        var i = 0;
        for (; i <= response.Length - count; i += count)
        {
            var (sum, correction) = Accumulate<TVector, TLanes>(design, columns, i, weights, TLanes.Zero);
            var (residual, residualCorrection) = (sum, correction);
            Add<TVector, TLanes>(ref residual, ref residualCorrection, TLanes.Load(response.Slice(i, count)));
            TLanes.Store(TLanes.Add(residual, residualCorrection), residuals.Slice(i, count));
            var (model, modelCorrection) = (sum, correction);
            Add<TVector, TLanes>(ref model, ref modelCorrection, TLanes.Create(mean));
            TLanes.Store(TLanes.Negate(TLanes.Add(model, modelCorrection)), models.Slice(i, count));
            Add<TVector, TLanes>(ref sum, ref correction, TLanes.Create(-origin));
            TLanes.Store(TLanes.Negate(TLanes.Add(sum, correction)), fitted.Slice(i, count));
        }

        return i;
    }

    // Each lane adds its value, then zero, then subtracts Σⱼ A[first + lane, j] × weights[j] with the
    // rounding error of each product, as LeastSquares.Accumulate does for one row.
    private static (TVector Sum, TVector Correction) Accumulate<TVector, TLanes>(ReadOnlySpan<double> design,
        int columns, int first, ReadOnlySpan<double> weights, TVector values)
        where TVector : struct where TLanes : IDoubleLanes<TVector>
    {
        TVector sum = TLanes.Zero, correction = TLanes.Zero;
        Add<TVector, TLanes>(ref sum, ref correction, values);
        Add<TVector, TLanes>(ref sum, ref correction, TLanes.Zero);
        for (var j = 0; j < columns; j++)
        {
            var entries = TLanes.Gather(design, first * columns + j, columns);
            var weight = TLanes.Create(weights[j]);
            var product = TLanes.Multiply(entries, weight);
            Add<TVector, TLanes>(ref sum, ref correction, TLanes.Negate(product));
            Add<TVector, TLanes>(ref sum, ref correction,
                TLanes.FusedMultiplyAdd(TLanes.Negate(entries), weight, product));
        }

        return (sum, correction);
    }

    // The step of FloatingPointSummation with Kahan–Babuška–Neumaier compensation in each lane.
    private static void Add<TVector, TLanes>(ref TVector sum, ref TVector correction, TVector value)
        where TVector : struct where TLanes : IDoubleLanes<TVector>
    {
        var next = TLanes.Add(sum, value);
        var error = TLanes.ConditionalSelect(TLanes.GreaterThanOrEqual(TLanes.Abs(sum), TLanes.Abs(value)),
            TLanes.Add(TLanes.Subtract(sum, next), value), TLanes.Add(TLanes.Subtract(value, next), sum));
        // A nonfinite sum discards the correction, which would otherwise become NaN.
        correction = TLanes.ConditionalSelect(TLanes.IsFinite(next), TLanes.Add(correction, error), TLanes.Zero);
        sum = next;
    }

    // The same step for one sum.
    private static void Add(ref double sum, ref double correction, double value)
    {
        var next = sum + value;
        if (!double.IsFinite(next))
        {
            sum = next;
            correction = 0;
            return;
        }

        correction += Math.Abs(sum) >= Math.Abs(value) ? (sum - next) + value : (value - next) + sum;
        sum = next;
    }
}
