// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core;

/// <summary>How the finished study decides that there is a gain.</summary>
public enum AnalysisKind
{
    /// <summary>A t test, with a significance level.</summary>
    PValue,

    /// <summary>A Bayesian model, with a posterior probability that is high enough.</summary>
    PosteriorProbability,
}
