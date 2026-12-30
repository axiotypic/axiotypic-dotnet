// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics;

/// <summary>McNemar's exact test for paired observations of a variable with two categories.</summary>
/// <remarks>
/// <see cref="PairedTable.McNemar"/> gives the chi-squared approximation, with or without a continuity correction. See
/// <see href="https://doi.org/10.1007/BF02295996">McNemar (1947)</see>.
/// </remarks>
public static class McNemar
{
    /// <summary>Tests equal marginal proportions for binary pairs.</summary>
    /// <param name="table">
    /// The counts of pairs, with the same categories in the same order on both axes.
    /// <see cref="ExactTestResult.Observed"/> is the count in the first row and second column.
    /// </param>
    /// <param name="tail">
    /// The counts to treat as extreme. <see cref="ExactTail.Upper"/> looks for more pairs in the first row and second
    /// column than in the second row and first column, and <see cref="ExactTail.Lower"/> for fewer. The other two
    /// always agree, because the distribution is symmetric.
    /// </param>
    /// <returns>
    /// The p-value, the probability of the observed count and its range, given the number of pairs that differ. If no
    /// pair differs, only one count is possible and the p-value is 1.
    /// </returns>
    /// <remarks>
    /// Only pairs with two different categories count. If the marginal proportions are equal, each of these is equally
    /// likely to be in either cell. The observed count then has a <see cref="BinomialDistribution"/> with a success
    /// probability of a half.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The table is null.</exception>
    /// <exception cref="ArgumentException">The table is not two by two.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The tail is unknown, or more than <see cref="int.MaxValue"/> pairs differ.
    /// </exception>
    public static ExactTestResult Exact(TwoWayTable table, ExactTail tail)
    {
        ArgumentNullException.ThrowIfNull(table);
        ExactTestResult.Validate(tail);
        if (table.RowCount != 2 || table.ColumnCount != 2)
        {
            throw new ArgumentException("McNemar's test requires a two-by-two table.", nameof(table));
        }

        var observed = table.Count(0, 1);
        var different = (long)observed + table.Count(1, 0);
        if (different > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(
                nameof(table), different, $"The exact test takes at most {int.MaxValue} pairs that differ.");
        }

        // Counts the same distance from the two ends are equally likely, and the middle is the most likely. The counts
        // no more likely than the observed one are therefore two equal tails, or every count.
        var distribution = new BinomialDistribution((int)different, 0.5);
        var pValue = ExactTestResult.GetPValue(distribution, observed, tail);
        return new ExactTestResult(distribution, (0, (int)different), observed, tail, pValue);
    }
}
