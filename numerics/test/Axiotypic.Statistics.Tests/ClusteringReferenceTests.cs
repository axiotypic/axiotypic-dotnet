// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public sealed class ClusteringReferenceTests
{
    private static readonly JsonElement s_reference = ReferenceFile.Load("clustering.json");

    public static TheoryData<string> Metrics => ReferenceFile.Names(s_reference.GetProperty("distances"));
    public static TheoryData<string> Hierarchies => ReferenceFile.Names(s_reference.GetProperty("linkage"));

    [Theory]
    [MemberData(nameof(Metrics))]
    public void Distances_MatchSciPyAndNumPy(string name)
    {
        var reference = ReferenceFile.Find(s_reference.GetProperty("distances"), name);
        var metric = Enum.Parse<DistanceMetric>(name);
        var rows = s_reference.GetProperty("rows").GetInt32();
        var columns = s_reference.GetProperty("columns").GetInt32();
        var x = ReferenceFile.Doubles(s_reference.GetProperty("x"));
        var y = ReferenceFile.Doubles(s_reference.GetProperty("y"));
        var observations = new ReadOnlyTensorSpan<double>(x, [rows, columns]);
        var other = new ReadOnlyTensorSpan<double>(y, [y.Length / columns, columns]);

        var pairs = Distances.Pairwise(observations, metric);
        AssertClose(reference.GetProperty("pairs"), pairs);
        var square = new double[rows * rows];
        Distances.ToSquare(pairs, square);
        AssertClose(reference.GetProperty("square"), square);
        var roundTrip = new double[pairs.Length];
        Distances.ToCondensed(new ReadOnlyTensorSpan<double>(square, [rows, rows]), roundTrip);
        Assert.Equal(pairs, roundTrip);

        var cross = new double[rows * (y.Length / columns)];
        Distances.Cross(observations, other, cross, metric);
        AssertClose(reference.GetProperty("cross"), cross);
        for (var i = 0; i < rows; i++)
        {
            for (var j = 0; j < y.Length / columns; j++)
            {
                var actual = Distances.Between(x.AsSpan(i * columns, columns), y.AsSpan(j * columns, columns), metric);
                Assert.Equal(cross[i * (y.Length / columns) + j], actual);
            }
        }
    }

    [Fact]
    public void TensorStatistics_MatchNumPyAlongBothAxes()
    {
        var rows = s_reference.GetProperty("rows").GetInt32();
        var columns = s_reference.GetProperty("columns").GetInt32();
        var x = ReferenceFile.Doubles(s_reference.GetProperty("x"));
        var matrix = new ReadOnlyTensorSpan<double>(x, [rows, columns]);
        foreach (var reference in s_reference.GetProperty("reductions").EnumerateArray())
        {
            var dimension = reference.GetProperty("axis").GetInt32();
            var output = new double[dimension == 0 ? columns : rows];
            TensorStatistics.Mean(matrix, dimension, output);
            AssertClose(reference.GetProperty("mean"), output);
            TensorStatistics.Variance(matrix, dimension, output);
            AssertClose(reference.GetProperty("variance"), output);
            TensorStatistics.PopulationVariance(matrix, dimension, output);
            AssertClose(reference.GetProperty("population"), output);
        }
    }

    [Theory]
    [MemberData(nameof(Hierarchies))]
    public void LinkageAndCuts_MatchSciPy(string name)
    {
        var reference = ReferenceFile.Find(s_reference.GetProperty("linkage"), name);
        var method = Enum.Parse<LinkageMethod>(reference.GetProperty("method").GetString()!);
        var metric = Enum.Parse<DistanceMetric>(reference.GetProperty("metric").GetString()!);
        var rows = reference.GetProperty("rows").GetInt32();
        var x = ReferenceFile.Doubles(reference.GetProperty("x"));
        var observations = new ReadOnlyTensorSpan<double>(x, [rows, x.Length / rows]);
        var token = TestContext.Current.CancellationToken;
        var tree = HierarchicalClustering.Fit(observations, method, metric, token);

        Assert.Equal(rows, tree.ObservationCount);
        Assert.Equal(rows - 1, tree.Merges.Length);
        var expected = reference.GetProperty("merges");
        for (var i = 0; i < tree.Merges.Length; i++)
        {
            var row = expected[i];
            var merge = tree.Merges[i];
            Assert.Equal(row[0].GetDouble(), merge.Left);
            Assert.Equal(row[1].GetDouble(), merge.Right);
            AssertClose(row[2].GetDouble(), merge.Distance);
            Assert.Equal(row[3].GetDouble(), merge.Count);
        }

        var leaves = reference.GetProperty("leaves");
        for (var i = 0; i < rows; i++)
        {
            Assert.Equal(leaves[i].GetInt32(), tree.Leaves[i]);
        }

        var threshold = reference.GetProperty("threshold").GetDouble();
        AssertPartition(reference.GetProperty("byDistance"), tree.CutByDistance(threshold));
        var counts = reference.GetProperty("counts");
        for (var i = 0; i < counts.GetArrayLength(); i++)
        {
            AssertPartition(reference.GetProperty("byCount")[i], tree.CutByCount(counts[i].GetInt32()));
        }

        if (method != LinkageMethod.Ward)
        {
            var input = Distances.Pairwise(observations, metric);
            var precomputed = HierarchicalClustering.FromDistances(input, method, token);
            Assert.True(tree.Merges.SequenceEqual(precomputed.Merges));
            Assert.True(tree.Leaves.SequenceEqual(precomputed.Leaves));
            Assert.Equal(Distances.Pairwise(observations, metric), input);
        }
    }

    // SciPy numbers clusters differently. Compare equivalence of membership for every pair.
    private static void AssertPartition(JsonElement expected, int[] actual)
    {
        Assert.Equal(expected.GetArrayLength(), actual.Length);
        for (var i = 0; i < actual.Length; i++)
        {
            for (var j = 0; j < i; j++)
            {
                Assert.Equal(expected[i].GetInt32() == expected[j].GetInt32(), actual[i] == actual[j]);
            }
        }
    }

    private static void AssertClose(JsonElement expected, double[] actual)
    {
        Assert.Equal(expected.GetArrayLength(), actual.Length);
        for (var i = 0; i < actual.Length; i++)
        {
            AssertClose(expected[i].GetDouble(), actual[i]);
        }
    }

    private static void AssertClose(double expected, double actual) =>
        Assert.Equal(expected, actual, 2e-13 * Math.Max(1, Math.Abs(expected)));
}
