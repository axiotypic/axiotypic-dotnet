// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Numerics.Optimization;

namespace Axiotypic.Numerics.Statistics;

public static partial class KernelDensity
{
    private static readonly ScalarSolverOptions s_solverOptions = new() { AbsoluteTolerance = 1e-10 };
    private static readonly ScalarSolverOptions s_peakOptions = new() { AbsoluteTolerance = 1e-4 };

    /// <summary>Applies the rule to distinct values, and returns the bandwidth as a fraction of their range.</summary>
    private static double ApplySheatherJones(
        ReadOnlySpan<double> values, ReadOnlySpan<double> weights, double total, double range, double scale)
    {
        // Weights far apart can round the spread to zero, and a range that overflows makes it undefined.
        if (!(scale > 0) || !double.IsFinite(range))
        {
            return scale;
        }

        var positions = new double[values.Length];
        var shares = new double[values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            positions[i] = (values[i] - values[0]) / range / scale;
            shares[i] = weights[i] / total;
        }

        return scale * SolveSheatherJones(positions, shares, total);
    }

    /// <summary>
    /// Solves the equation of Sheather and Jones for the bandwidth, with all lengths in units of the scale of the sample.
    /// </summary>
    /// <remarks>
    /// The best bandwidth for a large sample depends on the average squared curvature of the unknown density. The method
    /// estimates that from the sample with a kernel of its own, whose width depends on the bandwidth, and finds the
    /// bandwidth at which the two agree. See Sheather and Jones (1991), A reliable data-based bandwidth selection method for
    /// kernel density estimation, https://doi.org/10.1111/j.2517-6161.1991.tb01857.x. The constants and the scale, which is
    /// the smaller of the standard deviation and the interquartile range / 1.349, are those of <c>bw.SJ</c> in R.
    /// </remarks>
    /// <param name="positions">The distinct values in ascending order, in units of the scale.</param>
    /// <param name="shares">The weight of each value, as a share of the total.</param>
    /// <param name="total">The size of the sample.</param>
    private static double SolveSheatherJones(double[] positions, double[] shares, double total)
    {
        var pairs = new PairSums(positions, shares);
        var size = Math.Log(total);
        var ratio = Math.Log(1.357) + ((Fourth(Math.Log(1.24) - (size / 7)) - Sixth(Math.Log(1.23) - (size / 9))) / 7);

        // The logarithm of the bandwidth that the estimated curvature gives, less that of the bandwidth it was made with.
        // It is positive for a very small bandwidth and negative for a very large one, so there is a solution.
        double Excess(double bandwidth) =>
            (-0.2 * (Math.Log(2 * Math.Sqrt(Math.PI)) + size + Fourth(ratio + (5 * bandwidth / 7)))) - bandwidth;

        // Rounded values can give several solutions, and the smallest then follows the rounding. Search from the top for
        // the largest. No density with this standard deviation needs a bandwidth above 1.144 n^(-1/5), but its estimate can
        // go past that.
        const double Step = 0.1;
        var upper = At(Math.Log(4 * 1.144) - (0.2 * size));
        while (upper.Excess >= 0)
        {
            upper = At(upper.Bandwidth + Step);
        }

        var above = upper;
        var lower = At(upper.Bandwidth - Step);
        while (lower.Excess < 0)
        {
            // The excess can rise above zero and fall back within a step. Then the highest of three points is near a peak.
            if (upper.Excess >= lower.Excess && upper.Excess >= above.Excess)
            {
                var peak = ScalarMinimization.Brent(x => -Excess(x), lower.Bandwidth, above.Bandwidth, s_peakOptions);
                if (peak.Value <= 0)
                {
                    (lower, upper) = ((peak.X, -peak.Value), above);
                    break;
                }
            }

            (lower, upper, above) = (At(lower.Bandwidth - Step), lower, upper);
        }

        return Math.Exp(RootFinding.Brent(Excess, lower.Bandwidth, upper.Bandwidth, s_solverOptions).X);

        (double Bandwidth, double Excess) At(double bandwidth) => (bandwidth, Excess(bandwidth));

        // The logarithms of the estimates of the integrals of f f'''' and of -f f'''''', where f is the density. The kernel is
        // as wide as the exponential of the argument. A very large total weight makes the kernel so narrow that a double
        // cannot hold its height, but it can hold the logarithm. Each value also pairs with itself.
        double Fourth(double width) =>
            Integral(width, 5, z => ((((z * z) - 6) * z * z) + 3) * Math.Exp(-0.5 * z * z));

        double Sixth(double width) =>
            Integral(width, 7, z => ((((((15 - (z * z)) * z * z) - 45) * z * z) + 15) * Math.Exp(-0.5 * z * z)));

        double Integral(double width, int power, Func<double, double> function) =>
            Math.Log(pairs.Sum(Math.Exp(width), function) * (total / (total - 1)) / Math.Sqrt(2 * Math.PI))
                - (power * width);
    }

    /// <summary>Adds up a function of the distance between two values over every pair of a sample.</summary>
    /// <remarks>
    /// The number of pairs grows with the square of the sample, so this moves the values to a fine grid first and compares
    /// the grid points within reach of each other. The work then grows with the sample. Each value is shared between the
    /// four points around it, in the proportions that interpolate a cubic exactly.
    /// </remarks>
    private sealed class PairSums(double[] positions, double[] shares)
    {
        // With this many grid points per unit of the function, the bandwidth changes by less than 1 part in 100,000. It can
        // change more if two solutions nearly coincide.
        private const int PointsPerWidth = 32;

        // From this index on, a double holds no fractions.
        private const double LargestIndex = 1L << 52;

        private readonly List<double> _indices = [];
        private readonly List<double> _masses = [];

        /// <summary>Gets the sum for an even function that is zero beyond the reach of a kernel.</summary>
        public double Sum(double width, Func<double, double> function)
        {
            Fill(width);
            var heights = new double[(int)(Reach * PointsPerWidth) + 1];
            for (var i = 0; i < heights.Length; i++)
            {
                heights[i] = function((double)i / PointsPerWidth);
            }

            var indices = CollectionsMarshal.AsSpan(_indices);
            var masses = CollectionsMarshal.AsSpan(_masses);
            var sum = 0.0;
            for (var i = 0; i < indices.Length; i++)
            {
                // The indices are whole numbers, so their differences are exact.
                var others = 0.0;
                for (var j = i + 1; j < indices.Length && indices[j] - indices[i] < heights.Length; j++)
                {
                    others += masses[j] * heights[(int)(indices[j] - indices[i])];
                }

                sum += masses[i] * ((masses[i] * heights[0]) + (2 * others));
            }

            return sum;
        }

        /// <summary>Shares the values between grid points, which end up distinct and in ascending order.</summary>
        private void Fill(double width)
        {
            _indices.Clear();
            _masses.Clear();
            for (var i = 0; i < positions.Length; i++)
            {
                var position = positions[i] * (PointsPerWidth / width);
                if (!(position < LargestIndex))
                {
                    Add(position, shares[i]);
                    continue;
                }

                var index = Math.Floor(position);
                var t = position - index;
                Add(index - 1, shares[i] * t * (1 - t) * (t - 2) / 6);
                Add(index, shares[i] * (t + 1) * (1 - t) * (2 - t) / 2);
                Add(index + 1, shares[i] * (t + 1) * t * (2 - t) / 2);
                Add(index + 2, shares[i] * (t + 1) * t * (t - 1) / 6);
            }
        }

        private void Add(double index, double mass)
        {
            // The last four points are consecutive, and no value is before the one that added them.
            for (var i = _indices.Count - 1; i >= 0 && _indices[i] >= index; i--)
            {
                if (_indices[i] == index)
                {
                    _masses[i] += mass;
                    return;
                }
            }

            _indices.Add(index);
            _masses.Add(mass);
        }
    }
}
