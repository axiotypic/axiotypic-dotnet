// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Explainability;

/// <summary>Work completed and planned for one explanation across all query rows.</summary>
/// <param name="CompletedBatches">Prediction calls that passed cancellation and score checks.
/// A batch counts once even when it contains only one row. In <c>PosteriorShap</c> a batch scores its rows
/// with a whole group of draws and still counts once.</param>
/// <param name="TotalBatches">Planned prediction calls for the reference, queries and any mixed rows,
/// or null until validation succeeds.</param>
/// <param name="CompletedPairs">Orders evaluated in both directions, counting each query separately.
/// With one input the query prediction and reference mean resolve every pair for that query at once.</param>
/// <param name="TotalPairs">Pairs per query times the number of queries, zero for an exact calculation,
/// or null until validation succeeds.</param>
/// <remarks>
/// For two queries with 128 pairs each, <see cref="ShapResult.PairCount"/> is 128 and the planned total is 256.
/// Batches and pairs count different work. A reference batch can finish before the first pair does.
/// Use <see cref="ShapProgress.Read"/> for a new snapshot. A previous snapshot never changes.
/// </remarks>
public readonly record struct ShapSnapshot(long CompletedBatches, long? TotalBatches, long CompletedPairs, long? TotalPairs);
