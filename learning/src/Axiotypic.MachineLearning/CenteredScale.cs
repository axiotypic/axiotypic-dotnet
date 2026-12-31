// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning;

// How to turn a vector x into (x × 2^Exponent − Mean − Remainder) / Norm, which has mean 0 and norm 1. The power of two
// brings the largest magnitude close to 1, so no sum or square can overflow. The norm is 0 if every value is the same.
internal readonly record struct CenteredScale(double Mean, double Remainder, double Norm, int Exponent)
{
    // Learns the scale of the values and applies it to them. Leaves them unspecified if they are all the same.
    internal static CenteredScale LearnAndApply(Span<double> values)
    {
        var (smallest, largest) = (TensorPrimitives.Min<double>(values), TensorPrimitives.Max<double>(values));
        var magnitude = Math.Max(Math.Abs(smallest), Math.Abs(largest));
        var exponent = magnitude == 0 ? 0 : Math.Clamp(-Math.ILogB(magnitude), -1023, 1023);
        if (smallest == largest)
        {
            return new CenteredScale(Math.ScaleB(smallest, exponent), 0, 0, exponent);
        }

        // The second pass finds what the first mean lost to rounding, from differences that are small beside a large offset.
        PinnedPrimitives.Multiply(values, Math.ScaleB(1, exponent), values);
        var mean = PinnedPrimitives.Sum<double>(values) / values.Length;
        PinnedPrimitives.Subtract(values, mean, values);
        var remainder = PinnedPrimitives.Sum<double>(values) / values.Length;
        PinnedPrimitives.Subtract(values, remainder, values);
        var norm = PinnedPrimitives.Norm<double>(values);
        PinnedPrimitives.Divide(values, norm, values);
        return new CenteredScale(mean, remainder, norm, exponent);
    }

    internal void Apply(Span<double> values)
    {
        PinnedPrimitives.Multiply(values, Math.ScaleB(1, Exponent), values);
        PinnedPrimitives.Subtract(values, Mean, values);
        PinnedPrimitives.Subtract(values, Remainder, values);
        PinnedPrimitives.Divide(values, Norm, values);
    }
}
