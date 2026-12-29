// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>How systematic resampling chose the draws, from the weights without smoothing.</summary>
/// <param name="Seed">Seed used for selection and any subsequent moves.</param>
/// <param name="Particles">Total number of equally weighted particles across all chains.</param>
/// <param name="DistinctAncestors">Number of different weighted proposal rows selected.</param>
public sealed record ResamplingDiagnostics(ulong Seed, int Particles, int DistinctAncestors);
