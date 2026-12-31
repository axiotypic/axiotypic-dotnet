// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>All the values between two limits, on the scale of the doses or of the transformed doses.</summary>
/// <param name="Lower">The lower limit. It can be negative infinity.</param>
/// <param name="Upper">The upper limit. It can be infinity.</param>
public readonly record struct DoseRange(double Lower, double Upper);
