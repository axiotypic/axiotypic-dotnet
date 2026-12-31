// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>The quantity used to order logistic regression subsets.</summary>
public enum SubsetCriterion
{
    /// <summary>Akaike information criterion of a refit. Smaller is better.</summary>
    Aic,
    /// <summary>Rao's statistic against the common forced model. Larger is better at a given size.</summary>
    Score,
    /// <summary>Mallows's criterion for the fixed working response. Smaller is better.</summary>
    Cp,
}
