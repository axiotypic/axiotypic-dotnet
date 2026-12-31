// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public sealed partial class TwoWayTable
{
    /// <summary>Tests independence without continuity correction using the Cressie–Read power divergence.
    /// Powers 1, 0, −0.5 and −1 give Pearson, likelihood ratio, Freeman–Tukey and reverse likelihood ratio.
    /// A zero count gives infinity for powers at or below −1. An empty margin gives NaN.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The power is not finite.</exception>
    public TableTestResult PowerDivergence(double power)
    {
        if (!double.IsFinite(power))
            throw new ArgumentOutOfRangeException(nameof(power));

        var degrees = (RowCount - 1) * (ColumnCount - 1);
        if (_rows.Contains(0L) || _columns.Contains(0L))
            return new(double.NaN, degrees);
        if (power == 1)
            return new(Independence(continuityCorrection: false).Statistic, degrees);
        if (power == 0)
            return new(2.0 * Total * MutualInformation, degrees);

        var sum = 0.0;
        for (var i = 0; i < RowCount; i++)
        {
            for (var j = 0; j < ColumnCount; j++)
            {
                var expected = (double)_rows[i] * _columns[j] / Total;
                sum += Contribution(_counts[i, j], expected, Difference(i, j), power);
            }
        }

        return new(sum, degrees);
    }

    /// <summary>Partitions the independence likelihood ratio into Lancaster–Irwin two-by-two tests.
    /// In row-major order, each row after the first is compared with all previous rows combined,
    /// and each column after the first with all previous columns combined. Each regular part has one
    /// degree of freedom. A part with an empty margin contributes zero with zero degrees of freedom
    /// and no p-value. The returned array belongs to the caller.</summary>
    public TableTestResult[] Partition()
    {
        var parts = new TableTestResult[(RowCount - 1) * (ColumnCount - 1)];
        var above = new long[ColumnCount];
        var index = 0;
        for (var i = 0; i < RowCount; i++)
        {
            long upperLeft = 0;
            long left = 0;
            for (var j = 0; j < ColumnCount; j++)
            {
                var current = _counts[i, j];
                if (i > 0 && j > 0)
                    parts[index++] = Split(upperLeft, above[j], left, current);

                upperLeft += above[j];
                left += current;
                above[j] += current;
            }
        }

        return parts;
    }

    private static TableTestResult Split(long a, long b, long c, long d)
    {
        var first = a + b;
        var second = c + d;
        var left = a + c;
        var right = b + d;
        if (first == 0 || second == 0 || left == 0 || right == 0)
            return new(0, 0);

        var total = (double)(first + second);
        var difference = (double)(((Int128)a * d) - ((Int128)b * c)) / total;
        var statistic = Contribution(a, (double)first * left / total, difference, 0)
            + Contribution(b, (double)first * right / total, -difference, 0)
            + Contribution(c, (double)second * left / total, -difference, 0)
            + Contribution(d, (double)second * right / total, difference, 0);
        return new(statistic, 1);
    }

    // Cressie and Read (1984), doi:10.1111/j.2517-6161.1984.tb01318.x.
    // Center each term by subtracting O-E before summing. Use the dual divergence to avoid the pole at -1.
    private static double Contribution(double observed, double expected, double difference, double power)
    {
        if (observed == 0)
            return power <= -1 ? double.PositiveInfinity : 2 * expected / (power + 1);

        if (power < -0.5)
        {
            (observed, expected) = (expected, observed);
            difference = -difference;
            power = -1 - power;
        }

        var relative = -difference / observed;
        var ratio = expected / observed;
        var deviance = GammaFunctions.Deviance(relative, ratio);
        if (power == 0)
            return 2 * observed * deviance;

        // With z = power * log(O/E), evaluate exp(z)-1-z separately to retain small departures
        // from independence and the likelihood ratio limit as power tends to zero.
        var log = Math.Abs(relative) < 0.5 ? -GammaFunctions.LogOnePlus(relative) : -Math.Log(ratio);
        var z = power * log;
        if (z > 700)
            return Math.Exp(z + Math.Log(2 * observed) - Math.Log(power) - Math.Log(power + 1));
        if (z < -40)
            return 2 * ((-observed / power) - difference) / (power + 1);

        double remainder;
        if (Math.Abs(z) < 0.5)
        {
            var term = 0.5 * z * log;
            remainder = term;
            for (var k = 3; k <= 16; k++)
            {
                term *= z / k;
                remainder += term;
            }
        }
        else
        {
            remainder = (Math.Exp(z) - 1 - z) / power;
        }

        // Divide before multiplying by a large exponential so that only the final result can overflow.
        return (2 * observed / (power + 1)) * (deviance + remainder);
    }
}
