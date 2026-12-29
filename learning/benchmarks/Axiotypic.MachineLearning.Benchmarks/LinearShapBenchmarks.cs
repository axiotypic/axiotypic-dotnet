// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.MachineLearning.Explainability;
using Axiotypic.Numerics.RandomNumbers;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.MachineLearning.Benchmarks;

/// <summary>Measures linear SHAP including reference means, predictions and result allocation.</summary>
[MemoryDiagnoser]
public class LinearShapBenchmarks
{
    private FittedPipeline<RidgeRegressionModel> _model = null!;
    private Tensor<double> _reference = null!;
    private Tensor<double> _rows = null!;

    /// <summary>Number of columns, each explained separately.</summary>
    [Params(8, 64, 512)]
    public int Width { get; set; }

    /// <summary>Rows that share a single calculation of the reference means.</summary>
    [Params(1, 64)]
    public int Queries { get; set; }

    /// <summary>Fits standardized ridge outside the timed call and checks each reconstructed prediction.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int ReferenceRows = 16;
        var random = new Philox(42);
        var training = new double[ReferenceRows * Width];
        var targets = new double[ReferenceRows];
        // Repeat eight varying columns to keep fitting cheap. Each column still has its own slope.
        for (var row = 0; row < ReferenceRows; row++)
        {
            var start = row * Width;
            for (var column = 0; column < Width; column++)
            {
                var value = column < 8 ? random.NextDouble() : training[start + column % 8];
                training[start + column] = value;
                targets[row] += value / Width;
            }
        }

        _reference = Tensor.Create(training, [ReferenceRows, Width]);
        _model = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(1)).Fit(_reference, targets);
        var values = new double[Queries * Width];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = random.NextDouble();
        }

        _rows = Tensor.Create(values, [Queries, Width]);
        var expected = _model.Predict(_rows);
        var result = Explain();
        for (var row = 0; row < Queries; row++)
        {
            var sum = result.BaseValue;
            foreach (var contribution in result.GetValues(row))
            {
                sum += contribution;
            }

            if (!(Math.Abs(expected[row] - sum) <= 1e-12))
            {
                throw new InvalidOperationException($"Contributions disagree with prediction {row}.");
            }
        }
    }

    /// <summary>Explains a batch of new rows with the same fitted pipeline.</summary>
    [Benchmark]
    public ShapResult Explain() => Shap.Linear(_model, _reference, _rows);
}
