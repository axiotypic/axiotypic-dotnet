// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core.Causal;

/// <summary>One important number.</summary>
/// <param name="Label">What the number is.</param>
/// <param name="Value">The number.</param>
/// <param name="Caption">When it holds.</param>
/// <param name="Kind">The arrows of the graph that have the same color, or null for no color.</param>
public sealed record CausalTile(string Label, string Value, string Caption, ArrowKind? Kind = null);
