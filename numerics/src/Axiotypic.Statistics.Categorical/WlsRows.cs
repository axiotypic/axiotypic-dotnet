// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>The rows of a weighted least-squares fit.</summary>
/// <param name="Response">One value for each row, with any offset.</param>
/// <param name="Offset">One offset for each row, zero if there is none.</param>
/// <param name="Weights">One positive weight for each row, the reciprocal of the variance of its response.</param>
/// <param name="Reference">The source of the response and the weights.</param>
/// <param name="Dimension">The number of directions in which the response can vary.</param>
internal sealed record WlsRows(double[] Response, double[] Offset, double[] Weights, WlsReference Reference, int Dimension);
