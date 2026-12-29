// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

/// <summary>A number held as the sum of two doubles: the nearest double, and what is left over. Most are exact.</summary>
internal readonly struct DoublePair
{
    // Between these, no product below overflows or loses bits to underflow.
    private const double Smallest = 1e-100;
    private const double Largest = 1e100;

    // The most that the quotient can be off, as a share of it. The remarks on TryDivide give the reason.
    private const double ErrorBound = 1.0 / (1L << 50) / (1L << 50);

    // Four times the square of 2^-53. The remarks on SubtractNearest give the reason.
    private const double PairSpacing = 1.0 / (1L << 52) / (1L << 52);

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

    /// <summary>Rounds to a pair. What it leaves out is at most 2^-106 of a number that is not near the limits of a double.</summary>
    public static DoublePair FromExact(ExactNumber value)
    {
        var nearest = value.ToDouble();
        return new(nearest, double.IsFinite(nearest) ? (value - ExactNumber.FromDouble(nearest)).ToDouble() : 0);
    }

    /// <summary>Subtracts a number that <see cref="FromExact"/> rounded.</summary>
    /// <remarks>
    /// Let u = 2^-53. The high parts subtract without an error. The low part of the difference is at most u times it, and that of
    /// the right number u times that number, so subtracting them rounds away at most u² of the two together. The right number
    /// itself was off by u² of its size. That makes at most u² × (|difference| + 2 |right|). A divisor from <see cref="FromExact"/>
    /// adds u² of the quotient. The bound below is at least twice the sum. It grows when the difference is small, and is infinite
    /// or NaN when the difference is zero.
    /// </remarks>
    /// <param name="left">The number to subtract from.</param>
    /// <param name="right">The rounded number.</param>
    /// <param name="uncertainty">
    /// The most that a quotient of the result and a number from <see cref="FromExact"/> can be off because of the rounding, as a
    /// share of it.
    /// </param>
    public static DoublePair SubtractNearest(double left, DoublePair right, out double uncertainty)
    {
        var difference = Subtract(left, right._high);
        var result = Subtract(difference._high, right._low - difference._low);
        uncertainty = PairSpacing * (1 + ((Math.Abs(difference._high) + Math.Abs(right._high)) / Math.Abs(result._high)));
        return result;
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
    public bool TryDivide(DoublePair divisor, out double quotient) => TryDivide(divisor, 0, out quotient);

    /// <summary>Divides as <see cref="TryDivide(DoublePair, out double)"/> does, when the two numbers were rounded before.</summary>
    /// <param name="divisor">A number that is not zero.</param>
    /// <param name="uncertainty">The most that the quotient can be off because of that, as a share of it.</param>
    /// <param name="quotient">The double nearest to the quotient of the original numbers.</param>
    public bool TryDivide(DoublePair divisor, double uncertainty, out double quotient)
    {
        quotient = 0;
        if (_high == 0)
        {
            return uncertainty == 0;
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
        var isExact = uncertainty == 0 && divisor._low == 0 && left._low == 0
            && Math.FusedMultiplyAdd(-correction, divisor._high, left._high) == 0;
        var error = isExact ? 0 : Math.Abs(quotient) * (ErrorBound + uncertainty);
        return quotient + (rest + error) == quotient && quotient + (rest - error) == quotient;
    }
}
