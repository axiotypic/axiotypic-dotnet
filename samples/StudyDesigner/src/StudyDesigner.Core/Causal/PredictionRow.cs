// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core.Causal;

/// <summary>Something that the data should show if the graph is right.</summary>
/// <param name="Pair">The two variables that have no link.</param>
/// <param name="Among">The people for whom that holds.</param>
public sealed record PredictionRow(string Pair, string Among);
