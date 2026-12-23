// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Learning;

/// <summary>Centers a nonempty finite sample, retaining the part lost when adding back its origin.</summary>
internal static class TrainingMean
{
    // Scratch may be the sample itself when the caller can overwrite its column buffer.
    internal static (double Mean, double Remainder) Compute(ReadOnlySpan<double> values, Span<double> scratch = default)
    {
        var minimum = TensorPrimitives.Min(values);
        var maximum = TensorPrimitives.Max(values);
        if (minimum == maximum)
        {
            return (minimum, 0);
        }

        // As in Numerics' SampleCenter, subtract the value nearest zero when the entire range
        // lies within a factor of two. Every subtraction is then exact.
        var magnitude = Math.Max(Math.Abs(minimum), Math.Abs(maximum));
        var halfMagnitude = magnitude * 0.5;
        var origin = maximum - minimum <= halfMagnitude && double.IsNormal(halfMagnitude)
            ? Math.MinMagnitude(minimum, maximum)
            : 0;
        if (origin == 0)
        {
            var sum = SpanPrimitives.SumChecked(values, SummationCompensation.KahanBabushkaNeumaier);
            // Cancellation can lose terms inside Neumaier's correction itself. Use the
            // extrema already computed to bound the sum of magnitudes and retry when
            // about half the significant bits may have been lost.
            var canceled = minimum < 0 && maximum > 0 && Math.Abs(sum) <= magnitude * Math.ScaleB(values.Length, -26);
            return (double.IsFinite(sum) && !canceled ? sum / values.Length : ExactMean(values), 0);
        }

        var rented = scratch.IsEmpty ? ArrayPool<double>.Shared.Rent(values.Length) : null;
        try
        {
            scratch = rented is null ? scratch[..values.Length] : rented.AsSpan(0, values.Length);

            // A power of two keeps even an overflowing partial sum within range for any span length.
            var scale = magnitude > Math.ScaleB(double.MaxValue, -32) ? Math.ScaleB(1, -32) : 1;
            for (var i = 0; i < values.Length; i++)
            {
                scratch[i] = (values[i] - origin) * scale;
            }

            var total = SpanPrimitives.SumChecked<double>(scratch, SummationCompensation.KahanBabushkaNeumaier);
            var offset = total / values.Length / scale;
            var mean = origin + offset;
            // For a shifted sample |origin| >= |offset|, so this recovers the rounding error.
            return (mean, (origin - mean) + offset);
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<double>.Shared.Return(rented);
            }
        }
    }

    private static double ExactMean(ReadOnlySpan<double> values)
    {
        var exact = new ExactProductSum();
        var subtotal = 0.0;
        foreach (var value in values)
        {
            // FastTwoSum recovers the smaller addend for an exact addition. Group
            // such runs so balanced samples like alternating ±1 need no large integers.
            var next = subtotal + value;
            if (Math.Abs(subtotal) >= Math.Abs(value) ? next - subtotal == value : next - value == subtotal)
            {
                subtotal = next;
            }
            else
            {
                // The sum rounded or overflowed. Preserve both inputs separately.
                exact.AddProduct(subtotal, 1);
                subtotal = value;
            }
        }

        exact.AddProduct(subtotal, 1);
        return exact.GetSum(values.Length);
    }
}
