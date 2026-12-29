// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>The quantity tested against the effective tolerance.</summary>
public enum FitStoppingCriterion
{
    /// <summary>Direct least squares, with no iteration test.</summary>
    Direct,
    /// <summary>Maximum absolute change in a linear predictor on a full scoring step.</summary>
    PredictorChange,
    /// <summary>Infinity norm of the projected gradient in scaled coordinates.</summary>
    ProjectedGradient,
}
