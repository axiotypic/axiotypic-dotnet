// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>A fitted mean and pointwise bounds for a mean or a future observation.</summary>
public readonly record struct FittedInterval(double Mean, double Lower, double Upper);
