// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using Axiotypic.Numerics.Optimization;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Finds the highest point of a smooth function that can have several peaks.</summary>
/// <remarks>
/// It walks along in steps and notes each step where the slope turns from rising to falling. It then finds the peak
/// inside each noted step that could hold the highest point. If two peaks share a step, their heights are almost the same
/// and it can take either.
/// </remarks>
/// <param name="evaluate">
/// Gives the function, its slope and the length of the next step. If the second derivative is never below −C on that step,
/// the length must be at most 1 / (2√C). A peak is at most half a step from the nearer end of its step, so it is at most
/// 1/32 above that end.
/// </param>
/// <param name="cancellationToken">Stops the walk.</param>
internal sealed class PeakSearch(
    Func<double, (double Value, double Slope, double Step)> evaluate, CancellationToken cancellationToken)
{
    /// <summary>How far a peak can be above the higher end of its step.</summary>
    public const double Rise = 1.0 / 32;

    private static readonly ScalarSolverOptions s_options = new()
    {
        AbsoluteTolerance = 1e-12,
        RelativeTolerance = 1e-15,
        MaxIterations = 1_000,
        MaxEvaluations = 2_000,
    };

    private readonly List<(double Lower, double Upper, double Value)> _turns = [];
    private double _best = double.NegativeInfinity;

    /// <summary>Walks away from a point until the caller says that nothing higher lies ahead.</summary>
    /// <param name="start">Where to start.</param>
    /// <param name="direction">1 to walk up, or −1 to walk down.</param>
    /// <param name="isFinished">
    /// Decides, from the ability and the highest value so far, whether to stop. The walk only asks where the function is too
    /// low for a peak to be near.
    /// </param>
    public void Walk(double start, int direction, Func<double, double, bool> isFinished)
    {
        var (position, value, slope, step) = Evaluate(start);
        while (value >= _best - Rise || !isFinished(position, _best))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (nextPosition, nextValue, nextSlope, nextStep) = Evaluate(position + direction * step);
            if (direction > 0 ? slope > 0 && nextSlope <= 0 : nextSlope > 0 && slope <= 0)
            {
                _turns.Add((Math.Min(position, nextPosition), Math.Max(position, nextPosition), Math.Max(value, nextValue)));
            }

            (position, value, slope, step) = (nextPosition, nextValue, nextSlope, nextStep);
        }
    }

    /// <summary>Gets the highest peak that the walks passed.</summary>
    public double GetHighest()
    {
        var (highest, position) = (double.NegativeInfinity, double.NaN);
        foreach (var (lower, upper, end) in _turns)
        {
            if (end < _best - Rise)
            {
                continue;
            }

            var peak = SolveFalling(ability => evaluate(ability).Slope, lower, upper);
            var value = evaluate(peak).Value;
            if (value > highest)
            {
                (highest, position) = (value, peak);
            }
        }

        return double.IsNaN(position) ? throw new UnreachableException("The walk passed no peak.") : position;
    }

    /// <summary>Finds where a function crosses zero from above, or the end nearest to that place.</summary>
    public static double SolveFalling(Func<double, double> function, double lower, double upper)
    {
        // Rounding can put the crossing just outside its range.
        if (!(lower < upper) || function(lower) <= 0)
        {
            return lower;
        }

        if (function(upper) >= 0)
        {
            return upper;
        }

        var result = RootFinding.Brent(function, lower, upper, s_options);
        return result.Converged ? result.X
            : throw new UnreachableException($"The search for a score stopped early: {result.Status}.");
    }

    private (double Position, double Value, double Slope, double Step) Evaluate(double position)
    {
        var (value, slope, step) = evaluate(position);
        _best = Math.Max(_best, value);
        return (position, value, slope, step);
    }
}
