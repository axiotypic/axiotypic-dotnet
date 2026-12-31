// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using Axiotypic.Numerics.Optimization;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Finds the highest point of a smooth function that can have several peaks.</summary>
/// <remarks>
/// <para>
/// It first walks along in steps, which are short enough that no peak inside a step is more than <see cref="Rise"/> above
/// the ends of the step. That rules out most of the line. Two peaks can still share a step with a dip between them, and
/// the slopes at the ends do not show it. So it splits each step that is left, until every part is one of these:
/// </para>
/// <list type="bullet">
/// <item><description>too low to hold a point above the highest peak so far</description></item>
/// <item><description>too steep at one end for the slope to reach zero</description></item>
/// <item><description>curved downward throughout, so that it holds at most one peak, which the slopes at its ends show</description></item>
/// </list>
/// <para>
/// If two peaks differ by less than rounding does, about 1e-13 in the logarithm of a likelihood, it can take either.
/// </para>
/// </remarks>
/// <param name="evaluate">Gives the function at a point, with bounds for the step that starts there.</param>
/// <param name="cancellationToken">Stops the search.</param>
internal sealed class PeakSearch(Func<double, PeakSearch.Point> evaluate, CancellationToken cancellationToken)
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

    private readonly List<Part> _steps = [];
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
        var (position, point) = (start, evaluate(start));
        _best = Math.Max(_best, point.Value);
        while (point.Value >= _best - Rise || !isFinished(position, _best))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var nextPosition = position + direction * point.Step;
            var next = evaluate(nextPosition);
            _best = Math.Max(_best, next.Value);
            if (Math.Max(point.Value, next.Value) >= _best - Rise)
            {
                // The length of the step gives the bound on the second derivative back.
                var lowest = 0.25 / (point.Step * point.Step);
                _steps.Add(direction > 0
                    ? new Part(position, point, nextPosition, next, lowest, point.ThirdDerivative)
                    : new Part(nextPosition, next, position, point, lowest, point.ThirdDerivative));
            }

            (position, point) = (nextPosition, next);
        }
    }

    /// <summary>Gets the highest peak that the walks passed.</summary>
    public double GetHighest()
    {
        // A closer search would only compare rounding errors.
        var tolerance = 1e-13 + 1e-15 * Math.Abs(_best);
        var (highest, position) = (double.NegativeInfinity, double.NaN);

        // Start with the steps that surely hold a peak, because a high peak rules out more of the others.
        var parts = new Stack<Part>(_steps.OrderBy(step => step.Turns));
        foreach (var step in _steps)
        {
            Offer(step.Lower, step.AtLower);
            Offer(step.Upper, step.AtUpper);
        }

        while (parts.TryPop(out var part))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var width = part.Upper - part.Lower;
            var rise = part.LargestFall * width * width / 8;
            var end = Math.Max(part.AtLower.Value, part.AtUpper.Value);
            if (end + rise <= highest + tolerance)
            {
                continue;
            }

            if (part.Turns)
            {
                // Check this before the slopes. If the peak is at an end, the slope at the other end can equal its bound.
                // Solving for a slope of zero leaves a little of it, so set it. The parts on both sides then do not turn.
                var peak = SolveFalling(ability => evaluate(ability).Slope, part.Lower, part.Upper);
                Split(part, peak, evaluate(peak) with { Slope = 0 });
            }
            else if (part.AtLower.Slope <= part.LargestFall * width && part.AtUpper.Slope >= -part.LargestFall * width
                && part.AtLower.SecondDerivative + part.AtUpper.SecondDerivative + part.ThirdDerivative * width >= 0)
            {
                // Without a turn, a peak needs a slope that can reach zero and a curve that can bend upward somewhere.
                if (rise > tolerance)
                {
                    var middle = part.Lower + width / 2;
                    Split(part, middle, evaluate(middle));
                }
                else if (end > highest + tolerance)
                {
                    (highest, position) = (end, part.AtLower.Value >= part.AtUpper.Value ? part.Lower : part.Upper);
                }
            }
        }

        return double.IsNaN(position) ? throw new UnreachableException("The walk passed no peak.") : position;

        void Split(Part part, double middle, Point point)
        {
            Offer(middle, point);
            parts.Push(part with { Upper = middle, AtUpper = point });
            parts.Push(part with { Lower = middle, AtLower = point });
        }

        // Only a point with no slope can be a peak.
        void Offer(double ability, Point point)
        {
            if (point.Slope == 0 && point.Value > highest)
            {
                (highest, position) = (point.Value, ability);
            }
        }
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

    /// <summary>The function at one point, with bounds for the step that starts there, in either direction.</summary>
    /// <param name="Value">The function.</param>
    /// <param name="Slope">Its first derivative.</param>
    /// <param name="SecondDerivative">Its second derivative.</param>
    /// <param name="Step">
    /// The length of the step. If the second derivative is never below −C on the step, this must be at most 1 / (2√C). A
    /// peak is at most half a step from the nearer end of its step, so it is at most C · step² / 8 above that end.
    /// </param>
    /// <param name="ThirdDerivative">The largest size that the third derivative can have on the step.</param>
    public readonly record struct Point(
        double Value, double Slope, double SecondDerivative, double Step, double ThirdDerivative);

    /// <summary>A step, or a part of one.</summary>
    /// <param name="Lower">Where the part starts.</param>
    /// <param name="AtLower">The function there.</param>
    /// <param name="Upper">Where the part ends.</param>
    /// <param name="AtUpper">The function there.</param>
    /// <param name="LargestFall">How far below zero the second derivative can be.</param>
    /// <param name="ThirdDerivative">The largest size that the third derivative can have.</param>
    private readonly record struct Part(
        double Lower, Point AtLower, double Upper, Point AtUpper, double LargestFall, double ThirdDerivative)
    {
        /// <summary>Gets whether the function rises at the start and falls at the end, so that a peak lies between.</summary>
        public bool Turns => AtLower.Slope > 0 && AtUpper.Slope < 0;
    }
}
