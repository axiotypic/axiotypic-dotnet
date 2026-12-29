// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>How systematic resampling chose the draws, from the weights without smoothing.</summary>
/// <remarks>
/// Resampling can select a heavily weighted row several times. For example, if 1,000
/// particles come from 80 distinct proposal rows, the copies have only 80 different
/// sources. This count describes diversity at selection, before any moves.
/// </remarks>
/// <param name="Seed">Seed used for selection and any subsequent moves.</param>
/// <param name="Particles">Total number of equally weighted particles across all chains.</param>
/// <param name="DistinctAncestors">Number of different weighted proposal rows selected.</param>
public sealed record ResamplingDiagnostics(ulong Seed, int Particles, int DistinctAncestors);
