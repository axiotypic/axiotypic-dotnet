// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>How to correct squared residuals in errors that allow for unequal variance.</summary>
/// <remarks>
/// <para>
/// A fit pulls itself toward each row, so residuals can understate the variability of the errors. The pull is the
/// leverage h of the row, from 0 to 1. The corrections differ in how they allow for it. With many rows and no large
/// leverage they usually give similar results.
/// </para>
/// <para>See section 3.1 of <see href="https://doi.org/10.18637/jss.v011.i10">Zeileis (2004)</see> for the names and
/// formulas.</para>
/// </remarks>
public enum LeverageCorrection
{
    /// <summary>No correction. The errors are usually too small, most of all with few rows.</summary>
    HC0,
    /// <summary>Multiplies every square by n / (n - p), for n rows and p coefficients.</summary>
    HC1,
    /// <summary>Divides each square by 1 − h, removing its bias for equal-variance Gaussian errors.</summary>
    HC2,
    /// <summary>Divides each residual by 1 − h before squaring.</summary>
    /// <remarks>In least squares the adjusted residual is the error of predicting a row after leaving it out.</remarks>
    HC3,
}
