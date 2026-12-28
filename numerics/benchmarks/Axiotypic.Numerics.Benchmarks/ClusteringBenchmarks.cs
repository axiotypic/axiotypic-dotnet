// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.RandomNumbers;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

[MemoryDiagnoser]
public class ClusteringBenchmarks
{
    private const int Features = 8;
    private double[] _data = [];
    private double[] _pairs = [];
    private double[] _output = [];
    private double[] _cross = [];

    [Params(64, 256, 1024)]
    public int Rows { get; set; }

    private ReadOnlyTensorSpan<double> Observations => new(_data, [Rows, Features]);

    [GlobalSetup]
    public void Setup()
    {
        var rng = new Pcg64Dxsm(823);
        _data = new double[Rows * Features];
        for (var i = 0; i < _data.Length; i++)
        {
            _data[i] = 2 * rng.NextDouble() - 1;
        }

        _pairs = Distances.Pairwise(Observations);
        _output = new double[_pairs.Length];
        _cross = new double[Rows * Rows];
    }

    [Benchmark]
    public void PairwiseEuclidean() => Distances.Pairwise(Observations, _output);

    [Benchmark]
    public void PairwiseCosine() => Distances.Pairwise(Observations, _output, DistanceMetric.Cosine);

    [Benchmark]
    public void PairwiseCorrelation() => Distances.Pairwise(Observations, _output, DistanceMetric.Correlation);

    [Benchmark]
    public void CrossManhattan() => Distances.Cross(Observations, Observations, _cross, DistanceMetric.Manhattan);

    [Benchmark]
    public Dendrogram Single() => HierarchicalClustering.FromDistances(_pairs, LinkageMethod.Single);

    [Benchmark]
    public Dendrogram Complete() => HierarchicalClustering.FromDistances(_pairs, LinkageMethod.Complete);

    [Benchmark]
    public Dendrogram Average() => HierarchicalClustering.FromDistances(_pairs, LinkageMethod.Average);

    [Benchmark]
    public Dendrogram Weighted() => HierarchicalClustering.FromDistances(_pairs, LinkageMethod.Weighted);

    [Benchmark]
    public Dendrogram WardFromObservations() => HierarchicalClustering.Fit(Observations, LinkageMethod.Ward);
}
