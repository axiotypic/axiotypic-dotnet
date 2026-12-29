// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

/// <summary>Scores predictions against their targets, with rows that count for more or less than others.</summary>
/// <remarks>The weights are finite and not negative, and at least one is above 0.</remarks>
public delegate double WeightedRegressionMetric(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions,
    ReadOnlySpan<double> weights);
