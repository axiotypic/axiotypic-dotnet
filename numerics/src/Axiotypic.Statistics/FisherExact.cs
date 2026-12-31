// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics;

/// <summary>Fisher's exact test for a table of two rows and two columns.</summary>
/// <remarks>
/// The test fixes the row and column totals. If the rows are independent of the columns, the first cell then has a
/// <see cref="HypergeometricDistribution"/>. The result does not depend on which variable is in the rows.
/// See "Fisher's Exact Test" in <see href="https://support.sas.com/documentation/onlinedoc/stat/141/freq.pdf">
/// the FREQ procedure of SAS</see>.
/// </remarks>
public static class FisherExact
{
    /// <summary>Tests independence, or equal probabilities of the first column in two independent rows.</summary>
    /// <param name="table">
    /// The counts. <see cref="ExactTestResult.Observed"/> is the count in the first row and first column.
    /// </param>
    /// <param name="tail">
    /// The counts to treat as extreme. <see cref="ExactTail.Upper"/> looks for an odds ratio above 1, and
    /// <see cref="ExactTail.Lower"/> for one below 1. Exchanging the two rows or the two columns exchanges these. It
    /// does not change the other two.
    /// </param>
    /// <returns>
    /// The p-value, the probability of the observed table and the range of the first count. If a row or column is
    /// empty, only one table is possible and the p-value is 1.
    /// </returns>
    /// <exception cref="ArgumentNullException">The table is null.</exception>
    /// <exception cref="ArgumentException">The table is not two by two.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The tail is unknown, or the table has more than <see cref="int.MaxValue"/> observations.
    /// </exception>
    public static ExactTestResult Test(TwoWayTable table, ExactTail tail)
    {
        ArgumentNullException.ThrowIfNull(table);
        ExactTestResult.Validate(tail);
        if (table.RowCount != 2 || table.ColumnCount != 2)
        {
            throw new ArgumentException("Fisher's exact test requires a two-by-two table.", nameof(table));
        }

        if (table.Total > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(
                nameof(table), table.Total, $"The exact test takes at most {int.MaxValue} observations.");
        }

        var distribution = new HypergeometricDistribution(
            (int)table.Total, successes: (int)table.ColumnTotal(0), draws: (int)table.RowTotal(0));
        var observed = table.Count(0, 0);
        var pValue = tail == ExactTail.ProbabilityOrder
            ? distribution.GetProbabilityNoMoreLikely(observed)
            : ExactTestResult.GetPValue(distribution, observed, tail);
        return new ExactTestResult(distribution, distribution.Support, observed, tail, pValue);
    }
}
