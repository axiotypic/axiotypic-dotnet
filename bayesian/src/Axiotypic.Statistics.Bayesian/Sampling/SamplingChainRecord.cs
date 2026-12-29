// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Statistics.Bayesian.Sampling;

/// <summary>One logical chain's initialization attempts and any completed warm-up, with no draws.</summary>
public sealed record SamplingChainRecord(ImmutableArray<StartAttempt> Attempts, WarmupRecord? Warmup);
