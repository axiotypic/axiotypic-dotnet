// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>What moves between rows in a regression permutation test.</summary>
/// <remarks>
/// The default moves observed responses. Freedman-Lane moves the part left over after fitting the
/// reduced Gaussian model. With additional predictors in that model the residuals can have different
/// variances and can be correlated, so the test is generally approximate.
/// </remarks>
public enum PermutationScheme
{
    /// <summary>Shuffle outcomes within sets of identical null predictors, offsets and trial counts.</summary>
    ExchangeableResponses,
    /// <summary>Shuffle Gaussian residuals from the reduced fit and restore the reduced means.</summary>
    /// <remarks>
    /// <para>
    /// If the means or the offsets are so large that rounding could change the test, it does not restore them. The F statistic
    /// does not depend on the means of the reduced model.
    /// </para>
    /// <para>See <see href="https://doi.org/10.1016/j.neuroimage.2014.01.060">Winkler et al. (2014)</see> for the steps.</para>
    /// </remarks>
    FreedmanLane,
}
