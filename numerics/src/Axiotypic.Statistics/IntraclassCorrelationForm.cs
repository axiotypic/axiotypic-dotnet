// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>
/// The kind of intraclass correlation, for a table with one subject in each row and one rater in each column.
/// </summary>
/// <remarks>
/// Choose a single rating or the average of k ratings according to the score you plan to use. When the same raters
/// score every subject, choose agreement if a constant difference between raters matters and consistency if it
/// does not. For example, a rater who always adds two points can be perfectly consistent with another rater.
/// <para>
/// A form answers two questions. The first is what to do if one rater scores higher than another throughout. The
/// agreement forms count that as disagreement, and the consistency forms ignore it. Use the one-way forms if each
/// subject had different raters, because then nothing shows which differences come from the raters.
/// </para>
/// <para>
/// The second is whether you will use the score of one rater, or the mean score of as many raters as the table has. A
/// mean is usually more reliable.
/// </para>
/// <para>
/// The names in brackets are those of <see href="https://doi.org/10.1037/0033-2909.86.2.420">Shrout and Fleiss
/// (1979)</see>, where k is the number of raters.
/// </para>
/// </remarks>
public enum IntraclassCorrelationForm
{
    /// <summary>The score of one rater, if each subject had different raters. ICC(1,1).</summary>
    OneWaySingle,

    /// <summary>The score of one rater, if a rater who scores higher throughout disagrees. ICC(2,1).</summary>
    AgreementSingle,

    /// <summary>The score of one rater, if a rater who scores higher throughout does not matter. ICC(3,1).</summary>
    ConsistencySingle,

    /// <summary>The mean score of the raters, if each subject had different raters. ICC(1,k).</summary>
    OneWayAverage,

    /// <summary>The mean score of the raters, if a rater who scores higher throughout disagrees. ICC(2,k).</summary>
    AgreementAverage,

    /// <summary>
    /// The mean score of the raters, if a rater who scores higher throughout does not matter. ICC(3,k). This equals
    /// Cronbach's alpha, which treats each column as a question of a test.
    /// </summary>
    ConsistencyAverage,
}
