// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Statistics;

/// <summary>Work completed across all workers of one seeded resampling calculation.</summary>
/// <param name="CompletedReplicates">Replicates that returned a value, including nonfinite values.
/// The original statistic and any delete-one estimates do not count.</param>
/// <param name="TotalReplicates">The number of draws or exact assignments, or null before validation.</param>
/// <param name="IntervalStarted">Whether the bootstrap has begun calculating the interval after the replicates.
/// This includes any delete-one estimates and stays true when the call ends.</param>
public readonly record struct ResamplingSnapshot(int CompletedReplicates, int? TotalReplicates, bool IntervalStarted);
