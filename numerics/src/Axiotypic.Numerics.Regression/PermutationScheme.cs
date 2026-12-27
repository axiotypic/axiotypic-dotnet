// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Regression;

/// <summary>What moves between rows in a regression permutation test.</summary>
public enum PermutationScheme
{
    /// <summary>Shuffle outcomes within sets of identical null predictors, offsets and trial counts.</summary>
    ExchangeableResponses,
    /// <summary>Shuffle Gaussian residuals from the reduced fit and restore the reduced means.</summary>
    /// <remarks>
    /// If the means or the offsets are so large that rounding could change the test, it does not restore them. The F statistic
    /// does not depend on the means of the reduced model.
    /// </remarks>
    FreedmanLane,
}
