// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>A fitted mean and pointwise bounds for a mean or a future observation.</summary>
/// <param name="Mean">The predicted mean response, including any offset.</param>
/// <param name="Lower">The lower limit for this row.</param>
/// <param name="Upper">The upper limit for this row.</param>
public readonly record struct FittedInterval(double Mean, double Lower, double Upper);
