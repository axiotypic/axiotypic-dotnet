// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class ResampledPosterior
{
    internal ResampledPosterior(SavedDraws saved, UpdateDiagnostics update, ResamplingDiagnostics resampling,
        MoveDiagnostics? moves, int[] ancestors) : base(saved)
    {
        UpdateDiagnostics = update;
        ResamplingDiagnostics = resampling;
        MoveDiagnostics = moves;
        Ancestors = Array.AsReadOnly(ancestors);
    }
}
