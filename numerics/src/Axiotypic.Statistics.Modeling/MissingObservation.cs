// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling;

/// <summary>A missing source value, identified before applying the training transformations.</summary>
/// <param name="Input">Source column name, before expanding factors or forming interactions.</param>
/// <param name="Row">Zero-based observation index. Several inputs can be missing in the same row.</param>
public readonly record struct MissingObservation(string Input, int Row);
