// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

/// <summary>Scores predictions against their targets, with rows that count for more or less than others.</summary>
/// <remarks>The weights are finite and not negative, and at least one is above 0.</remarks>
/// <param name="targets">Observed values, or 1 for the positive label and 0 for the negative label in classifier
/// validation.</param>
/// <param name="predictions">Predicted values or positive-label probabilities in the same order as the targets.</param>
/// <param name="weights">One finite, nonnegative weight per row, with at least one positive weight.</param>
/// <returns>The score for these rows, or NaN if the measure is undefined.</returns>
public delegate double WeightedRegressionMetric(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions,
    ReadOnlySpan<double> weights);
