// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>The sum of two doubles, which holds about twice the digits of one.</summary>
/// <remarks>
/// High is the sum rounded to a double. See <see href="https://doi.org/10.1007/BF01397083">Dekker (1971)</see>.
/// </remarks>
internal readonly record struct DoublePair(double High, double Low = 0)
{
    public static DoublePair operator +(DoublePair a, DoublePair b)
    {
        // The error of an addition is a double.
        var (sum, error) = GeneralizedLinearModel.SubtractOffset(a.High, -b.High);
        var (high, low) = GeneralizedLinearModel.SubtractOffset(sum, -(error + (a.Low + b.Low)));
        return new(high, low);
    }

    public static DoublePair operator -(DoublePair a, DoublePair b) => a + new DoublePair(-b.High, -b.Low);

    public static DoublePair operator *(double a, DoublePair b)
    {
        // The error of a product is a double too.
        var product = a * b.High;
        return new(product, Math.FusedMultiplyAdd(a, b.High, -product) + a * b.Low);
    }

    /// <summary>Multiplies by a power of two.</summary>
    internal DoublePair Scale(int exponent) => new(Math.ScaleB(High, exponent), Math.ScaleB(Low, exponent));
}
