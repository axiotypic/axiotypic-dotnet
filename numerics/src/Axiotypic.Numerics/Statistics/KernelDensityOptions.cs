// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Statistics;

/// <summary>The bandwidth, the limits and the number of points of a density estimate.</summary>
public sealed record KernelDensityOptions
{
    /// <summary>
    /// The standard deviation of the normal curve that replaces each value, in the units of the sample, or
    /// <see langword="null"/> to let <see cref="Rule"/> choose it. Defaults to <see langword="null"/>.
    /// </summary>
    /// <remarks>A larger bandwidth gives a smoother curve and hides more detail.</remarks>
    public double? Bandwidth { get; init; }

    /// <summary>
    /// The rule that chooses the bandwidth if <see cref="Bandwidth"/> is <see langword="null"/>. Defaults to
    /// <see cref="BandwidthRule.Silverman"/>.
    /// </summary>
    public BandwidthRule Rule { get; init; } = BandwidthRule.Silverman;

    /// <summary>
    /// The smallest value that the population can have, such as zero for a standard deviation. Defaults to negative
    /// infinity, for no limit.
    /// </summary>
    public double Lower { get; init; } = double.NegativeInfinity;

    /// <summary>The largest value that the population can have. Defaults to infinity, for no limit.</summary>
    public double Upper { get; init; } = double.PositiveInfinity;

    /// <summary>The number of points on the curve, from 2 to <see cref="Array.MaxLength"/>. Defaults to 512.</summary>
    /// <remarks>
    /// Neighboring points are never more than half a bandwidth apart where the curve is above zero. If this many points
    /// cannot cover the sample that closely, the curve uses points half a bandwidth apart and leaves out the stretches
    /// that are more than nine bandwidths from every value. It can then have more points or fewer.
    /// </remarks>
    public int PointCount { get; init; } = 512;

    internal static void Validate(KernelDensityOptions options)
    {
        if (options.Bandwidth is { } bandwidth && !(double.IsFinite(bandwidth) && bandwidth > 0))
        {
            throw new ArgumentOutOfRangeException(
                nameof(options), bandwidth, "The bandwidth must be positive and finite.");
        }

        if (!Enum.IsDefined(options.Rule))
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.Rule, "Unknown bandwidth rule.");
        }

        if (!(options.Lower < options.Upper))
        {
            throw new ArgumentOutOfRangeException(
                nameof(options), options.Lower, "The lower limit must be below the upper limit.");
        }

        if (options.PointCount < 2 || options.PointCount > Array.MaxLength)
        {
            throw new ArgumentOutOfRangeException(
                nameof(options), options.PointCount, "A curve needs at least two points and must fit in an array.");
        }
    }
}
