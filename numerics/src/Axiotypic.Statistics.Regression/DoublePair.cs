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

    public static DoublePair operator *(DoublePair a, DoublePair b)
    {
        var product = a.High * b;
        return new DoublePair(product.High) + new DoublePair(product.Low + a.Low * b.High);
    }

    public static DoublePair operator /(DoublePair a, DoublePair b)
    {
        // Each quotient divides what the ones before it leave.
        var first = a.High / b.High;
        var rest = a - first * b;
        var second = rest.High / b.High;
        rest -= second * b;
        return new DoublePair(first) + new DoublePair(second) + new DoublePair(rest.High / b.High);
    }

    /// <summary>Gets the square root of a positive number.</summary>
    internal static DoublePair Sqrt(DoublePair value)
    {
        // One step of Newton's method doubles the digits.
        var root = Math.Sqrt(value.High);
        var rest = value - root * new DoublePair(root);
        return new DoublePair(root) + new DoublePair(rest.High / (2 * root));
    }

    /// <summary>Multiplies by a power of two.</summary>
    internal DoublePair Scale(int exponent) => new(Math.ScaleB(High, exponent), Math.ScaleB(Low, exponent));
}
