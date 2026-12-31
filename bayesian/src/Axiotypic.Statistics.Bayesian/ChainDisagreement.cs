// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The kind of disagreement between the chains of a fit, from <see cref="Model.CompareChains"/>.</summary>
public enum ChainDisagreement
{
    /// <summary>The largest R-hat is at most <see cref="ChainComparison.MaxRHat"/>, so there is no disagreement to explain.</summary>
    None,
    /// <summary>The chains could not be compared, or they disagree and the measures conflict or do not show why.</summary>
    Unknown,
    /// <summary>The chains fit every observed row equally well, but the draws of some do not overlap with the draws of others.</summary>
    RowsAgree,
    /// <summary>At least one chain stayed in a region that is far less probable than the region of another chain.</summary>
    Stuck,
    /// <summary>The chains stayed apart, and their regions explain the observed rows differently.</summary>
    RowsDiffer,
}
