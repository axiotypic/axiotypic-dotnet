// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Optimization;

/// <summary>Counts the steps hidden by rounding since the gradient last reached a new smallest norm.</summary>
/// <remarks>
/// If the rounding error of the gradient is above the tolerance, a search that judges such steps by their slopes could
/// otherwise go on until it reaches its iteration limit.
/// </remarks>
internal struct StallCounter(double norm)
{
    // A search that goes on to converge can also need many such steps. In tests, fits to strongly correlated
    // predictors needed up to 23.
    private const int Limit = 100;

    private double _smallest = norm;
    private int _steps;

    /// <summary>Adds an accepted step.</summary>
    /// <param name="norm">The gradient norm after the step.</param>
    /// <param name="hidden">
    /// Whether rounding can hide the change in the loss. Any other step neither counts nor resets the count.
    /// </param>
    /// <returns>Whether the search should stop.</returns>
    public bool Add(double norm, bool hidden)
    {
        if (norm < _smallest)
        {
            _smallest = norm;
            _steps = 0;
        }
        else if (hidden)
        {
            _steps++;
        }

        return _steps == Limit;
    }
}
