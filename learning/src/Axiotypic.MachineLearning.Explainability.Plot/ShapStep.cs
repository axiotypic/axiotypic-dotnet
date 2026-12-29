// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.MachineLearning.Explainability.Plot;

/// <summary>One change in a waterfall, with its running totals before and after the change.</summary>
/// <param name="Name">The input name or a label giving the number of inputs combined in the final step.</param>
/// <param name="Start">The reference mean for the first step, then the end of the preceding step.</param>
/// <param name="Change">Sum of the members' signed contributions. Opposite changes can cancel.</param>
/// <param name="End">The running total after including every member of this step.</param>
/// <param name="Members">Individual contributions in display order, including those combined by a step limit.</param>
/// <remarks>
/// On the probability scale, a start of 40 and a change of -5 mean a fall from 40% to 35%, a difference
/// of five percentage points. The chart computes the running totals before rounding the labels.
/// </remarks>
public sealed record ShapStep(string Name, double Start, double Change, double End, ImmutableArray<ShapContribution> Members);
