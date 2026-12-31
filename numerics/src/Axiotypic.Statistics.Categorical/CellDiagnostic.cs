// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>Diagnostics at one original cell position. Unavailable numerical values are NaN.</summary>
/// <param name="Cell">Position in the full table.</param>
/// <param name="Pearson">Pearson residual.</param>
/// <param name="Deviance">Signed deviance residual.</param>
/// <param name="Leverage">Diagonal of the Poisson hat matrix, including fixed margins.</param>
/// <param name="AdjustedResidual">Pearson residual divided by the root of one minus the leverage.</param>
/// <param name="StandardError">Standard error of the fitted count under the sampling plan.</param>
/// <param name="CookDistance">One-step Poisson Cook distance, divided by the full rank.</param>
/// <param name="Ineligibility">Reason ordinary influence is unavailable, or null.</param>
public readonly record struct CellDiagnostic(int Cell, double Pearson, double Deviance, double Leverage,
    double AdjustedResidual, double StandardError, double CookDistance, string? Ineligibility);
