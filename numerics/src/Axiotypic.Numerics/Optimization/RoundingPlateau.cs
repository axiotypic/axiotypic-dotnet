// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Optimization;

/// <summary>Stops a search whose steps change the loss and the gradient only by rounding error.</summary>
/// <remarks>
/// Where the loss cannot resolve a step, the line search trusts the gradient. If the tolerance is below the rounding
/// error of the gradient, each step can still look like an improvement, and the search would use its whole budget.
/// </remarks>
internal struct RoundingPlateau(double value, double norm)
{
    // A search that converges can go this long without a new minimum of the gradient norm, while rounding hides the
    // decrease in the loss. Its steps still move the point, so they must also be small before the search stops.
    private const int Limit = 100;

    // The largest relative change in a parameter that does not count as movement, about 1.5e-8.
    private static readonly double s_movement = Math.ScaleB(1, -26);

    private double _lowestValue = value;
    private double _lowestNorm = norm;
    private int _start = 1;

    /// <summary>Records an accepted step and the number of evaluations so far.</summary>
    /// <returns><see cref="SolverStatus.Stagnation"/> to stop, or null to continue.</returns>
    public SolverStatus? Advance(ReadOnlySpan<double> previous, ReadOnlySpan<double> point, double value, double norm,
        int evaluations)
    {
        if (value < _lowestValue || norm < _lowestNorm || Moved(previous, point))
        {
            _lowestValue = Math.Min(value, _lowestValue);
            _lowestNorm = Math.Min(norm, _lowestNorm);
            _start = evaluations;
            return null;
        }

        return evaluations - _start >= Limit ? SolverStatus.Stagnation : null;
    }

    // Compare each parameter with its own size, because one large parameter must not hide the movement of the others.
    private static bool Moved(ReadOnlySpan<double> previous, ReadOnlySpan<double> point)
    {
        for (var i = 0; i < point.Length; i++)
        {
            if (Math.Abs(point[i] - previous[i]) > s_movement * Math.Abs(point[i]))
            {
                return true;
            }
        }

        return false;
    }
}
