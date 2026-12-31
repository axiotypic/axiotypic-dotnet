// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core.Causal;

/// <summary>A graph from a file.</summary>
/// <param name="Inputs">The graph with its question.</param>
/// <param name="Note">What the file did not say, or null.</param>
public sealed record OpenedGraph(CausalInputs Inputs, string? Note);
