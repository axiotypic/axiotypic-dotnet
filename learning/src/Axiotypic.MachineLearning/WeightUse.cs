// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

/// <summary>Where validation, plan selection and refitting use row weights.</summary>
public enum WeightUse
{
    /// <summary>Both the fits and the scores use the weights.</summary>
    FitAndScore,

    /// <summary>Only the fits use the weights. In a score, every held-out row counts once.</summary>
    FitOnly,

    /// <summary>Only the scores use the weights. In a fit, every training row counts once, so any plan can be
    /// used.</summary>
    ScoreOnly,
}
