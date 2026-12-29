// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.MachineLearning.Explainability.Plot;

/// <summary>One waterfall step in the displayed units.</summary>
/// <param name="Name">Input name or a label that states how many inputs were combined.</param>
/// <param name="Start">Level before this change.</param>
/// <param name="Change">Signed sum of the members' changes.</param>
/// <param name="End">Level after this change.</param>
/// <param name="Members">All the changes in this step, including each member of a grouped remainder.</param>
public sealed record ShapStep(string Name, double Start, double Change, double End, ImmutableArray<ShapContribution> Members);
