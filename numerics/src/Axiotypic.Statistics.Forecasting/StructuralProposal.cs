// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Forecasting;

/// <summary>Chooses the settings to weigh. A pilot finds the good ones, and most of the others go near them.</summary>
/// <remarks>
/// The first half of the pilot is spread evenly. The second half goes near the good points of the first, because a long
/// history can leave only a few of those. Each round then places the proposal for the next one. That keeps every round a
/// fair estimate, because each point is weighed by the density that it came from.
/// <para>
/// The points are deterministic. The pilot takes the first of a <see cref="SobolSequence"/>. A round of n points takes
/// those from 4n to 5n, so no two rounds share a point and each round fills the cube evenly.
/// </para>
/// </remarks>
internal sealed class StructuralProposal
{
    private const int HalfPilot = 512;
    private const int CenterCount = 256;
    private const double UniformShare = 0.2;

    // One center in four has a wider bump. The good settings often lie along a bent ridge at the ends of the ranges, and
    // points between the narrow bumps and the uniform part would otherwise get large weights.
    private const int WideEvery = 4;
    private const double WideFactor = 2;

    // A pilot that found only a few good points says little about the spread around them.
    private const double SmallestDeviation = 0.02;
    private const double LargestDeviation = 0.25;

    private readonly int _dimensions;
    private readonly double[][] _centers = new double[CenterCount][];
    private readonly double[] _deviations;
    private readonly double _logScale;

    /// <summary>Weighs the pilot points and places the first proposal around the good ones.</summary>
    internal static StructuralProposal Create(int dimensions, Func<double[], double> logWeight)
    {
        var points = new double[HalfPilot][];
        var weights = new double[HalfPilot];
        for (var i = 0; i < HalfPilot; i++)
        {
            points[i] = SobolSequence.GetPoint((uint)i, dimensions);
            weights[i] = logWeight(points[i]);
        }

        var first = new StructuralProposal(dimensions, points, weights);
        var refined = new double[HalfPilot][];
        for (var i = 0; i < HalfPilot; i++)
        {
            (refined[i], var logDensity) = first.GetPoint(HalfPilot + i);
            weights[i] = logWeight(refined[i]) - logDensity;
        }

        return new StructuralProposal(dimensions, refined, weights);
    }

    /// <summary>Places a proposal around weighted points. The weights already allow for where the points came from.</summary>
    internal StructuralProposal(int dimensions, double[][] points, double[] logWeights)
    {
        _dimensions = dimensions;
        _deviations = new double[dimensions];
        var largest = logWeights.Max();
        var weights = Array.ConvertAll(logWeights, weight => Math.Exp(weight - largest));
        var total = weights.Sum();
        var effective = total * total / TensorPrimitives.SumOfSquares<double>(weights);
        var width = Math.Max(0.25, Math.Pow(effective, -1.0 / (_dimensions + 4)));
        for (var axis = 0; axis < _dimensions; axis++)
        {
            var mean = 0.0;
            var square = 0.0;
            for (var i = 0; i < points.Length; i++)
            {
                mean += weights[i] / total * points[i][axis];
                square += weights[i] / total * points[i][axis] * points[i][axis];
            }

            _deviations[axis] = Math.Clamp(width * Math.Sqrt(Math.Max(0, square - mean * mean)), SmallestDeviation,
                LargestDeviation);
        }

        _logScale = -History.Sum(Array.ConvertAll(_deviations, d => Math.Log(d * Math.Sqrt(2 * Math.PI))));

        // One coordinate of a point chooses its center. It fills the cube more evenly if neighboring centers are also near each
        // other, so follow the first axis in eight strips, up the second axis in one and down it in the next.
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
    internal (double[] Point, double LogDensity) At(int index, int count) => GetPoint(4 * count + index);

    private (double[] Point, double LogDensity) GetPoint(int index)
    {
        var uniform = SobolSequence.GetPoint((uint)index, _dimensions + 1);
        var point = uniform[1..];
        if (uniform[0] >= UniformShare)
        {
            var center = Math.Min(CenterCount - 1, (int)((uniform[0] - UniformShare) / (1 - UniformShare) * CenterCount));
            for (var axis = 0; axis < _dimensions; axis++)
            {
                // Reflect what falls outside, so the density does not drop toward an end, where the best settings often are.
                var value = Math.Abs(_centers[center][axis]
                    + GetFactor(center) * _deviations[axis] * NormalDistribution.Standard.Quantile(point[axis]));
                value = Math.IEEERemainder(value, 2);
                point[axis] = Math.Abs(value);
            }
        }

        // Every point can come from every part of the mixture, whichever part gave it.
        var density = 0.0;
        for (var source = 0; source < CenterCount; source++)
        {
            var center = _centers[source];
            var factor = GetFactor(source);
            var product = Math.Pow(factor, -_dimensions);
            for (var axis = 0; axis < _dimensions && product > 0; axis++)
            {
                product *= Reflected(point[axis], center[axis], factor * _deviations[axis]);
            }

            density += product;
        }

        return (point, Math.Log(UniformShare + (1 - UniformShare) * Math.Exp(_logScale) * density / CenterCount));
    }

    private static double GetFactor(int center) => center % WideEvery == WideEvery - 1 ? WideFactor : 1;

    // The point itself and its images behind the two ends, whose places are ±x + 2k. The images left out are at least three
    // away, which is six of the widest deviations.
    private static double Reflected(double point, double center, double deviation)
    {
        return Bump(Math.Abs(point - center)) + Bump(point + center) + Bump(2 - point - center) + Bump(2 + point - center)
            + Bump(2 - point + center) + Bump(2 + point + center) + Bump(4 - point - center);

        double Bump(double distance)
        {
            var ratio = distance / deviation;
            return ratio < 9 ? Math.Exp(-0.5 * ratio * ratio) : 0;
        }
    }
}
