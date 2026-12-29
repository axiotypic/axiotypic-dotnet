// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Statistics.Bayesian.Sampling;

/// <summary>A private unconstrained position in attempt order and the reason for accepting or rejecting it.</summary>
public sealed record StartAttempt(ImmutableArray<double> Position, StartStatus Status);
