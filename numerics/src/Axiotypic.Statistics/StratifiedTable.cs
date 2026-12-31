// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>Tests for association in independent strata with aligned categories and fixed margins.</summary>
/// <remarks>
/// See "Cochran-Mantel-Haenszel Statistics" in <see href="https://support.sas.com/documentation/onlinedoc/stat/141/freq.pdf">
/// the FREQ procedure of SAS</see>.
/// </remarks>
public static class StratifiedTable
{
    /// <summary>Returns the Mantel–Haenszel common odds ratio, signed sum of observed minus expected
    /// upper-left counts, conditional variance and one-degree-of-freedom test. The optional correction
    /// reduces the absolute sum by half a count, floored at zero. Zero variance gives an undefined test.
    /// The ratio can be zero, positive infinity or NaN for zero over zero.</summary>
    /// <exception cref="ArgumentException">Supply one or more non-null two-by-two tables.</exception>
    public static (double OddsRatio, double Difference, double Variance, TableTestResult Test) MantelHaenszel(
        ReadOnlySpan<TwoWayTable> strata, bool continuityCorrection)
    {
        Validate(strata);
        if (strata[0].RowCount != 2 || strata[0].ColumnCount != 2)
            throw new ArgumentException("The common odds ratio requires two-by-two tables.", nameof(strata));

        var numerator = 0.0;
        var denominator = 0.0;
        var difference = 0.0;
        var variance = 0.0;
        foreach (var table in strata)
        {
            var n = (double)table.Total;
            if (n == 1)
                continue;

            numerator += (double)table.Count(0, 0) * table.Count(1, 1) / n;
            denominator += (double)table.Count(0, 1) * table.Count(1, 0) / n;
            difference += table.Difference(0, 0);
            variance += (table.RowTotal(0) / n) * table.RowTotal(1)
                * (table.ColumnTotal(0) / n) * table.ColumnTotal(1) / (n - 1);
        }

        var distance = Math.Max(0, Math.Abs(difference) - (continuityCorrection ? 0.5 : 0));
        return (numerator / denominator, difference, variance, new(distance * distance / variance, 1));
    }

    /// <summary>Tests general association by the uncorrected Cochran–Mantel–Haenszel statistic with
    /// (rows − 1)(columns − 1) degrees of freedom. Conditions on each stratum's margins. A numerically
    /// singular covariance gives NaN. The dense covariance is limited to 1,024 contrasts.</summary>
    /// <exception cref="ArgumentException">Supply non-null tables of the same shape within the contrast limit.</exception>
    public static TableTestResult GeneralAssociation(ReadOnlySpan<TwoWayTable> strata)
    {
        Validate(strata);
        var columns = strata[0].ColumnCount - 1;
        var size = (strata[0].RowCount - 1) * columns;
        if (size > 1024)
            throw new ArgumentException("General association supports up to 1,024 contrasts.", nameof(strata));

        var differences = new double[size];
        var covariance = new double[size * size];
        foreach (var table in strata)
        {
            var n = table.Total;
            if (n == 1)
                continue;

            // Exclude the last row and column. With both margins fixed the cell covariance
            // is the Kronecker product of the two marginal covariance matrices divided by N-1.
            for (var i = 0; i < size; i++)
            {
                var row = i / columns;
                var column = i % columns;
                differences[i] += table.Difference(row, column);
                for (var j = 0; j <= i; j++)
                {
                    var otherRow = j / columns;
                    var otherColumn = j % columns;
                    var rows = (double)table.RowTotal(row) * ((row == otherRow ? n : 0) - table.RowTotal(otherRow)) / n;
                    var cols = (double)table.ColumnTotal(column) * ((column == otherColumn ? n : 0) - table.ColumnTotal(otherColumn)) / n;
                    covariance[(i * size) + j] += rows * cols / (n - 1);
                    covariance[(j * size) + i] = covariance[(i * size) + j];
                }
            }
        }

        return TableTestResult.Quadratic(differences, covariance);
    }

    private static void Validate(ReadOnlySpan<TwoWayTable> strata)
    {
        if (strata.IsEmpty)
            throw new ArgumentException("Supply at least one stratum.", nameof(strata));

        foreach (var table in strata)
        {
            if (table is null || table.RowCount != strata[0].RowCount || table.ColumnCount != strata[0].ColumnCount)
                throw new ArgumentException("Supply tables of the same shape.", nameof(strata));
        }
    }
}
