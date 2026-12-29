// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>The quantity tested against the effective tolerance.</summary>
/// <remarks>
/// A small change in a fitted log odds or log mean is the stopping criterion for fixed-effects count
/// fits. A mixed model checks how steep the objective still is in directions the constraints allow.
/// These quantities use different scales.
/// </remarks>
public enum FitStoppingCriterion
{
    /// <summary>Direct least squares, with no iteration test.</summary>
    Direct,
    /// <summary>Maximum absolute change in a linear predictor on a full scoring step.</summary>
    PredictorChange,
    /// <summary>Infinity norm of the projected gradient in scaled coordinates.</summary>
    ProjectedGradient,
}
