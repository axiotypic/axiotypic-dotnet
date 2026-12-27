// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Integration;

/// <summary>An adaptive integral and its diagnostics.</summary>
/// <param name="Value">The last complete estimate, or NaN if there is none or a value was not finite.</param>
/// <param name="EstimatedAbsoluteError">Estimated absolute error, not a guaranteed bound. NaN if the value is NaN.</param>
/// <param name="Evaluations">Actual number of integrand calls.</param>
/// <param name="Subintervals">Number of subintervals in the reported estimate.</param>
/// <param name="Status">Reason for termination.</param>
public readonly record struct IntegrationResult(
    double Value, double EstimatedAbsoluteError, int Evaluations, int Subintervals, IntegrationStatus Status)
{
    /// <summary>Whether the solver accepted the estimate.</summary>
    /// <remarks>
    /// This can be false even within tolerance if a work limit prevents a required first split.
    /// </remarks>
    public bool Converged => Status == IntegrationStatus.Converged;
}
