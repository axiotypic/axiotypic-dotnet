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
    // A search that converges can go many steps without a new minimum of the gradient norm, while rounding hides the
    // decrease in the loss. Fits of up to 50 correlated predictors, Rosenbrock functions and quadratics with a condition
    // number of 10,000 took up to 53 steps, with little more than one evaluation in each. Steps that follow only rounding
    // error take several.
    private const int Limit = 100;

    private double _lowestValue = value;
    private double _lowestNorm = norm;
    private int _start = 1;

    /// <summary>Records an accepted step and the number of evaluations so far.</summary>
    /// <returns><see cref="SolverStatus.Stagnation"/> to stop, or null to continue.</returns>
    public SolverStatus? Advance(double value, double norm, int evaluations)
    {
        if (value < _lowestValue || norm < _lowestNorm)
        {
            _lowestValue = Math.Min(value, _lowestValue);
            _lowestNorm = Math.Min(norm, _lowestNorm);
            _start = evaluations;
            return null;
        }

        return evaluations - _start >= Limit ? SolverStatus.Stagnation : null;
    }
}
