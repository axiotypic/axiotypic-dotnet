// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.MachineLearning.Explainability;
using Axiotypic.Numerics.RandomNumbers;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.MachineLearning.Benchmarks;

/// <summary>Measures sampling time and allocations for one nonlinear probability prediction.</summary>
[MemoryDiagnoser]
public class PermutationShapBenchmarks
{
    private const int Width = 8;
    private const int ReferenceRows = 16;
    private LogisticClassificationModel _model = null!;
    private Tensor<double> _reference = null!;
    private Tensor<double> _rows = null!;

    /// <summary>Number of independent orders, each evaluated in both directions.</summary>
    [Params(1, 8, 64)]
    public int Pairs { get; set; }

    /// <summary>Maximum number of concurrent prediction calls.</summary>
    [Params(1, 4)]
    public int Workers { get; set; }

    /// <summary>Fits a logistic regression and checks the score budget and reconstructed probability.</summary>
    [GlobalSetup]
    public void Setup()
    {
        (_model, _reference, _rows) = CreateExample(Width);
        var result = Explain();
        var expected = _model.PredictProbabilities(_rows)[0];
        var reconstructed = result.BaseValue + result.GetValues(0).ToArray().Sum();
        if (result.EvaluationCount != ReferenceRows + 1 + 2 * Pairs * (Width - 1) * ReferenceRows ||
            !(Math.Abs(reconstructed - expected) <= 1e-12))
        {
            throw new InvalidOperationException("Unexpected number of scores or sum of contributions.");
        }
    }

    internal static (LogisticClassificationModel Model, Tensor<double> Reference, Tensor<double> Rows)
        CreateExample(int width)
    {
        var random = new Philox(42);
        var x = new double[ReferenceRows * width];
        var y = new double[ReferenceRows];
        for (var i = 0; i < x.Length; i++)
        {
            x[i] = random.NextDouble();
        }

        for (var row = 0; row < ReferenceRows; row++)
        {
            y[row] = x[row * width] + x[row * width + 1] > 1 ? 1 : 0;
        }

        var reference = Tensor.Create(x, [ReferenceRows, width]);
        var model = Classifiers.Logistic(1).Fit(reference, y);
        var rows = Tensor.Create(Enumerable.Range(0, width).Select(_ => random.NextDouble()).ToArray(), [1, width]);
        return (model, reference, rows);
    }

    /// <summary>Explains one query relative to all 16 reference rows.</summary>
    [Benchmark]
    public ShapResult Explain() => Shap.PermutationBinary(_model, _reference, _rows, ShapOutput.Probability,
        Pairs, seed: 42, maxDegreeOfParallelism: Workers);
}
