// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Modeling;

/// <summary>Nonnegative event counts and a separate record of which observations are missing.</summary>
/// <remarks>
/// The Poisson model sets the conditional variance equal to the expected count. To compare
/// counts collected over different durations, use <see cref="Offset"/> with log exposure.
/// Check the missing-value mask before interpreting a zero as an observed count of zero.
/// </remarks>
public sealed class PoissonResponse : Response
{
    private readonly Counts _observations;

    internal PoissonResponse(Counts counts) : base(Family.Poisson, counts.Values.Length, counts.Name) =>
        _observations = counts;

    /// <summary>Gets event counts in row order. Consult Missing before using an entry.</summary>
    public ReadOnlySpan<int> Counts => _observations.Values;
    /// <summary>Gets the missing-count mask in row order.</summary>
    public ReadOnlySpan<bool> Missing => _observations.Missing;

    /// <summary>Returns log(y!) for a row, or NaN for a missing count.</summary>
    public double LogFactorial(int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, Count);
        if (Missing[row])
        {
            return double.NaN;
        }

        var y = Counts[row];
        return y < 2 ? 0 : (y * (Math.Log(y) - 1)) - Saturated(y);
    }

    /// <summary>Returns the row log likelihood at the observed count, including the limit at zero.</summary>
    public double SaturatedLogLikelihood(int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, Count);
        return Missing[row] ? double.NaN : Saturated(Counts[row]);
    }

    // This is y log(y) - y - log(y!). Its large terms cancel, so use the small terms that Stirling's formula leaves.
    private static double Saturated(double y) =>
        y == 0 ? 0 : (-0.5 * Math.Log(2 * Math.PI * y)) - GammaFunctions.StirlingError(y);
}
