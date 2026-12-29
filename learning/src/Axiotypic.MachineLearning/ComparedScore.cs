// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

/// <summary>Which score of each plan is compared with those of the others.</summary>
public enum ComparedScore
{
    /// <summary>The score computed once across all held-out predictions.</summary>
    Pooled,

    /// <summary>The unweighted mean of the fold scores.</summary>
    MeanOfFolds,
}
