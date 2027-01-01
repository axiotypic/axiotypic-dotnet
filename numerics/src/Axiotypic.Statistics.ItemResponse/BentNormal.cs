// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.Integration;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>A normal curve that two numbers bend.</summary>
/// <remarks>
/// <para>
/// The logarithm of the density at <c>z</c> is <c>−z² / 2 + tilt · tanh(z) + split · log(cosh(z))</c>, plus a constant that
/// makes the area 1. With both numbers at zero this is the normal curve. The mean is not 0 and the standard deviation is not 1
/// in general.
/// </para>
/// <para>
/// The two functions have derivatives of every order, so sums over equal steps are as accurate as for a normal curve. Neither
/// grows faster than <c>|z|</c>, so the tails always fall like those of a normal curve.
/// </para>
/// </remarks>
internal sealed class BentNormal
{
    // The second derivative of tanh is largest at 4 / (3√3), and the third is 2 at zero. The third derivative of log cosh is
    // the second one of tanh.
    private const double LargestTanhCurvature = 0.7698003589195011;
    private const double LargestTanhThirdDerivative = 2;

    private const double Spacing = 0.1;
    private const double CellWidth = 0.25;
    private static readonly GaussLegendreRule s_rule = GaussLegendreRule.Create(16);

    private readonly double _logConstant;
    private readonly Lazy<double[]> _cumulative;

    internal BentNormal(double tilt, double split)
    {
        Tilt = tilt;
        Split = split;
        _cumulative = new(AddCells);

        // Subtract the highest value first, because the density can be too large for a double before it is scaled.
        var half = (int)Math.Ceiling(Range / Spacing);
        var logs = new double[2 * half + 1];
        for (var i = 0; i < logs.Length; i++)
        {
            logs[i] = GetLogDensity((i - half) * Spacing);
        }

        var highest = logs.Max();
        var (total, sum, tanhSum, logCoshSum) = (0.0, 0.0, 0.0, 0.0);
        for (var i = 0; i < logs.Length; i++)
        {
            var z = (i - half) * Spacing;
            var weight = Math.Exp(logs[i] - highest);
            total += weight;
            sum += weight * z;
            tanhSum += weight * Math.Tanh(z);
            logCoshSum += weight * LogCosh(z);
        }

        _logConstant = highest + Math.Log(total * Spacing);
        Mean = sum / total;
        TanhMean = tanhSum / total;
        LogCoshMean = logCoshSum / total;
        var (squares, first, cross, second) = (0.0, 0.0, 0.0, 0.0);
        for (var i = 0; i < logs.Length; i++)
        {
            var z = (i - half) * Spacing;
            var weight = Math.Exp(logs[i] - highest) / total;
            var (tanh, logCosh) = (Math.Tanh(z) - TanhMean, LogCosh(z) - LogCoshMean);
            squares += weight * (z - Mean) * (z - Mean);
            first += weight * tanh * tanh;
            cross += weight * tanh * logCosh;
            second += weight * logCosh * logCosh;
        }

        Deviation = Math.Sqrt(squares);
        Information = (first, cross, second);
    }

    internal double Tilt { get; }

    internal double Split { get; }

    /// <summary>
    /// How far a sum over the curve has to go on each side of zero. A positive split moves the two ends of the curve outward by
    /// as much.
    /// </summary>
    internal double Range => MarginalLikelihood.Range + Math.Max(Split, 0);

    internal double Mean { get; }

    internal double Deviation { get; }

    /// <summary>The mean of tanh under the curve.</summary>
    internal double TanhMean { get; }

    /// <summary>The mean of log cosh under the curve.</summary>
    internal double LogCoshMean { get; }

    /// <summary>The variances of the two functions under the curve, with their covariance between them.</summary>
    internal (double First, double Cross, double Second) Information { get; }

    /// <summary>The largest size of the slope that the two numbers add to the logarithm of the density.</summary>
    internal double LargestSlope => Math.Abs(Tilt) + Math.Abs(Split);

    /// <summary>The largest size of the second derivative of the logarithm of the density.</summary>
    internal double LargestCurvature => 1 + LargestTanhCurvature * Math.Abs(Tilt) + Math.Abs(Split);

    /// <summary>The largest size of the third derivative of the logarithm of the density.</summary>
    internal double LargestThirdDerivative =>
        LargestTanhThirdDerivative * Math.Abs(Tilt) + LargestTanhCurvature * Math.Abs(Split);

    internal static double LogCosh(double z) => Math.Abs(z) + double.LogP1(Math.Exp(-2 * Math.Abs(z))) - Math.Log(2);

    /// <summary>Gets the logarithm of the density.</summary>
    internal double GetLogDensity(double z) => -0.5 * z * z + GetBend(z) - _logConstant;

    /// <summary>Gets what the two numbers add to the logarithm of the density, with its first two derivatives.</summary>
    internal (double Value, double Slope, double Curvature) GetBendDerivatives(double z)
    {
        var tanh = Math.Tanh(z);
        var slope = 1 / (Math.Cosh(z) * Math.Cosh(z));
        return (GetBend(z), Tilt * slope + Split * tanh, slope * (Split - 2 * Tilt * tanh));
    }

    internal double GetBend(double z) => Tilt * Math.Tanh(z) + Split * LogCosh(z);

    /// <summary>Draws a value. It uses one uniform value, and finds the point with that share of the area below it.</summary>
    internal double Sample(Philox random)
    {
        var areas = _cumulative.Value;
        var area = random.NextDouble() * areas[^1];
        var cell = Array.BinarySearch(areas, area);
        cell = Math.Min(cell < 0 ? ~cell - 1 : cell, areas.Length - 2);
        var start = -Range + cell * CellWidth;
        return PeakSearch.SolveFalling(z => area - areas[cell] - GetArea(start, z), start, start + CellWidth);
    }

    /// <summary>Gets the area below an ability, after the curve moved to a mean of 0 and a standard deviation of 1.</summary>
    internal double GetShareBelow(double ability)
    {
        var z = Mean + Deviation * ability;
        if (Math.Abs(z) >= Range)
        {
            return z < 0 ? 0 : 1;
        }

        var areas = _cumulative.Value;
        var cell = Math.Min((int)((z + Range) / CellWidth), areas.Length - 2);
        return (areas[cell] + GetArea(-Range + cell * CellWidth, z)) / areas[^1];
    }

    /// <summary>Gets the area below the start of each cell, and the whole area at the end.</summary>
    private double[] AddCells()
    {
        var areas = new double[(int)Math.Ceiling(2 * Range / CellWidth) + 1];
        for (var cell = 1; cell < areas.Length; cell++)
        {
            var start = -Range + (cell - 1) * CellWidth;
            areas[cell] = areas[cell - 1] + GetArea(start, start + CellWidth);
        }

        return areas;
    }

    private double GetArea(double from, double to)
    {
        var (center, half) = ((from + to) / 2, (to - from) / 2);
        var sum = 0.0;
        for (var i = 0; i < s_rule.Nodes.Length; i++)
        {
            sum += s_rule.Weights[i] * Math.Exp(GetLogDensity(center + half * s_rule.Nodes[i]));
        }

        return half * sum;
    }
}
