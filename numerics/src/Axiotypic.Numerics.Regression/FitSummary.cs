// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;

namespace Axiotypic.Numerics.Regression;

/// <summary>What every fit keeps about its specification and its outcome, without the training rows.</summary>
/// <param name="Schema">The encoding of the population columns.</param>
/// <param name="Link">The link, which also identifies the response family.</param>
/// <param name="IsLogExposure">Whether the training offset came from exposures, or null if there was no offset.</param>
/// <param name="Observations">The number of training rows.</param>
/// <param name="Status">The outcome of the fit.</param>
/// <param name="Iterations">The number of reweighting iterations, zero for direct solvers.</param>
internal sealed record FitSummary(DesignSchema Schema, Link Link, bool? IsLogExposure, int Observations, FitStatus Status,
    int Iterations);
