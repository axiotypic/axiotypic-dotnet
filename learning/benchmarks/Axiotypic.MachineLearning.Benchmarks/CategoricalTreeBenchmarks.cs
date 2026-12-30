// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.MachineLearning.Trees;
using Axiotypic.Numerics.RandomNumbers;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.MachineLearning.Benchmarks;

/// <summary>Measures the cost of learning category codes separately from scoring a batch.</summary>
[MemoryDiagnoser]
public class CategoricalTreeBenchmarks
{
    private const int Width = 16;
    private readonly RegressionTreeRegressor _plan = TreeRegressors.RegressionTree(maxLeaves: 6,
        categories: new CategoryColumns(Enumerable.Range(0, Width), minRows: 1, shrinkage: 0));
    private readonly FitOptions _options = new() { Seed = 1 };
    private Tensor<double> _features = null!;
    private double[] _targets = null!;
    private double[] _destination = null!;
    private RegressionTreeModel _tree = null!;
    private BoostedTreesRegressionModel _ensemble = null!;

    /// <summary>Number of training and prediction rows.</summary>
    [Params(32, 4096)]
    public int Rows { get; set; }

    /// <summary>Spacing of eight codes. Zero selects 32 irregular codes instead.</summary>
    [Params(1, 9362, 100_003, 0)]
    public int Spacing { get; set; }

    /// <summary>Shuffle the same set of codes independently in each column.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var random = new Philox(347);
        var data = new double[Rows * Width];
        _targets = new double[Rows];
        _destination = new double[Rows];
        var levels = Spacing == 0 ? 32 : 8;
        int[] order = [.. Enumerable.Range(0, Rows).Select(row => row % levels)];
        for (var column = 0; column < Width; column++)
        {
            for (var i = Rows - 1; i > 0; i--)
            {
                var j = (int)((i + 1) * random.NextDouble());
                (order[i], order[j]) = (order[j], order[i]);
            }

            for (var row = 0; row < Rows; row++)
            {
                var level = order[row];
                data[(row * Width) + column] = Spacing == 0 ? (level * 27_311) % 65_536 : level * Spacing;
                if (column < 4)
                {
                    _targets[row] += (level % 3) * Math.Pow(0.75, column);
                }
            }
        }

        _features = Tensor.Create(data, [Rows, Width]);
        _tree = Fit();
        _ensemble = TreeRegressors.BoostedTrees(12, tree: _plan).Fit(_features, _targets, _options);
    }

    /// <summary>Fit one tree, including the category mappings.</summary>
    [Benchmark]
    public RegressionTreeModel Fit() => _plan.Fit(_features, _targets, _options);

    /// <summary>Score the batch with one tree.</summary>
    [Benchmark]
    public void PredictTree() => _tree.PredictInto(_features.AsReadOnlyTensorSpan(), _destination);

    /// <summary>Score the batch with twelve trees sharing the same mappings.</summary>
    [Benchmark]
    public void PredictEnsemble() => _ensemble.PredictInto(_features.AsReadOnlyTensorSpan(), _destination);
}
