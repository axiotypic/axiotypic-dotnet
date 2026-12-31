// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Statistics.Distributions;

/// <summary>
/// Sums negative binomial probabilities as integers over a power of two. A tail that a <see cref="double"/> can hold is
/// then exact, so a quantile at it gives the right count.
/// </summary>
/// <remarks>
/// The probability of zero is the probability of a success to the power of the precision. This works only if that is an
/// integer over a power of two. With a mean of 1.5 and a precision of 0.5 it is 1/2, the square root of 1/4. When it is
/// irrational, so is every sum, and no <see cref="double"/> equals one.
/// </remarks>
internal sealed class NegativeBinomialSums
{
    // This leaves room to add up every weight. A sum that needs more bits than this does not fit in a double.
    private const int MostBits = 120;

    // The precision and the probability of a failure, each as an integer over two to a power.
    private readonly ulong _precision;
    private readonly int _precisionPower;
    private readonly ulong _failure;
    private readonly int _failurePower;

    // The probability of zero, in the same form.
    private readonly ulong _none;
    private readonly long _nonePower;

    private NegativeBinomialSums(
        (ulong Value, int Power) precision, (ulong Value, int Power) failure, (ulong Value, long Power) none)
    {
        (_precision, _precisionPower) = precision;
        (_failure, _failurePower) = failure;
        (_none, _nonePower) = none;
    }

    /// <summary>Gets the sums for a distribution, or null if this class cannot give them.</summary>
    /// <param name="precision">The precision.</param>
    /// <param name="success">The probability of a success, without any rounding.</param>
    public static NegativeBinomialSums? Create(double precision, double success)
    {
        var (value, power) = Split(precision);
        var (root, rootPower) = Split(success);

        // The power of two for a success is halved below as often as the one for the precision says. So with at most 62
        // in the first, the second is at most 5.
        if (power > 5 || rootPower > 62 || precision > int.MaxValue)
        {
            return null;
        }

        if (power < 0)
        {
            (value, power) = ((ulong)precision, 0);
        }

        var failure = ((1UL << rootPower) - root, rootPower);

        // A precision of n / 2ᵇ takes b square roots and then the power n.
        for (var i = 0; i < power; i++)
        {
            var next = (ulong)Math.Sqrt(root);
            if (next * next != root || int.IsOddInteger(rootPower))
            {
                return null;
            }

            (root, rootPower) = (next, rootPower / 2);
        }

        // A root above one is at least three. A power of it over 64 bits is odd, so it does not fit in a double.
        var none = 1UL;
        for (var i = 0UL; root > 1 && i < value; i++)
        {
            if (none > ulong.MaxValue / root)
            {
                return null;
            }

            none *= root;
        }

        return new NegativeBinomialSums((value, power), failure, (none, rootPower * (long)value));
    }

    /// <summary>
    /// Gets the probabilities of <paramref name="k"/> or less and of more, each rounded once, or null if the integers do
    /// not fit.
    /// </summary>
    /// <param name="k">The count, which is not negative.</param>
    /// <param name="whole">What the two add up to, which is a power of two.</param>
    public (double Lower, double Upper)? GetTails(int k, double whole)
    {
        // Each count divides by its own size and by two powers of two. The factors of two in k! are k less its one bits.
        var step = _precisionPower + _failurePower;
        var bits = (step * (long)k) + k - BitOperations.PopCount((uint)k);
        if (bits > MostBits)
        {
            return null;
        }

        // The weight of a count is its probability over that of zero. Neither the division nor the shift leaves a rest.
        var most = UInt128.One << MostBits;
        var weight = UInt128.One << (int)bits;
        var sum = weight;

        for (var i = 0; i < k; i++)
        {
            var factor = (UInt128)(_precision + ((ulong)i << _precisionPower)) * _failure;
            if (weight > most / factor)
            {
                return null;
            }

            weight = (weight * factor / (uint)(i + 1)) >> step;
            sum += weight;
        }

        if (sum > most / _none)
        {
            return null;
        }

        sum *= _none;
        var power = bits + _nonePower;
        var lower = Scale(sum);

        // The sum is at most 2 to the power of 120. So with a larger power the lower tail is at most a half, and the
        // difference keeps the digits of the other tail.
        return power <= MostBits
            ? (lower, Scale((UInt128.One << (int)power) - sum))
            : (lower, whole - lower);

        double Scale(UInt128 value)
        {
            return Math.ScaleB(whole * (double)value, (int)Math.Max(-power, -10_000));
        }
    }

    /// <summary>Writes a positive number as an odd integer over two to a power.</summary>
    private static (ulong Value, int Power) Split(double number)
    {
        var shift = 52 - Math.ILogB(number);
        var digits = (ulong)Math.ScaleB(number, shift);
        var zeros = BitOperations.TrailingZeroCount(digits);
        return (digits >> zeros, shift - zeros);
    }
}
