// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>Tests for paired observations with the same categories in the same order on both axes.</summary>
/// <remarks>
/// See "Tests and Measures of Agreement" in <see href="https://support.sas.com/documentation/onlinedoc/stat/141/freq.pdf">
/// the FREQ procedure of SAS</see> and "Methods and formulas" in
/// <see href="https://www.stata.com/manuals/rsymmetry.pdf">the symmetry command of Stata</see>.
/// </remarks>
public static class PairedTable
{
    /// <summary>Tests equal marginal proportions for binary pairs. The optional correction reduces the
    /// absolute discordant difference by one, to a minimum of zero. No discordances give NaN.</summary>
    /// <exception cref="ArgumentNullException">The table is null.</exception>
    /// <exception cref="ArgumentException">The table is not two by two.</exception>
    public static TableTestResult McNemar(TwoWayTable table, bool continuityCorrection)
    {
        ArgumentNullException.ThrowIfNull(table);
        if (table.RowCount != 2 || table.ColumnCount != 2)
            throw new ArgumentException("McNemar's test requires a two-by-two table.", nameof(table));

        var b = table.Count(0, 1);
        var c = table.Count(1, 0);
        var distance = Math.Max(0.0, Math.Abs(b - c) - (continuityCorrection ? 1 : 0));
        return new(distance * distance / ((double)b + c), 1);
    }

    /// <summary>Bowker's uncorrected test for symmetry. Each unordered pair with a positive discordant
    /// total contributes one degree of freedom. With no such pairs the statistic is undefined.</summary>
    /// <exception cref="ArgumentNullException">The table is null.</exception>
    /// <exception cref="ArgumentException">The table is not square.</exception>
    public static TableTestResult Symmetry(TwoWayTable table)
    {
        RequireSquare(table);
        var sum = 0.0;
        var degrees = 0;
        for (var i = 0; i < table.RowCount; i++)
        {
            for (var j = 0; j < i; j++)
            {
                var a = table.Count(i, j);
                var b = table.Count(j, i);
                var total = (double)a + b;
                if (total > 0)
                {
                    sum += (double)(a - b) * (a - b) / total;
                    degrees++;
                }
            }
        }

        return new(degrees == 0 ? double.NaN : sum, degrees);
    }

    /// <summary>Stuart–Maxwell test for marginal homogeneity using the null covariance of all but
    /// the last marginal difference. A numerically singular covariance gives NaN.</summary>
    /// <exception cref="ArgumentNullException">The table is null.</exception>
    /// <exception cref="ArgumentException">The table is not square.</exception>
    public static TableTestResult MarginalHomogeneity(TwoWayTable table)
    {
        RequireSquare(table);
        var n = table.RowCount - 1;
        var differences = new double[n];
        var covariance = new double[n * n];
        for (var i = 0; i < n; i++)
        {
            differences[i] = table.RowTotal(i) - table.ColumnTotal(i);
            for (var j = 0; j <= n; j++)
            {
                if (i == j)
                    continue;

                var discordant = (double)table.Count(i, j) + table.Count(j, i);
                covariance[(i * n) + i] += discordant;
                if (j < n)
                    covariance[(i * n) + j] = -discordant;
            }
        }

        return TableTestResult.Quadratic(differences, covariance);
    }

    private static void RequireSquare(TwoWayTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        if (table.RowCount != table.ColumnCount)
            throw new ArgumentException("Paired categories require a square table.", nameof(table));
    }
}
