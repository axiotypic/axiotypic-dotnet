// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

/// <summary>Scores predictions against their targets, with rows that count for more or less than others.</summary>
/// <remarks>
/// The weights are finite and not negative, and at least one is above 0.
/// <para>
/// In classifier validation the targets are already 1 and 0, whatever the original labels are. Call a method such as
/// <c>Metrics.BrierScore</c> and not <c>Metrics.BrierScoreFromLabels</c>, which would encode the labels again. If the
/// original labels are 0 and 1 and 0 is the positive label, that swaps them and gives a wrong score without an error.
/// </para>
/// </remarks>
/// <param name="targets">Observed values, or 1 for the positive label and 0 for the negative label in classifier
/// validation.</param>
/// <param name="predictions">Predicted values or positive-label probabilities in the same order as the targets.</param>
/// <param name="weights">One finite, nonnegative weight per row, with at least one positive weight.</param>
/// <returns>The score for these rows, or NaN if the measure is undefined.</returns>
/// <example>
/// An F# delegate takes the weights as a third span. Weight 2 counts the last error twice in the mean.
/// The weighted mean absolute error is (1 × 1 + 1 × 0 + 2 × 5) / (1 + 1 + 2) = 2.75.
/// <code language="fsharp">
/// open System
/// open Axiotypic.MachineLearning
///
/// let mae = WeightedRegressionMetric(fun y p w -&gt; Metrics.MeanAbsoluteError(y, p, w))
/// let observed = [| 2.; 4.; 8. |]
/// let predicted = [| 3.; 4.; 3. |]
/// let weights = [| 1.; 1.; 2. |]
/// let error = mae.Invoke(ReadOnlySpan observed, ReadOnlySpan predicted, ReadOnlySpan weights)
/// </code>
/// </example>
public delegate double WeightedRegressionMetric(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions,
    ReadOnlySpan<double> weights);
