// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Statistics.Bayesian.Sampling;

/// <summary>Adaptation and diagnostics for discarded transitions only. The final metric is in coordinate order.</summary>
public sealed record WarmupRecord(double InitialStepSize, double StepSize, ImmutableArray<double> InverseMass,
    int MassUpdates, double MeanAcceptance, int Divergences, int MaximumDepthHits, long LeapfrogSteps);
