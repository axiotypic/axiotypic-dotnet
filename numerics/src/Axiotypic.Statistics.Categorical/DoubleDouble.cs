// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>A number held as the sum of two doubles, which gives about 32 digits instead of 16.</summary>
/// <param name="High">The sum, rounded to a double.</param>
/// <param name="Low">What that rounding leaves out.</param>
/// <remarks>The sum of two doubles is exact, and so is their product unless it is close to the smallest double. See
/// <see href="https://doi.org/10.1007/BF01397083">Dekker (1971)</see>. A result outside the range of a double is not finite.
/// </remarks>
internal readonly record struct DoubleDouble(double High, double Low)
{
    public static implicit operator DoubleDouble(double value) => new(value, 0);

    public static DoubleDouble operator +(DoubleDouble left, DoubleDouble right)
    {
        var (high, low) = Sum(left.High, right.High);
        var (next, last) = Sum(left.Low, right.Low);
        (high, low) = Normalize(high, low + next);
        return Normalize(high, low + last);
    }

    // When adding a single count, only the running sum has a low part.
    internal DoubleDouble Add(double value)
    {
        var (high, low) = Sum(High, value);
        return Normalize(high, Low + low);
    }

    // The two returned parts and the remainder add up to the exact sum.
    internal DoubleDouble Add(double value, out double remainder)
    {
        var (high, low) = Sum(High, value);
        (low, remainder) = Sum(Low, low);
        return Sum(high, low);
    }

    public static DoubleDouble operator -(DoubleDouble value) => new(-value.High, -value.Low);

    public static DoubleDouble operator -(DoubleDouble left, DoubleDouble right) => left + -right;

    public static DoubleDouble operator *(DoubleDouble left, DoubleDouble right)
    {
        var high = left.High * right.High;
        var low = Math.FusedMultiplyAdd(left.High, right.High, -high);
        return Normalize(high, low + ((left.High * right.Low) + (left.Low * right.High)));
    }

    public static DoubleDouble operator /(DoubleDouble left, DoubleDouble right)
    {
        // Each quotient of doubles gives 16 more digits.
        var first = left.High / right.High;
        var rest = left - (right * first);
        var second = rest.High / right.High;
        rest -= right * second;
        return Normalize(first, second) + (rest.High / right.High);
    }

    /// <summary>Converts a count without rounding.</summary>
    internal static DoubleDouble FromInt64(long value)
    {
        // Each half has at most 32 bits.
        var low = value & uint.MaxValue;
        return Sum(value - low, low);
    }

    /// <summary>Gets the square root of a number that is not negative.</summary>
    internal static DoubleDouble Sqrt(DoubleDouble value)
    {
        var root = Math.Sqrt(value.High);
        return root == 0 ? 0 : Normalize(root, (value - Product(root, root)).High / (2 * root));
    }

    /// <summary>Multiplies by a power of two.</summary>
    internal DoubleDouble Scale(int exponent) => new(Math.ScaleB(High, exponent), Math.ScaleB(Low, exponent));

    private static DoubleDouble Product(double left, double right)
    {
        var high = left * right;
        return new(high, Math.FusedMultiplyAdd(left, right, -high));
    }

    // The sum of any two doubles.
    private static DoubleDouble Sum(double left, double right)
    {
        var high = left + right;
        var added = high - left;
        return new(high, (left - (high - added)) + (right - added));
    }

    // The sum of a double and a smaller correction.
    private static DoubleDouble Normalize(double high, double low)
    {
        var sum = high + low;
        return new(sum, low - (sum - high));
    }
}
