// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The possible values of a <see cref="CustomDistribution"/> and the transformation for a prior.</summary>
/// <remarks>
/// Write the density and draw values on the original scale. The model transforms the sampler's coordinates and
/// adds the log Jacobian to the target once per parameter element. This term accounts for how a change
/// of scale stretches or shrinks a small interval. For x = exp(z), the adjustment to the log density is z.
/// Scores on the original scale omit this term.
/// </remarks>
public sealed class DistributionSupport
{
    private readonly Interval? _interval;

    private DistributionSupport(Support support, string range, Interval? interval = null) =>
        (Support, Range, _interval) = (support, range, interval);

    /// <summary>Any finite value. The sampler uses the value itself.</summary>
    public static DistributionSupport Real { get; } = new(Support.Real, "finite");

    /// <summary>Values greater than zero. The sampler uses the natural logarithm.</summary>
    public static DistributionSupport Positive { get; } = new(Support.Positive, "positive");

    /// <summary>Values strictly between zero and one. The sampler uses the log odds.</summary>
    public static DistributionSupport Unit { get; } = new(Support.Unit, "strictly between 0 and 1", new Interval(0, 1));

    /// <summary>Values strictly above a finite lower bound. The coordinate is log(value − lower).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The bound is not finite.</exception>
    public static DistributionSupport Above(double lower)
    {
        if (!double.IsFinite(lower))
        {
            throw new ArgumentOutOfRangeException(nameof(lower));
        }

        return lower == 0 ? Positive : new DistributionSupport(
            new Support(ParameterTransform.LowerLog, new Interval(lower, double.PositiveInfinity)), $"above {lower}");
    }

    /// <summary>Values strictly below a finite upper bound. The coordinate is −log(upper − value).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The bound is not finite.</exception>
    public static DistributionSupport Below(double upper)
    {
        if (!double.IsFinite(upper))
        {
            throw new ArgumentOutOfRangeException(nameof(upper));
        }

        return new DistributionSupport(
            new Support(ParameterTransform.UpperLog, new Interval(double.NegativeInfinity, upper)), $"below {upper}");
    }

    /// <summary>Values between fixed bounds. The sampler uses the log odds of the fraction along the interval.</summary>
    /// <remarks>As in <see cref="Uniform"/>, observations may equal a bound. Draws must lie strictly inside.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">A bound is not finite or the upper bound is not greater.</exception>
    public static DistributionSupport Between(double lower, double upper)
    {
        var interval = Interval.Create(lower, upper);
        return new DistributionSupport(interval.Support, $"between {lower} and {upper}, inclusive", interval);
    }

    internal Support Support { get; }
    internal string Range { get; }

    internal bool Contains(double value)
    {
        if (_interval is not { } interval)
        {
            return Support.Transform switch
            {
                ParameterTransform.LowerLog => value > Support.Bounds!.Value.Lower,
                ParameterTransform.UpperLog => value < Support.Bounds!.Value.Upper,
                _ => this == Real || value > 0,
            };
        }

        return this == Unit ? value > 0 && value < 1 : value >= interval.Lower && value <= interval.Upper;
    }

    internal Expr? LogJacobian(Expr coordinates)
    {
        if (_interval is not { } interval)
        {
            return this == Real ? null : Support.Transform == ParameterTransform.UpperLog ? -coordinates : coordinates;
        }

        var logSlope = Functions.LogLogistic(coordinates) + Functions.Log1mLogistic(coordinates);
        return interval.LogWidth == 0 ? logSlope : logSlope + interval.LogWidth;
    }

    internal double Coordinate(double value)
    {
        if (_interval is not { } interval)
        {
            return Support.Transform switch
            {
                ParameterTransform.LowerLog => new Interval(Support.Bounds!.Value.Lower, value).LogWidth,
                ParameterTransform.UpperLog => -new Interval(value, Support.Bounds!.Value.Upper).LogWidth,
                _ => this == Real ? value : Math.Log(value),
            };
        }

        // Neither the width nor the ratio of the two distances has to fit in a double.
        return new Interval(interval.Lower, value).LogWidth - new Interval(value, interval.Upper).LogWidth;
    }
}
