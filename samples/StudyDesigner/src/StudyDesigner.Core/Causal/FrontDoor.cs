// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace StudyDesigner.Core.Causal;

/// <summary>
/// An analysis that follows the effect through the variables that carry it. It can answer a question even if something that nobody
/// measured affects both the cause and the outcome.
/// </summary>
/// <param name="Carriers">The variables that together carry the whole effect, in the order of the graph.</param>
/// <param name="Others">The other variables that the regression of the outcome needs.</param>
/// <param name="Finds">What the analysis finds in a very large study. It is not a number if no data can have the effects.</param>
public sealed record FrontDoor(ImmutableArray<int> Carriers, ImmutableArray<int> Others, double Finds);
