// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>Reasons to doubt an estimated dispersion and the tests that use it.</summary>
/// <remarks>
/// No warning does not mean that the approximation is good. It is better with many rows, with more information in each and
/// with means that are not near an end of their range.
/// </remarks>
[Flags]
public enum DispersionWarnings
{
    /// <summary>None of the reasons below applies.</summary>
    None = 0,

    /// <summary>Each row is one trial with two possible results.</summary>
    /// <remarks>
    /// The variance of one trial is always p (1 - p), so such data cannot show extra variation. The estimate only reflects how
    /// the fitted probabilities are spread. Combine the rows of each group into one row with several trials, or use a
    /// dispersion of 1.
    /// </remarks>
    SingleTrials = 1,

    /// <summary>More than one fifth of the rows have an expected count below 5.</summary>
    /// <remarks>
    /// A binomial row has an expected count of successes and one of failures. With small counts,
    /// <see cref="Dispersion.Deviance"/> is biased, and an F or t distribution is a poor reference for either estimate. The
    /// limits are those of the rule in <see href="https://doi.org/10.2307/3001616">Cochran (1954)</see> for chi-squared tests
    /// of tables. They are a convention and not a sharp boundary.
    /// </remarks>
    SmallExpectedCounts = 2,
}
