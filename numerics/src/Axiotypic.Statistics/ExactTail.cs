// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>Says which counts an exact test treats as at least as extreme as the observed count.</summary>
/// <remarks>
/// Every choice includes the observed count itself. The last two test for a difference in either direction. They can
/// give different p-values when the distribution leans to one side. Choose one before seeing the results. See
/// <see href="https://doi.org/10.1214/ss/1177011454">Agresti (1992)</see>.
/// </remarks>
public enum ExactTail
{
    /// <summary>The observed count and every smaller one.</summary>
    Lower = 0,

    /// <summary>The observed count and every larger one.</summary>
    Upper = 1,

    /// <summary>
    /// Twice the smaller of the <see cref="Lower"/> and <see cref="Upper"/> p-values, or 1 if that is less.
    /// </summary>
    Doubled = 2,

    /// <summary>
    /// Every count that is no more likely than the observed one, in either direction. A count that is exactly as likely
    /// is included, and a count that is more likely by any amount is not.
    /// </summary>
    ProbabilityOrder = 3,
}
