// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The best-fit estimate of one number.</summary>
/// <param name="Name">
/// The name of the parameter. An element of a vector also has its name or position in brackets, as in a summary of draws.
/// </param>
/// <param name="Value">
/// The estimate, on the scale of the prior. It is infinite if the log likelihood keeps rising as the parameter grows without
/// limit.
/// </param>
/// <param name="StandardError">
/// The standard error, or null if the estimate is at the edge of the range. It comes from the curvature of the log likelihood
/// at the estimates, so it is an approximation that improves with more data.
/// </param>
/// <param name="Position">Where the estimate lies in the range of the parameter.</param>
public sealed record BestFitEstimate(string Name, double Value, double? StandardError, RangePosition Position);
