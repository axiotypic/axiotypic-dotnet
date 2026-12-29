// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Forecasting;

// Resolve cancellation in the derivative only. The shared filter still
// supplies the scale, likelihood and state for every candidate.
internal sealed class LocalLevelScore
{
    private readonly (int Steps, BigInteger Difference)[] _contrasts;

    internal LocalLevelScore(ReadOnlySpan<double> history)
    {
        // The score is independent of the observation units. Use a common
        // binary unit small enough to retain every bit before subtracting.
        var exponent = int.MaxValue;
        var count = 0;
        foreach (var value in history)
        {
            if (double.IsNaN(value))
            {
                continue;
            }

            count++;
            if (value != 0)
            {
                ExactProductSum.Significand(value, out var power);
                exponent = Math.Min(exponent, power);
            }
        }

        _contrasts = new (int, BigInteger)[count - 1];
        var previous = BigInteger.Zero;
        var last = -1;
        var index = 0;
        for (var row = 0; row < history.Length; row++)
        {
            var reading = history[row];
            if (double.IsNaN(reading))
            {
                continue;
            }

            var value = BigInteger.Zero;
            if (reading != 0)
            {
                var significand = ExactProductSum.Significand(reading, out var power);
                value = (BigInteger)significand << (power - exponent);
            }

            if (last >= 0)
            {
                _contrasts[index++] = (row - last, value - previous);
            }

            previous = value;
            last = row;
        }
    }

    // Express the variances in common integer units too. The smaller
    // component can have a ratio outside the range of a double.
    internal double Evaluate(double change, double noise, int changeExponent = 0, int noiseExponent = 0)
    {
        var (q, qe) = ExactProductSum.Difference(change, 0).GetOddPart();
        var (r, re) = ExactProductSum.Difference(noise, 0).GetOddPart();
        qe += changeExponent;
        re += noiseExponent;
        q <<= Math.Max(0, qe - re);
        r <<= Math.Max(0, re - qe);

        // The difference covariance V is tridiagonal. Accumulate its
        // determinant D, the numerator N = d' adj(V) d and the last entry
        // U of adj(V) d. Differentiate in direction (1, -1) before any
        // divisions. Two previous minors suffice for each expansion.
        BigInteger determinant = 1, previousDeterminant = 0, numerator = 0, previousNumerator = 0, last = 0;
        BigInteger determinantSlope = 0, previousDeterminantSlope = 0;
        BigInteger numeratorSlope = 0, previousNumeratorSlope = 0, lastSlope = 0;
        var square = r * r;
        foreach (var (steps, d) in _contrasts)
        {
            var diagonal = steps * q + 2 * r;
            var slope = steps - 2;
            var nextDeterminant = diagonal * determinant - square * previousDeterminant;
            var nextDeterminantSlope = slope * determinant + diagonal * determinantSlope +
                2 * r * previousDeterminant - square * previousDeterminantSlope;
            var nextNumerator = diagonal * numerator - square * previousNumerator +
                d * (d * determinant + 2 * r * last);
            var nextNumeratorSlope = slope * numerator + diagonal * numeratorSlope +
                2 * r * previousNumerator - square * previousNumeratorSlope +
                d * (d * determinantSlope + 2 * (r * lastSlope - last));
            lastSlope = d * determinantSlope + r * lastSlope - last;
            last = d * determinant + r * last;
            (previousDeterminant, determinant) = (determinant, nextDeterminant);
            (previousDeterminantSlope, determinantSlope) = (determinantSlope, nextDeterminantSlope);
            (previousNumerator, numerator) = (numerator, nextNumerator);
            (previousNumeratorSlope, numeratorSlope) = (numeratorSlope, nextNumeratorSlope);
        }

        // The variable part of twice the profile log likelihood is
        // (m - 1) log D - m log N. Convert the slope to Q/(Q + R).
        var m = _contrasts.Length;
        var score = ((m - 1) * determinantSlope * numerator - m * numeratorSlope * determinant) * (q + r);
        var divisor = ExactProductSum.FromFixedPoint(2 * determinant * numerator, 0);
        var result = ExactProductSum.FromFixedPoint(score, 0).GetSum(divisor);
        return result == 0 ? score.Sign * double.Epsilon : result;
    }
}
