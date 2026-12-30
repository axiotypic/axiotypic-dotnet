// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Trees;

/// <summary>A cutoff suggested by <see cref="RegressionLoss.GetHuberThreshold"/> and the rule used to calculate it.</summary>
/// <param name="Value">The absolute error where the loss becomes linear, in target units.
/// Pass this value to <see cref="RegressionLoss.Huber"/>.</param>
/// <param name="UsesMeanDeviation">True if the median absolute distance from the median was zero
/// and the calculation used the mean absolute distance from that same median.</param>
public readonly record struct HuberThreshold(double Value, bool UsesMeanDeviation);
