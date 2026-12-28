// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The scale of one element of a new parameter during the moves.</summary>
/// <param name="Parameter">The name of the new parameter.</param>
/// <param name="Element">The position in the parameter, counted from zero.</param>
/// <param name="Value">
/// The standard deviation for one fitted row, on the unconstrained scale: the logarithm of a positive value, or the log odds of a
/// value between 0 and 1. The step size is a multiple of it.
/// </param>
public sealed record MoveScale(string Parameter, int Element, double Value);
