// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Statistics;

/// <summary>A smooth curve that estimates the density of the population behind a sample.</summary>
/// <remarks>
/// The curve is undefined if the sample has a missing or infinite value, or if a rule had to choose a bandwidth for
/// values that are all equal. It then has no points, and its bandwidth and mode are NaN.
/// </remarks>
public sealed class DensityCurve
{
    internal static readonly DensityCurve Undefined = new([], [], double.NaN, double.NaN);

    internal DensityCurve(double[] points, double[] heights, double bandwidth, double mode)
    {
        Points = points;
        Heights = heights;
        Bandwidth = bandwidth;
        Mode = mode;
    }

    /// <summary>Gets the positions at which the density was estimated, in ascending order.</summary>
    public ReadOnlyMemory<double> Points { get; }

    /// <summary>Gets the estimated density at each of <see cref="Points"/>.</summary>
    /// <remarks>The area under straight lines between the points is 1 to within 0.0001.</remarks>
    public ReadOnlyMemory<double> Heights { get; }

    /// <summary>Gets the bandwidth, whether a rule chose it or the caller did.</summary>
    public double Bandwidth { get; }

    /// <summary>Gets the position of the highest peak.</summary>
    /// <remarks>
    /// A parabola through the logarithms of three neighboring heights locates the top of each peak, so the mode can fall
    /// between two of <see cref="Points"/>. The curve there is within 1% of its greatest height. If two peaks are that
    /// close in height, the mode can be on either. It differs from <c>SpanPrimitives.Mode</c>, which gives the most
    /// frequent value.
    /// </remarks>
    public double Mode { get; }
}
