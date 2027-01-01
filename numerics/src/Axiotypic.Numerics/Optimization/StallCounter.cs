// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Optimization;

/// <summary>Counts the steps hidden by rounding since a search last made progress.</summary>
/// <remarks>
/// If the rounding error of the gradient is above the tolerance, a search that judges such steps by their slopes could
/// otherwise go on until it reaches its iteration limit.
/// </remarks>
internal struct StallCounter(double norm)
{
    // A search that goes on to converge can also need many such steps. In tests, fits to strongly correlated
    // predictors needed fewer than 16.
    private const int Limit = 100;

    private double _smallest = norm;
    private int _steps;
    private bool _rose;

    /// <summary>Adds an accepted step.</summary>
    /// <param name="norm">The gradient norm after the step.</param>
    /// <param name="hidden">
    /// Whether rounding can hide the change in the loss. Any other step neither counts nor resets the count.
    /// </param>
    /// <param name="change">The change in the computed loss.</param>
    /// <returns>Whether the search should stop.</returns>
    public bool Add(double norm, bool hidden, double change)
    {
        if (norm < _smallest)
        {
            _smallest = norm;
            _steps = 0;
            _rose = false;
        }
        else if (hidden)
        {
            // A search can lower the loss without a smaller gradient, for example as one parameter after another
            // reaches its bound. If the loss has no error but its last rounding, such steps never raise it. Noise does,
            // and then a lower loss is no longer a sign of progress.
            _rose |= change > 0;
            _steps = change < 0 && !_rose ? 0 : _steps + 1;
        }

        return _steps == Limit;
    }
}
