// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Compares sums of n ln n without any doubt about the order.</summary>
/// <remarks>
/// A sum is the log of ∏ nⁿ, so two sums are equal only if two whole numbers are. Those numbers can have more digits than there
/// is room for, but their factors do not. So common factors settle a tie, and logs with enough digits settle the rest.
/// </remarks>
internal static class LogSums
{
    private const int FirstPrecision = 192;

    /// <summary>Gets the sign of ∑ n ln n over the left counts minus the same sum over the right ones.</summary>
    internal static int Compare(ReadOnlySpan<long> left, ReadOnlySpan<long> right, CancellationToken cancellationToken)
    {
        // The difference is the log of a product of powers. Equal counts on the two sides cancel.
        var powers = new Dictionary<long, BigInteger>();
        for (var i = 0; i < left.Length; i++)
        {
            if (left[i] == right[i])
                continue;
            powers[left[i]] = powers.GetValueOrDefault(left[i]) + left[i];
            powers[right[i]] = powers.GetValueOrDefault(right[i]) - right[i];
        }

        (BigInteger Base, BigInteger Power)[] factors =
            [.. powers.Where(pair => pair.Key > 1 && !pair.Value.IsZero).Select(pair => ((BigInteger)pair.Key, pair.Value))];
        if (factors.Length == 0)
            return 0;

        // Few products that differ from one are this close to it, and the logs take less time than the common factors.
        var sign = Sign(factors, FirstPrecision, cancellationToken);
        if (sign != 0 || IsOne(factors, cancellationToken))
            return sign;

        // The log is not zero, so enough digits show its sign.
        for (var precision = 2 * FirstPrecision; sign == 0; precision *= 2)
            sign = Sign(factors, precision, cancellationToken);
        return sign;
    }

    /// <summary>Gets the sign of the log of a product of powers, or zero if this many binary digits do not show it.</summary>
    private static int Sign((BigInteger Base, BigInteger Power)[] factors, int precision, CancellationToken cancellationToken)
    {
        var ln2 = TwiceAtanh(1, 3, precision);
        BigInteger sum = 0, size = 0;
        foreach (var (number, power) in factors)
        {
            cancellationToken.ThrowIfCancellationRequested();
            // With 2ᵉ ≤ n < 2ᵉ⁺¹, ln n = e ln 2 + 2 atanh((n - 2ᵉ)/(n + 2ᵉ)), and that ratio is below 1/3.
            var exponent = (int)number.GetBitLength() - 1;
            var whole = BigInteger.One << exponent;
            sum += power * ((exponent * ln2) + TwiceAtanh(number - whole, number + whole, precision));
            size += BigInteger.Abs(power);
        }

        // Each of the at most 63 series in a log has an error below twice the precision, in units of its last digit.
        return BigInteger.Abs(sum) > size * 128 * precision ? sum.Sign : 0;
    }

    // Gets 2 atanh(a/b) for 0 ≤ a/b ≤ 1/3, times two to the power of the precision. The series is 2(x + x³/3 + x⁵/5 + …). It
    // has fewer than precision/3 + 2 terms, and rounding down makes each of them too small by less than two units.
    private static BigInteger TwiceAtanh(BigInteger numerator, BigInteger denominator, int precision)
    {
        var term = (numerator << precision) / denominator;
        var square = (term * term) >> precision;
        var sum = term;
        for (var divisor = 3; !term.IsZero; divisor += 2)
        {
            term = (term * square) >> precision;
            sum += term / divisor;
        }

        return sum << 1;
    }

    // Split the bases until no two of them have a common factor. A product of powers of such bases is one only if every power
    // is zero. Each split divides the product of all the bases by the common factor, so this ends.
    private static bool IsOne((BigInteger Base, BigInteger Power)[] factors, CancellationToken cancellationToken)
    {
        var open = new Stack<(BigInteger Base, BigInteger Power)>(factors);
        var separate = new List<(BigInteger Base, BigInteger Power)>();
        while (open.TryPop(out var next))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (next.Base.IsOne || next.Power.IsZero)
                continue;
            var common = BigInteger.One;
            var other = separate.FindIndex(part => !(common = BigInteger.GreatestCommonDivisor(part.Base, next.Base)).IsOne);
            if (other < 0)
            {
                separate.Add(next);
                continue;
            }

            var found = separate[other];
            separate.RemoveAt(other);
            open.Push((found.Base / common, found.Power));
            open.Push((next.Base / common, next.Power));
            open.Push((common, found.Power + next.Power));
        }

        return separate.Count == 0;
    }
}
