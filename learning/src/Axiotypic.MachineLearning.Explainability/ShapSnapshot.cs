// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Explainability;

/// <summary>Work completed and planned for one explanation across all query rows.</summary>
/// <param name="CompletedBatches">Prediction calls that passed cancellation and score checks.</param>
/// <param name="TotalBatches">Planned prediction calls, including the reference and queries, or null before validation.</param>
/// <param name="CompletedPairs">Pairs evaluated in both directions, counting each query separately.</param>
/// <param name="TotalPairs">Pairs per query times the number of queries, zero for an exact calculation,
/// or null before validation.</param>
public readonly record struct ShapSnapshot(long CompletedBatches, long? TotalBatches, long CompletedPairs, long? TotalPairs);
