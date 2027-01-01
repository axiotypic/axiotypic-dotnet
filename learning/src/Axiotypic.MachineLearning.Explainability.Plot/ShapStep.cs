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
/// Every number uses the scale of the explanation. On the probability scale, a start of 0.40 and a
/// change of −0.05 mean a fall from 40% to 35%, a difference of five percentage points. A combined
/// step can hide offsetting changes. For example, members with values +0.05 and −0.05 give a
/// zero change and no bar, but both remain in <c>Members</c>.
/// The chart adds each member to the running total before rounding the labels. Adding the displayed
/// changes by hand can give a slightly different answer.
/// </remarks>
public sealed record ShapStep(string Name, double Start, double Change, double End, ImmutableArray<ShapContribution> Members);
