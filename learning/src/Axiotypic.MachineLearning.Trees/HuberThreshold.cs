// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Trees;

/// <summary>A threshold for the Huber loss, and how it was found.</summary>
/// <param name="Value">The threshold, in the units of the targets.</param>
/// <param name="UsesMeanDeviation">Whether more than half of the targets are equal, so that the threshold comes from
/// the mean distance to the median and not from the median distance.</param>
public readonly record struct HuberThreshold(double Value, bool UsesMeanDeviation);
