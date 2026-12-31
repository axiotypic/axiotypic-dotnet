// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Forecasting;

/// <summary>How much each part of a series changes in a period, apart from the scale of the whole series.</summary>
/// <remarks>
/// At scale s the level has variance s·Gain², the measurement errors s·(1 − Gain), the slope s·Slope² and the season
/// s·Season². The first three figures are then standard deviations as shares of √s.
/// </remarks>
internal readonly record struct StructuralSetting(double Gain, double Slope, double Season, double Damping)
{
    internal StructuralVariances GetVariances(double scale) =>
        new(scale * (Gain * Gain), scale * (Slope * Slope), scale * (Season * Season), scale * (1 - Gain));
}

/// <summary>The settings to search and to average over, as a cube with sides of one.</summary>
internal sealed class StructuralSettingRange(Trend trend, int season)
{
    // The upper ends are choices. docs/forecasting-plan.md gives the reasons.
    internal const double LargestSlope = 0.2;
    internal const double LargestSeason = 0.5;
    internal const double SmallestDamping = 0.8;
    internal const double LargestDamping = 0.98;

    internal Trend Trend => trend;
    internal int Season => season;

    /// <summary>Gets the number of coordinates: the gain, then those of the slope, the season and the damping that
    /// apply.</summary>
    internal int Dimensions { get; } =
        1 + (trend != Trend.None ? 1 : 0) + (season > 1 ? 1 : 0) + (trend == Trend.Damped ? 1 : 0);

    internal StructuralSetting At(ReadOnlySpan<double> point)
    {
        var next = 1;
        var slope = trend == Trend.None ? 0 : LargestSlope * point[next++];
        var seasonal = season == 1 ? 0 : LargestSeason * point[next++];
        var damping = trend == Trend.Damped
            ? SmallestDamping + (LargestDamping - SmallestDamping) * point[next]
            : 1;
        return new StructuralSetting(point[0], slope, seasonal, damping);
    }
}
