// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Learning.Explainability;
using Axiotypic.Numerics;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Learning.Benchmarks;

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
        var random = new Philox(42);
        var x = new double[ReferenceRows * Width];
        var y = new double[ReferenceRows];
        for (var i = 0; i < x.Length; i++)
        {
            x[i] = random.NextDouble();
        }

        for (var row = 0; row < ReferenceRows; row++)
        {
            y[row] = x[row * Width] + x[row * Width + 1] > 1 ? 1 : 0;
        }

        _reference = Tensor.Create(x, [ReferenceRows, Width]);
        _model = Classifiers.Logistic(1).Fit(_reference, y);
        _rows = Tensor.Create(Enumerable.Range(0, Width).Select(_ => random.NextDouble()).ToArray(), [1, Width]);
        var result = Explain();
        var expected = _model.PredictProbabilities(_rows)[0];
        var reconstructed = result.BaseValue + result.GetValues(0).ToArray().Sum();
        if (result.EvaluationCount != ReferenceRows + 1 + 2 * Pairs * (Width - 1) * ReferenceRows ||
            !(Math.Abs(reconstructed - expected) <= 1e-12))
        {
            throw new InvalidOperationException("Unexpected number of scores or sum of contributions.");
        }
    }

    /// <summary>Explains one query relative to all 16 reference rows.</summary>
    [Benchmark]
    public ShapResult Explain() => Shap.PermutationBinary(_model, _reference, _rows, ShapOutput.Probability,
        Pairs, seed: 42, maxDegreeOfParallelism: Workers);
}
