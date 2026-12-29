// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Statistics.Regression;

public sealed class SparseMixedSystemTests
{
    // Two crossed factors with six levels each, where every level of one meets two of the other, and a third factor
    // with two levels. Any elimination order of the cycle through the first two adds entries.
    private const int Order = 14;

    private static readonly int[][] s_rows =
        [.. Enumerable.Range(0, 24).Select(i => new[] { i % 6, 6 + (i % 6 + i / 6 % 2) % 6, 12 + i / 5 % 2 })];

    [Theory]
    [InlineData("crossed")]
    [InlineData("nested")]
    [InlineData("mixed")]
    public void ThePatternIsThatOfAMinimumDegreeElimination(string groups)
    {
        // Seven levels crossed with nine, where 40 of the 63 pairs have a row. Twelve classes with an intercept and a
        // slope each, in five schools. The same classes and schools, crossed with seven readers.
        (int Order, int Count, Func<int, int[]> Row) design = groups switch
        {
            "crossed" => (16, 40, i => [i % 7, 7 + i * 5 % 9]),
            "nested" => (29, 48, i => [i % 12 * 2, i % 12 * 2 + 1, 24 + i % 12 % 5]),
            _ => (36, 48, i => [i % 12 * 2, i % 12 * 2 + 1, 24 + i % 12 % 5, 29 + i * 5 % 7]),
        };
        var order = design.Order;
        int[][] rows = [.. Enumerable.Range(0, design.Count).Select(design.Row)];
        var pattern = new MixedSparsePattern(order, rows);

        // Eliminate on a full matrix. Take the coordinate with the fewest neighbors, or the first of several.
        var adjacent = Enumerable.Range(0, order).Select(_ => new bool[order]).ToArray();
        foreach (var indices in rows)
        {
            Connect(indices);
        }

        var remaining = Enumerable.Range(0, order).ToList();
        var columns = new List<(int Pivot, int[] Neighbors)>();
        while (remaining.Count > 0)
        {
            var pivot = remaining.MinBy(i => remaining.Count(j => adjacent[i][j]));
            remaining.Remove(pivot);
            int[] neighbors = [.. remaining.Where(j => adjacent[pivot][j])];
            columns.Add((pivot, neighbors));
            Connect(neighbors);
        }

        var positions = columns.Index().ToDictionary(item => item.Item.Pivot, item => item.Index);
        Assert.Equal(columns.Sum(column => column.Neighbors.Length + 1), pattern.Count);
        for (var j = 0; j < order; j++)
        {
            Assert.Equal(columns[j].Pivot, pattern.Original(j));
            Assert.Equal([j, .. columns[j].Neighbors.Select(i => positions[i]).Order()],
                Enumerable.Range(pattern.Start(j), pattern.End(j) - pattern.Start(j)).Select(pattern.Row));
        }

        void Connect(int[] indices)
        {
            foreach (var i in indices)
            {
                foreach (var j in indices)
                {
                    adjacent[i][j] |= i != j;
                }
            }
        }
    }

    [Fact]
    public void SelectedInverseMatchesADenseInverseWithFill()
    {
        var pattern = new MixedSparsePattern(Order, s_rows);
        var observed = s_rows.SelectMany(row => new[] { (row[0], row[1]), (row[0], row[2]), (row[1], row[2]) }).Distinct();
        Assert.True(pattern.Count > Order + observed.Count());

        var matrix = Matrix(1, (i, j) => 1 + Math.Sin(3 * i + j));
        var expected = Inverse(matrix);
        var system = new SparseMixedSystem(pattern, Select(pattern, matrix));
        var result = new double[Order];
        foreach (var (_, row, column) in Entries(pattern))
        {
            // The solution for a unit vector is a column of the inverse.
            system.SolveRow([row, column], row == column ? [1, 0] : [0, 1], result);
            Assert.Equal(expected[row * Order + column], result[row], 1e-14);
        }
    }

    [Fact]
    public void TheDerivativeOfTheSelectedInverseMatchesADenseProduct()
    {
        var pattern = new MixedSparsePattern(Order, s_rows);
        var matrix = Matrix(1, (i, j) => 1 + Math.Sin(3 * i + j));
        var change = Matrix(0, (i, j) => Math.Cos(i - 2 * j));
        var system = new SparseMixedSystem(pattern, Select(pattern, matrix));
        var derivative = system.DifferentiateInverse(Select(pattern, change));

        // d(K⁻¹) = -K⁻¹ dK K⁻¹
        var inverse = Inverse(matrix);
        foreach (var (entry, row, column) in Entries(pattern))
        {
            var expected = 0.0;
            for (var i = 0; i < Order; i++)
            {
                for (var j = 0; j < Order; j++)
                {
                    expected -= inverse[row * Order + i] * change[i * Order + j] * inverse[j * Order + column];
                }
            }

            Assert.Equal(expected, derivative[entry], 1e-14);
        }
    }

    // A multiple of the identity plus the outer product of each row of values.
    private static double[] Matrix(double diagonal, Func<int, int, double> value)
    {
        var matrix = new double[Order * Order];
        for (var j = 0; j < Order; j++)
        {
            matrix[j * Order + j] = diagonal;
        }

        for (var i = 0; i < s_rows.Length; i++)
        {
            for (var j = 0; j < 3; j++)
            {
                for (var k = 0; k < 3; k++)
                {
                    matrix[s_rows[i][j] * Order + s_rows[i][k]] += value(i, j) * value(i, k);
                }
            }
        }

        return matrix;
    }

    private static double[] Inverse(double[] matrix)
    {
        var factor = CholeskyFactorization.Create<double>(new ReadOnlyTensorSpan<double>(matrix, [Order, Order]));
        var inverse = new double[Order * Order];
        for (var j = 0; j < Order; j++)
        {
            var row = inverse.AsSpan(j * Order, Order);
            row[j] = 1;
            factor.Solve(row, row);
        }

        return inverse;
    }

    private static double[] Select(MixedSparsePattern pattern, double[] matrix)
    {
        var values = new double[pattern.Count];
        foreach (var (entry, row, column) in Entries(pattern))
        {
            values[entry] = matrix[row * Order + column];
        }

        return values;
    }

    private static IEnumerable<(int Entry, int Row, int Column)> Entries(MixedSparsePattern pattern)
    {
        for (var j = 0; j < Order; j++)
        {
            for (var entry = pattern.Start(j); entry < pattern.End(j); entry++)
            {
                yield return (entry, pattern.Original(pattern.Row(entry)), pattern.Original(j));
            }
        }
    }
}
