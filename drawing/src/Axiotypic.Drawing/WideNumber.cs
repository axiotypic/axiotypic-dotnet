// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Drawing;

/// <summary>A number with about twice the digits of a double, and a limit on what rounding has taken from it.</summary>
/// <remarks>
/// <para>
/// The exact value is within <see cref="Error"/> of <c>High + Low</c>, and <c>High</c> is that sum rounded to a double.
/// The error adds up the digits that each step really lost, so it stays zero while every step is exact. A caller must
/// allow for the rounding of the error itself, which is a tiny part of it.
/// </para>
/// <para>This is the double-double arithmetic of Dekker, https://doi.org/10.1007/BF01397083. No product may underflow.</para>
/// </remarks>
internal readonly struct WideNumber
{
    private WideNumber(double high, double low, double error)
    {
        High = high + low;
        Low = Outward.LostInSum(high, low, High);
        Error = error;
    }

    internal double High { get; }

    internal double Low { get; }

    internal double Error { get; }

    /// <summary>Gets the most that the size of the exact value can be.</summary>
    internal double Limit => Math.Abs(High) + Math.Abs(Low) + Error;

    /// <summary>Subtracts two doubles exactly.</summary>
    internal static WideNumber Difference(double first, double second)
    {
        var difference = first - second;
        return new(difference, Outward.LostInSum(first, -second, difference), 0);
    }

    public static WideNumber operator +(WideNumber first, WideNumber second)
    {
        var high = first.High + second.High;
        var lost = Outward.LostInSum(first.High, second.High, high);
        var lows = first.Low + second.Low;
        var low = lows + lost;
        return new(
            high,
            low,
            first.Error + second.Error
                + Math.Abs(Outward.LostInSum(first.Low, second.Low, lows))
                + Math.Abs(Outward.LostInSum(lows, lost, low)));
    }

    public static WideNumber operator +(WideNumber first, double second)
    {
        var high = first.High + second;
        var lost = Outward.LostInSum(first.High, second, high);
        var low = first.Low + lost;
        return new(high, low, first.Error + Math.Abs(Outward.LostInSum(first.Low, lost, low)));
    }

    public static WideNumber operator *(WideNumber first, double second)
    {
        var high = first.High * second;
        var lost = Math.FusedMultiplyAdd(first.High, second, -high);
        var product = first.Low * second;
        var low = product + lost;
        return new(
            high,
            low,
            (first.Error * Math.Abs(second))
                + Math.Abs(Math.FusedMultiplyAdd(first.Low, second, -product))
                + Math.Abs(Outward.LostInSum(product, lost, low)));
    }
}
