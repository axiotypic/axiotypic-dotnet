// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>Why a fit of class counts did not produce estimates.</summary>
public enum CategoryFitError
{
    /// <summary>The estimated buffers exceed the request or an array length limit.</summary>
    WorkspaceLimit,
    /// <summary>A predictor has a missing value, possibly in a profile with no trials.</summary>
    MissingData,
    /// <summary>No profile has any trials.</summary>
    NoTrials,
    /// <summary>The profiles with trials cannot tell all the design columns apart.</summary>
    RankDeficient,
    /// <summary>A class was never observed and the design contains a constant, so the log odds of that class have no limit.</summary>
    MissingClass,
    /// <summary>Some change of the coefficients never lowers the likelihood, so there is no finite maximum.</summary>
    Separated,
    /// <summary>The solver stopped without convergence. This is not evidence for or against a finite maximum.</summary>
    NotConverged,
    /// <summary>The estimates failed the check of the score equations.</summary>
    InvalidSolution,
}
