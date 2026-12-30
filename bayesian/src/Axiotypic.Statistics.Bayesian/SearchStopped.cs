// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>No search ended at a point that is clearly the best fit.</summary>
/// <remarks>
/// Perhaps the log likelihood has no highest value. This happens, for example, when a line passes through every point and the
/// standard deviation goes to zero. Otherwise, supply starting points nearer to plausible values, or convert the data to
/// units that give values between about 0.1 and 10.
/// </remarks>
public sealed record SearchStopped;
