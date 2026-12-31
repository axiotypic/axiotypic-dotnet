// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Forecasting;

/// <summary>Chooses the settings to weigh. A pilot finds the good ones, and most of the others go near them.</summary>
/// <remarks>
/// The first 512 points of the pilot are spread evenly. The next 512 go near the good ones, because a long or a smooth history
/// can leave only a few of those. That repeats, up to eight times, until a tenth of them count. Each round then places the
/// proposal for the next one. Every round stays a fair estimate, because each point is weighed by the density that it came from.
/// <para>
/// The points are deterministic. Each stage of the pilot and each round takes the first points of its own scrambled copy of a
/// <see cref="SobolSequence"/>, so every one fills the cube evenly and none repeats another.
/// </para>
/// </remarks>
internal sealed class StructuralProposal
{
    private const int StageSize = 512;
    private const int CenterCount = 256;
    private const double UniformShare = 0.2;

    // Some centers have wider bumps. The good settings often lie along a bent ridge, and points between the narrow bumps and the
    // uniform part would otherwise get large weights.
    private static readonly double[] s_factors = [1, 1, 3, 1, 1, 1, 9, 1];

    // A pilot that found only a few good points says little about the spread around them.
    private const double SmallestDeviation = 1e-4;
    private const double DeviationForOne = 0.1;
    private const int StageCount = 8;
    private const double EnoughShare = 0.1;
    private const double LargestDeviation = 0.25;
    private const double WidestDeviation = 0.5;

    private readonly int _dimensions;
    private readonly double[][] _centers = new double[CenterCount][];
    private readonly double[] _deviations;
    private readonly double _effective;

    /// <summary>Weighs the pilot points and places the first proposal around the good ones.</summary>
    internal static StructuralProposal Create(int dimensions, Func<double[], double> logWeight)
    {
        var points = new double[StageSize][];
        var weights = new double[StageSize];
        for (var i = 0; i < StageSize; i++)
        {
            points[i] = SobolSequence.GetPoint((uint)i, dimensions, scramble: 1);
            weights[i] = logWeight(points[i]);
        }

        var proposal = new StructuralProposal(dimensions, points, weights);
        for (var stage = 1; stage <= StageCount; stage++)
        {
            for (var i = 0; i < StageSize; i++)
            {
                (points[i], var logDensity) = proposal.GetPoint(i, (uint)stage + 1);
                weights[i] = logWeight(points[i]) - logDensity;
            }

            proposal = new StructuralProposal(dimensions, points, weights);
            if (proposal._effective >= EnoughShare * StageSize)
            {
                break;
            }
        }

        return proposal;
    }

    /// <summary>Places a proposal around weighted points. The weights already allow for where the points came from.</summary>
    internal StructuralProposal(int dimensions, double[][] points, double[] logWeights)
    {
        _dimensions = dimensions;
        _deviations = new double[dimensions];
        var largest = logWeights.Max();
        var weights = Array.ConvertAll(logWeights, weight => Math.Exp(weight - largest));
        var total = weights.Sum();
        _effective = total * total / TensorPrimitives.SumOfSquares<double>(weights);
        var smallest = Math.Max(SmallestDeviation, DeviationForOne / _effective);
        var width = Math.Max(0.25, Math.Pow(_effective, -1.0 / (_dimensions + 4)));
        for (var axis = 0; axis < _dimensions; axis++)
        {
            var mean = 0.0;
            var square = 0.0;
            for (var i = 0; i < points.Length; i++)
            {
                mean += weights[i] / total * points[i][axis];
                square += weights[i] / total * points[i][axis] * points[i][axis];
            }

            _deviations[axis] = Math.Clamp(width * Math.Sqrt(Math.Max(0, square - mean * mean)), smallest,
                LargestDeviation);
        }

        // Neighboring centers should be near each other, so that the wide bumps go everywhere. Follow the first axis in eight
        // strips, up the second axis in one and down it in the next.
        var order = Enumerable.Range(0, points.Length).OrderBy(Strip)
            .ThenBy(i => _dimensions == 1 ? points[i][0] : Strip(i) % 2 == 0 ? points[i][1] : -points[i][1]).ToArray();

        // Equal steps through the weight each give one center, so every group of good settings keeps its share.
        var next = 0;
        var cumulative = weights[order[0]];
        for (var center = 0; center < CenterCount; center++)
        {
            while (cumulative < (center + 0.5) / CenterCount * total && next < order.Length - 1)
            {
                cumulative += weights[order[++next]];
            }

            _centers[center] = points[order[next]];
        }

        int Strip(int index) => (int)(8 * points[index][0]);
    }

    /// <summary>Gets a point of a round, and the log of its proposal density in the cube.</summary>
    /// <param name="index">The point, from zero.</param>
    /// <param name="count">The number of points in the round, a power of two from 256.</param>
    internal (double[] Point, double LogDensity) At(int index, int count) => GetPoint(index, (uint)count);

    private (double[] Point, double LogDensity) GetPoint(int index, uint scramble)
    {
        // Take one coordinate after another from its distribution given the ones before it. The point then moves smoothly with the
        // even one, so the sums over a round keep the accuracy of evenly spread points. A random choice of a center would lose it.
        var point = SobolSequence.GetPoint((uint)index, _dimensions, scramble);
        Span<double> shares = stackalloc double[CenterCount];
        shares.Fill((1 - UniformShare) / CenterCount);
        for (var axis = 0; axis < _dimensions; axis++)
        {
            var value = point[axis] = Invert(axis, shares, point[axis]);
            for (var center = 0; center < CenterCount; center++)
            {
                shares[center] *= shares[center] == 0 ? 0
                    : GetBump(value, _centers[center][axis], GetDeviation(center, axis)).Density;
            }
        }

        // Every point can come from every part of the mixture. The shares now hold the density of each bump at the point.
        return (point, Math.Log(UniformShare + TensorPrimitives.Sum<double>(shares)));
    }

    private double GetDeviation(int center, int axis) =>
        Math.Min(WidestDeviation, s_factors[center % s_factors.Length] * _deviations[axis]);

    /// <summary>Finds the coordinate below which this share of the mixture lies, given the shares of its parts.</summary>
    private double Invert(int axis, ReadOnlySpan<double> shares, double probability)
    {
        var total = UniformShare + TensorPrimitives.Sum(shares);
        var lower = 0.0;
        var upper = 1.0;
        var value = probability;
        for (var step = 0; step < 60; step++)
        {
            var mass = UniformShare * value;
            var density = UniformShare;
            for (var center = 0; center < CenterCount; center++)
            {
                if (shares[center] > 1e-9 * total)
                {
                    var bump = GetBump(value, _centers[center][axis], GetDeviation(center, axis));
                    mass += shares[center] * bump.Mass;
                    density += shares[center] * bump.Density;
                }
            }

            // Newton's step can leave the interval where the density is uneven. Near the end each one doubles the digits.
            (lower, upper) = mass < probability * total ? (value, upper) : (lower, value);
            var next = value - (mass - probability * total) / density;
            if (Math.Abs(next - value) < 1e-7)
            {
                return Math.Clamp(next, lower, upper);
            }

            value = next > lower && next < upper ? next : 0.5 * (lower + upper);
        }

        return value;
    }

    // The bumps are ones of the coordinate folded into the range, so each has images behind the two ends, at 2k plus or minus
    // the center. The images left out are at least three away, which is six of the widest deviations.
    private static (double Mass, double Density) GetBump(double value, double center, double deviation)
    {
        var mass = 0.0;
        var density = 0.0;
        for (var image = -2; image <= 1; image++)
        {
            Add((value - center - 2 * image) / deviation, 1);
            Add((-value - center - 2 * image) / deviation, -1);
        }

        return (mass, density / deviation);

        void Add(double ratio, int sign)
        {
            const double Reach = 6;
            if (ratio > Reach)
            {
                mass += sign;
            }
            else if (ratio > -Reach)
            {
                mass += sign * NormalDistribution.Standard.CumulativeProbability(ratio);
                density += NormalDistribution.Standard.Density(ratio);
            }
        }
    }
}
