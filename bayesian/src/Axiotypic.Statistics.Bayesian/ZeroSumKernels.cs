// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Calculates a table in which every row and every column adds up to zero.</summary>
/// <remarks>
/// A table with R rows and C columns has (R − 1)(C − 1) free values. The map takes C − 1 values to C along each row, and
/// then R − 1 rows to R, each time in the way that <c>ZeroSum</c> in <see cref="Model"/> does for one set of groups. The
/// matrix of the whole map has orthonormal columns too. So independent normal values with variance s² give the table the
/// covariance s² (I − J/R) ⊗ (I − J/C). The map takes RC steps, where its matrix would take RC(R − 1)(C − 1).
/// </remarks>
internal static class ZeroSumKernels
{
    /// <summary>Writes the table row by row, from the free values row by row.</summary>
    internal static void Table(ReadOnlySpan<double> values, int columns, Span<double> output)
    {
        var rows = output.Length / columns;
        var free = columns - 1;
        var last = output[^columns..];
        last.Clear();
        for (var i = 0; i < rows - 1; i++)
        {
            var row = output.Slice(i * columns, columns);
            var sum = 0.0;
            for (var j = 0; j < free; j++)
            {
                row[j] = values[(i * free) + j];
                sum += row[j];
            }

            var shift = sum / (columns + Math.Sqrt(columns));
            for (var j = 0; j < free; j++)
            {
                row[j] -= shift;
                last[j] += row[j];
            }

            row[free] = -sum / Math.Sqrt(columns);
            last[free] += row[free];
        }

        // The last row now holds the sum of the rows above it.
        for (var i = 0; i < rows - 1; i++)
        {
            var row = output.Slice(i * columns, columns);
            for (var j = 0; j < columns; j++)
            {
                row[j] -= last[j] / (rows + Math.Sqrt(rows));
            }
        }

        for (var j = 0; j < columns; j++)
        {
            last[j] /= -Math.Sqrt(rows);
        }
    }

    /// <summary>Adds the derivatives of <see cref="Table"/> with respect to the free values.</summary>
    /// <remarks>
    /// Along one axis, the map puts a zero after the K − 1 values and subtracts their sum times w, where w repeats
    /// 1/(K + √K) and ends in 1/√K. Its transpose subtracts from each value the total of its row, or of its column, weighted
    /// by w. Doing both subtracts the two totals and adds back the total of the whole table.
    /// </remarks>
    internal static void AccumulateTableDerivatives(ReadOnlySpan<double> upstream, int columns, Span<double> target)
    {
        var rows = upstream.Length / columns;
        var free = columns - 1;
        var whole = 0.0;
        for (var i = 0; i < rows; i++)
        {
            var row = upstream.Slice(i * columns, columns);
            var sum = 0.0;
            for (var j = 0; j < free; j++)
            {
                sum += row[j];
            }

            var total = (sum / (columns + Math.Sqrt(columns))) + (row[free] / Math.Sqrt(columns));
            if (i == rows - 1)
            {
                whole += total / Math.Sqrt(rows);
                break;
            }

            whole += total / (rows + Math.Sqrt(rows));
            for (var j = 0; j < free; j++)
            {
                target[(i * free) + j] += row[j] - total;
            }
        }

        for (var j = 0; j < free; j++)
        {
            var sum = 0.0;
            for (var i = 0; i < rows - 1; i++)
            {
                sum += upstream[(i * columns) + j];
            }

            var total = (sum / (rows + Math.Sqrt(rows))) + (upstream[((rows - 1) * columns) + j] / Math.Sqrt(rows));
            for (var i = 0; i < rows - 1; i++)
            {
                target[(i * free) + j] += whole - total;
            }
        }
    }
}
