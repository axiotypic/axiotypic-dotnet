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
    private Tensor<double> _query = null!;
    private double[] _targets = null!;
    private double[] _destination = null!;
    private RegressionTreeModel _tree = null!;
    private BoostedTreesRegressionModel _ensemble = null!;

    /// <summary>Compact, widely spaced and irregular codes for small and large batches.</summary>
    public static IEnumerable<CategoryDataset> Datasets =>
    [
        new(32, 8, 1), new(32, 8, 9362), new(32, 8, 100_003), new(32, 32),
        new(4096, 8, 1), new(4096, 8, 9362), new(4096, 8, 100_003), new(4096, 32),
        new(256, 128, QueryRows: 1024),
    ];

    /// <summary>Training and prediction data for this run.</summary>
    [ParamsSource(nameof(Datasets))]
    public CategoryDataset Dataset { get; set; } = null!;

    /// <summary>Shuffle the same set of codes independently in each column.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var random = new Philox(347);
        var (rows, levels, spacing, queryRows) = Dataset;
        var data = new double[rows * Width];
        _targets = new double[rows];
        int[] codes;
        if (spacing != 0)
        {
            codes = [.. Enumerable.Range(0, levels).Select(i => i * spacing)];
        }
        else if (levels == 32)
        {
            // Keep the original 32-code workload reproducible.
            codes = [.. Enumerable.Range(0, levels).Select(i => (i * 27_311) % 65_536)];
        }
        else
        {
            // Sample distinct 16-bit codes without a regular spacing pattern.
            int[] pool = [.. Enumerable.Range(0, 65_536)];
            random.Shuffle(pool.AsSpan());
            codes = pool[..levels];
        }

        int[] order = [.. Enumerable.Range(0, rows).Select(row => row % levels)];
        for (var column = 0; column < Width; column++)
        {
            for (var i = rows - 1; i > 0; i--)
            {
                var j = (int)((i + 1) * random.NextDouble());
                (order[i], order[j]) = (order[j], order[i]);
            }

            for (var row = 0; row < rows; row++)
            {
                var level = order[row];
                data[(row * Width) + column] = codes[level];
                if (column < 4)
                {
                    _targets[row] += (level % 3) * Math.Pow(0.75, column);
                }
            }
        }

        _features = Tensor.Create(data, [rows, Width]);
        _query = _features;
        if (queryRows is int count)
        {
            var query = new double[count * Width];
            for (var i = 0; i < query.Length; i++)
            {
                query[i] = i % 53 == 0 ? double.NaN : i % 17 == 0 ? int.MaxValue : codes[random.NextInt32(0, levels)];
            }

            _query = Tensor.Create(query, [count, Width]);
        }

        _destination = new double[queryRows ?? rows];
        _tree = Fit();
        _ensemble = TreeRegressors.BoostedTrees(12, tree: _plan).Fit(_features, _targets, _options);
    }

    /// <summary>Fit one tree, including the category mappings.</summary>
    [Benchmark]
    public RegressionTreeModel Fit() => _plan.Fit(_features, _targets, _options);

    /// <summary>Score the batch with one tree.</summary>
    [Benchmark]
    public void PredictTree() => _tree.PredictInto(_query.AsReadOnlyTensorSpan(), _destination);

    /// <summary>Score the batch with twelve trees sharing the same mappings.</summary>
    [Benchmark]
    public void PredictEnsemble() => _ensemble.PredictInto(_query.AsReadOnlyTensorSpan(), _destination);
}
