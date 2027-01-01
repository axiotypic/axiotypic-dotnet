// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Explainability.Plot;

/// <summary>One input's contribution to a <see cref="ShapStep"/>, before any changes are combined.</summary>
/// <param name="Input">Zero-based index in the original explanation, even when the chart reorders the inputs.</param>
/// <param name="Name">Original name of the input, which can represent a group of columns.</param>
/// <param name="Value">Signed change on the scale of the explanation. Positive values raise the running
/// total and negative values lower it. A value of 0.05 on the probability scale is a change of five
/// percentage points.</param>
/// <remarks>The value equals <c>result.GetValues(row)[member.Input]</c> in the source result.
/// For a group of columns, the member describes the whole group. The explanation has no separate
/// values for its columns.</remarks>
public sealed record ShapContribution(int Input, string Name, double Value);
