// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Statistics.Categorical;

/// <summary>A sum of table weights that need not add up to one.</summary>
/// <remarks>
/// It is either a whole number, or a rounded number m·2ᵉ whose exponent has 64 bits, so that no weight is too large or too
/// small for it. All the weights of one search are of the same kind.
/// </remarks>
internal readonly struct Mass
{
    private static readonly DoubleDouble s_ln2 = new(0.6931471805599453, 2.3190468138462996e-17);

    private readonly BigInteger _whole;
    private readonly DoubleDouble _rounded;
    private readonly long _exponent;

    private Mass(BigInteger whole, DoubleDouble rounded, long exponent) =>
        (_whole, _rounded, _exponent) = (whole, rounded, exponent);

    internal static Mass FromWhole(BigInteger value) => new(value, 0, 0);

    /// <summary>Gets eˣ, with an error of a few units in the last place besides the error of x.</summary>
    internal static Mass Exp(DoubleDouble x)
    {
        var exponent = Math.Round(x.High / s_ln2.High);
        var rest = x - (s_ln2 * exponent);
        return new Mass(0, Math.Exp(rest.High) * (1 + rest.Low), (long)exponent);
    }

    public static Mass operator +(Mass left, Mass right)
    {
        var (a, b, exponent) = Align(left, right);
        return new Mass(left._whole + right._whole, a + b, exponent);
    }

    /// <summary>Gets this part of a total, as a probability.</summary>
    internal double Over(Mass total)
    {
        if (total._whole.IsZero)
            return Math.ScaleB((_rounded / total._rounded).High, (int)Math.Max(_exponent - total._exponent, -2000));
        if (_whole.IsZero)
            return 0;

        // At least 64 digits of the quotient, and a last digit of one if anything is left over. So this rounds only once.
        var shift = (int)(64 + total._whole.GetBitLength() - _whole.GetBitLength());
        var quotient = BigInteger.DivRem(_whole << shift, total._whole, out var rest);
        return Math.ScaleB((double)(UInt128)(rest.IsZero ? quotient : quotient | 1), -shift);
    }

    /// <summary>Compares two sums whose weights have at most the given relative error.</summary>
    /// <returns>A sign, or null if the error could reverse it.</returns>
    internal static int? Compare(Mass left, Mass right, double relativeError)
    {
        if (relativeError == 0)
            return left._whole.CompareTo(right._whole);
        var (a, b, _) = Align(left, right);
        var difference = (a - b).High;
        return Math.Abs(difference) <= relativeError * (a + b).High ? null : Math.Sign(difference);
    }

    // Write both rounded numbers with the larger exponent. Zero has no exponent of its own.
    private static (DoubleDouble Left, DoubleDouble Right, long Exponent) Align(Mass left, Mass right)
    {
        var exponent = left._rounded.High == 0 ? right._exponent
            : right._rounded.High == 0 ? left._exponent
            : Math.Max(left._exponent, right._exponent);
        return (Shift(left), Shift(right), exponent);

        DoubleDouble Shift(Mass mass) =>
            mass._rounded.High == 0 ? 0 : mass._rounded.Scale((int)Math.Max(mass._exponent - exponent, -2000));
    }
}
