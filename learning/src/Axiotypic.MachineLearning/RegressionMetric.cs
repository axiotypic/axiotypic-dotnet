// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

/// <summary>Scores predictions against their corresponding targets.</summary>
public delegate double RegressionMetric(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions);
