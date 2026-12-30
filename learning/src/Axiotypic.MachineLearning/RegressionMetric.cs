// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

/// <summary>Scores predictions against their corresponding targets.</summary>
/// <param name="targets">Observed values, or 1 for the positive label and 0 for the negative label in classifier
/// validation.</param>
/// <param name="predictions">Predicted values or positive-label probabilities in the same order as the targets.</param>
/// <returns>The score for these rows, or NaN if the measure is undefined.</returns>
public delegate double RegressionMetric(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions);
