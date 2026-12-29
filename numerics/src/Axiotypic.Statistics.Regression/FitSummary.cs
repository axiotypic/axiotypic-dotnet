// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>What every fit keeps about its specification without the training rows.</summary>
/// <param name="Schema">The encoding of the population columns.</param>
/// <param name="Link">The link, which also identifies the response family.</param>
/// <param name="IsLogExposure">Whether the training offset came from exposures, or null if there was no offset.</param>
/// <param name="Observations">The number of training rows.</param>
/// <param name="Iterations">The number of reweighting iterations, zero for direct solvers.</param>
internal sealed record FitSummary(DesignSchema Schema, Link Link, bool? IsLogExposure, int Observations, int Iterations)
{
    /// <summary>Creates the named error for a member that needs the training rows of a loaded fit.</summary>
    public static InvalidOperationException TrainingDataRequired(
        string advice = "Fit the model again for this member or test.") => new(
        $"TrainingDataRequired. This fit was loaded from a file, which holds no training rows. {advice}");
}
