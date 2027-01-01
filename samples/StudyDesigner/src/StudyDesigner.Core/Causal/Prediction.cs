// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace StudyDesigner.Core.Causal;

/// <summary>Two variables that have no link if the graph is right, among people who are alike in some others.</summary>
/// <param name="First">One of the two.</param>
/// <param name="Second">The other one.</param>
/// <param name="Alike">The variables in which the people are alike.</param>
public sealed record Prediction(int First, int Second, ImmutableArray<int> Alike);
