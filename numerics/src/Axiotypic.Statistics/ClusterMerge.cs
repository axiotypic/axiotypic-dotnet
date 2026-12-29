// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>One row of a linkage matrix. The two child identifiers are in ascending order.</summary>
/// <param name="Left">The first child.</param>
/// <param name="Right">The second child.</param>
/// <param name="Distance">The height at which the children merge.</param>
/// <param name="Count">The number of observations in the joined cluster.</param>
public readonly record struct ClusterMerge(int Left, int Right, double Distance, int Count);
