// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical.Tests;

// A table made from its own decomposition, so that every number in its map is a fraction. The first vector of each side
// has the square roots of the masses. The others are at right angles to it and to each other, and all have one length.
// Singular value k goes with vectors k + 1.
internal sealed record ExactMap(long[] Counts, double[] SingularValues, int[][] RowVectors, int[][] ColumnVectors)
{
    internal int RowCount => RowVectors[0].Length;

    internal int ColumnCount => ColumnVectors[0].Length;

    internal long Total => Counts.Sum();

    internal double Inertia => SingularValues.Sum(value => value * value);

    internal static ExactMap Distinct { get; } = new([35, 32, 60, 48, 8, 68, 192, 432, 20, 152, 0, 528], [3.0 / 7, 2.0 / 7],
        [[1, 2, 2], [2, 1, -2], [2, -2, 1]], [[1, 2, 2, 4], [2, -1, 4, -2], [4, 2, -2, -1]]);

    internal static ExactMap Tied { get; } = Distinct with
    {
        Counts = [15, 16, 20, 24, 0, 28, 80, 192, 12, 64, 8, 216],
        SingularValues = [1.0 / 3, 1.0 / 3]
    };

    // The second singular value is zero.
    internal static ExactMap OneDimension { get; } = Distinct with
    {
        Counts = [8, 12, 32, 48, 20, 60, 80, 240, 8, 72, 32, 288],
        SingularValues = [1.0 / 4]
    };

    internal static ExactMap TiedPair { get; } = new(
        [4, 16, 31, 24, 136, 144, 4, 16, 16, 64, 24, 196, 144, 976, 16, 64], [2.0 / 3, 1.0 / 3, 1.0 / 3],
        [[1, 2, 2, 4], [-2, 1, -4, 2], [-2, 4, 1, -2], [-4, -2, 2, 1]],
        [[2, 4, 1, 2], [1, 2, -2, -4], [4, -2, -2, 1], [-2, 1, -4, 2]]);

    internal CountTable Table() => CreateTable(RowCount, ColumnCount, Counts);

    internal static CountTable CreateTable(int rows, int columns, long[] counts) => CountTable.Create(
        [
            TableAxis.Create<int>("row", Enumerable.Range(0, rows).ToArray()),
            TableAxis.Create<int>("column", Enumerable.Range(0, columns).ToArray())
        ], counts);

    // The dimensions of one distinct singular value. Only sums over all of them have one answer.
    internal IEnumerable<(double SingularValue, int[] Dimensions)> Groups() =>
        SingularValues.Select((value, k) => (value, k)).GroupBy(pair => pair.value, pair => pair.k)
            .Select(group => (group.Key, group.ToArray()));

    internal static double Mass(int[][] vectors, int level) => Square(vectors[0][level]) / Length(vectors);

    internal static double Standard(int[][] vectors, int level, int dimension) =>
        (double)vectors[dimension + 1][level] / vectors[0][level];

    internal static double Contribution(int[][] vectors, int level, int dimension) =>
        Square(vectors[dimension + 1][level]) / Length(vectors);

    internal double SquaredDistance(int[][] vectors, int level) =>
        SingularValues.Select((value, k) => Square(value * Standard(vectors, level, k))).Sum();

    private static double Length(int[][] vectors) => vectors[0].Sum(value => Square(value));

    internal static double Square(double value) => value * value;
}
