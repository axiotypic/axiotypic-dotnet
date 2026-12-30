// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>The solution of a <see cref="GeneralizedLeastSquares"/> problem.</summary>
/// <param name="Iterations">The number of steps.</param>
/// <param name="Coefficients">The coefficients of the original columns.</param>
/// <param name="Response">The response of each row, less any offset.</param>
/// <param name="Residuals">What the fitted means leave of it.</param>
/// <param name="White">The whitened residuals, in one column.</param>
internal sealed record GlsSolution(int Iterations, double[] Coefficients, WidePair[] Response, WidePair[] Residuals,
    PairColumns White);
