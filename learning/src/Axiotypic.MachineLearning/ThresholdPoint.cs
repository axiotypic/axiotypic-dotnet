// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

/// <summary>The objective for one cutoff on the pooled held-out rows.</summary>
/// <param name="Threshold">Predict the positive label above this probability.</param>
/// <param name="TieIsPositive">Whether to include probabilities equal to the threshold.</param>
/// <param name="Score">The value of the objective, or NaN if it is undefined.</param>
public readonly record struct ThresholdPoint(double Threshold, bool TieIsPositive, double Score);
