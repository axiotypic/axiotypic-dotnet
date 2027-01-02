// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

/// <summary>Scores predictions against their corresponding targets.</summary>
/// <remarks>
/// In classifier validation the targets are already 1 and 0, whatever the original labels are. Call a method such as
/// <c>Metrics.BrierScore</c> and not <c>Metrics.BrierScoreFromLabels</c>, which would encode the labels again. If the
/// original labels are 0 and 1 and 0 is the positive label, that swaps them and gives a wrong score without an error.
/// </remarks>
/// <param name="targets">Observed values, or 1 for the positive label and 0 for the negative label in classifier
/// validation.</param>
/// <param name="predictions">Predicted values or positive-label probabilities in the same order as the targets.</param>
/// <returns>The score for these rows, or NaN if the measure is undefined.</returns>
/// <example>
/// In F#, wrap a two-argument function in the delegate to select the unweighted overload. Use the spans inside
/// the call. Here the absolute errors are 1, 0 and 5, so the mean absolute error is 2.
/// <code language="fsharp">
/// open System
/// open Axiotypic.MachineLearning
///
/// let mae = RegressionMetric(fun y p -&gt; Metrics.MeanAbsoluteError(y, p))
/// let observed = [| 2.; 4.; 8. |]
/// let predicted = [| 3.; 4.; 3. |]
/// let error = mae.Invoke(ReadOnlySpan observed, ReadOnlySpan predicted) // 2
/// </code>
/// </example>
public delegate double RegressionMetric(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions);
