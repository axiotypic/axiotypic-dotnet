// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Bayesian.Samples.Launches;

/// <summary>A t distribution around a peak, with its own width on each side of each main axis.</summary>
/// <remarks>
/// A posterior can fall slowly on one side of its peak and fast on the other. This choice of widths is from Geweke (1989),
/// https://doi.org/10.2307/1913710. A t distribution has long tails, so it rarely leaves out a region that matters.
/// </remarks>
public sealed class SplitT
{
    private readonly Peak _peak;
    private readonly double _freedom;
    private readonly double _logConstant;

    private SplitT(Peak peak, double freedom, double[] below, double[] above)
    {
        (_peak, _freedom, Below, Above) = (peak, freedom, below, above);

        // The density of a t vector at its center, one coordinate at a time. Each coordinate that is at the center adds a
        // degree of freedom to the next, and makes it narrower.
        _logConstant = -peak.LogVolume;
        for (var k = 0; k < below.Length; k++)
        {
            _logConstant += new StudentTDistribution(freedom + k).LogDensity(0) + (0.5 * Math.Log((freedom + k) / freedom));
        }
    }

    /// <summary>Gets the width on the negative side of each axis, as a multiple of the step in <see cref="Peak.Axes"/>.</summary>
    public IReadOnlyList<double> Below { get; }

    /// <summary>Gets the width on the positive side of each axis.</summary>
    public IReadOnlyList<double> Above { get; }

    /// <summary>Uses the same width on both sides, which gives an ordinary t distribution.</summary>
    public static SplitT Even(Peak peak, double degreesOfFreedom = 6, double width = 1)
    {
        ArgumentNullException.ThrowIfNull(peak);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(degreesOfFreedom);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        double[] widths = [.. peak.Axes.Select(_ => width)];
        return new SplitT(peak, degreesOfFreedom, widths, widths);
    }

    /// <summary>Chooses each width so that the t density is not below the target at any step along the axis.</summary>
    /// <remarks>
    /// The steps are 0.5, 1, 1.5 and so on up to 6. The densities are compared after scaling both to one at the peak.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The target is higher at some step than at the peak.</exception>
    public static SplitT Fit(CompiledModel model, Peak peak, double degreesOfFreedom = 6)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(peak);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(degreesOfFreedom);
        var count = peak.Position.Count;
        var (point, gradient) = (new double[count], new double[count]);
        return new SplitT(peak, degreesOfFreedom, [.. peak.Axes.Select(axis => Width(axis, -1))],
            [.. peak.Axes.Select(axis => Width(axis, 1))]);

        double Width(IReadOnlyList<double> axis, int side)
        {
            var widest = 0.0;
            for (var step = 0.5; step <= 6; step += 0.5)
            {
                for (var i = 0; i < count; i++)
                {
                    point[i] = peak.Position[i] + (side * step * axis[i]);
                }

                var drop = peak.LogDensity - WeightedDraws.LogDensity(model, point, gradient);
                if (drop <= 0)
                {
                    throw new InvalidOperationException("The density is higher beside the peak than at it.");
                }

                // Solve (1 + (step / width)² / ν)^(−(ν + k) / 2) = exp(−drop) for the width.
                var ratio = Math.Exp(2 * drop / (degreesOfFreedom + count)) - 1;
                widest = Math.Max(widest, step / Math.Sqrt(degreesOfFreedom * ratio));
            }

            return widest;
        }
    }

    /// <summary>Draws one point and returns its log density under this distribution.</summary>
    public double Draw(IRandomSource random, Span<double> position)
    {
        ArgumentNullException.ThrowIfNull(random);
        for (var i = 0; i < position.Length; i++)
        {
            position[i] = _peak.Position[i];
        }

        // A t vector is a normal vector over the square root of one shared chi-squared value divided by ν.
        var shrink = Math.Sqrt(new ChiSquaredDistribution(_freedom).Sample(random) / _freedom);
        var (distance, logWidths) = (0.0, 0.0);
        for (var k = 0; k < position.Length; k++)
        {
            var t = NormalDistribution.Standard.Sample(random) / shrink;
            var width = t < 0 ? Below[k] : Above[k];
            distance += t * t;
            logWidths += Math.Log(width);
            for (var i = 0; i < position.Length; i++)
            {
                position[i] += t * width * _peak.Axes[k][i];
            }
        }

        // Each corner between the axes holds the same share of the draws, and has its own widths.
        return _logConstant - logWidths - ((_freedom + position.Length) / 2 * Math.Log(1 + (distance / _freedom)));
    }
}
