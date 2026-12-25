// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

/// <summary>A number held exactly as the sum of two doubles: the nearest double, and what is left over.</summary>
internal readonly struct DoublePair
{
    // Between these, no product below overflows or loses bits to underflow.
    private const double Smallest = 1e-100;
    private const double Largest = 1e100;

    // The most that the quotient can be off, as a share of it. The remarks on TryDivide give the reason.
    private const double ErrorBound = 1.0 / (1L << 50) / (1L << 50);

    private readonly double _high;
    private readonly double _low;

    private DoublePair(double high, double low)
    {
        (_high, _low) = (high, low);
    }

    /// <summary>Subtracts without rounding. The difference must be finite.</summary>
    /// <remarks>This is the TwoDiff of Shewchuk, https://doi.org/10.1007/PL00009321.</remarks>
    public static DoublePair Subtract(double left, double right)
    {
        var difference = left - right;
        var subtracted = left - difference;
        var kept = difference + subtracted;
        return new(difference, left - kept + (subtracted - right));
    }

    /// <summary>Takes an integer below 2^106 in size, so that the part left over has at most 53 bits.</summary>
    public static DoublePair FromInteger(Int128 value)
    {
        var nearest = (double)value;
        return new(nearest, (double)(value - (Int128)nearest));
    }

    /// <summary>Divides and rounds once to the nearest double, or returns false when it cannot tell which one is nearest.</summary>
    /// <remarks>
    /// <para>
    /// With a and b as the high parts, q = a / b is rounded, but its remainder a - q·b is exact. So the exact quotient is q
    /// plus (remainder + low of a - q × low of b) / divisor. That correction is calculated in doubles, so it has an error.
    /// </para>
    /// <para>
    /// Let u = 2^-53. Each of the three terms is at most u times q·b, so adding them up rounds away at most 1 + 2 + 3 = 6 u²
    /// of q·b. The sum is then at most 3u of q·b. Dividing it by b in place of the whole divisor changes the correction by at
    /// most 3 u² of q, and rounding that division by 3 u² more. The error is therefore below 12 u², give or take terms in u³,
    /// and the check itself rounds away 1 u². The bound of 64 u² = 2^-100 leaves room, and only one quotient in about 10^14
    /// is so close to the middle of two doubles that it stays undecided.
    /// </para>
    /// <para>
    /// A quotient exactly in the middle is never decided that way, and axes such as -1 to 1 and -3 to 3 make many of those. But
    /// the division for the correction then rounds nothing. The two parts add up to the exact quotient, and the first sum rounds
    /// a tie to even.
    /// </para>
    /// </remarks>
    /// <param name="divisor">A number that is not zero.</param>
    /// <param name="quotient">The nearest double, with no meaning when the result is false.</param>
    public bool TryDivide(DoublePair divisor, out double quotient)
    {
        quotient = 0;
        if (_high == 0)
        {
            return true;
        }

        if (!(Math.Abs(_high) is >= Smallest and <= Largest && Math.Abs(divisor._high) is >= Smallest and <= Largest))
        {
            return false;
        }

        var first = _high / divisor._high;
        var remainder = Math.FusedMultiplyAdd(-first, divisor._high, _high);
        var correction = (remainder + (_low - (first * divisor._low))) / divisor._high;

        // The two parts add up to the corrected quotient exactly. Rounding never changes the order of two numbers, so when
        // both ends of the possible range round to one double, everything between them does.
        quotient = first + correction;
        var rest = correction - (quotient - first);
        var left = Subtract(remainder, -_low);
        var isExact = divisor._low == 0 && left._low == 0
            && Math.FusedMultiplyAdd(-correction, divisor._high, left._high) == 0;
        var error = isExact ? 0 : Math.Abs(quotient) * ErrorBound;
        return quotient + (rest + error) == quotient && quotient + (rest - error) == quotient;
    }
}
