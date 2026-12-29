// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

/// <summary>One point of a ROC curve.</summary>
/// <param name="Threshold">The point selects the rows with this score or a higher one.</param>
/// <param name="FalsePositiveRate">The share of all negative rows that the point selects.</param>
/// <param name="TruePositiveRate">The share of all positive rows that the point selects. This is also called
/// recall.</param>
public readonly record struct RocPoint(double Threshold, double FalsePositiveRate, double TruePositiveRate);
