// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Numerics.Statistics;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

[MemoryDiagnoser]
public class LeastSquaresBenchmarks
{
    private double[] _design = [];
    private double[] _response = [];
    private double[] _destination = [];
    private QrFactorization _qr = null!;
    private LeastSquares _solver = null!;
    private MultipleLinearRegressionResult _model = null!;

    [Params(128, 2048)]
    public int Observations { get; set; }

    [Params(3, 12)]
    public int Predictors { get; set; }

    private ReadOnlyTensorSpan<double> Design => new(_design, [Observations, Predictors + 1]);

    private ReadOnlyTensorSpan<double> Features => new(_design.AsSpan(1),
        [Observations, Predictors], [Predictors + 1, 1]);

    [GlobalSetup]
    public void Setup()
    {
        var rng = new Pcg64Dxsm(1793);
        _design = new double[Observations * (Predictors + 1)];
        _response = new double[Observations];
        _destination = new double[Predictors + 1];
        for (var i = 0; i < Observations; i++)
        {
            var start = i * (Predictors + 1);
            _design[start] = 1;
            var y = 1 + rng.NextDouble() - 0.5;
            for (var j = 1; j <= Predictors; j++)
            {
                var x = 2 * rng.NextDouble() - 1;
                _design[start + j] = x;
                y += x / j;
            }

            _response[i] = y;
        }

        _qr = QrFactorization.Create(Design, pivotColumns: true);
        _solver = LeastSquares.Create(Design);
        _model = MultipleLinearRegression.Fit(Features, _response);
    }

    [Benchmark] public void QrCoefficientsOnly() => _qr.Solve(_response, _destination);
    [Benchmark] public LeastSquaresResult SolveFromFactors() => _solver.Solve(_response);
    [Benchmark] public LeastSquaresResult FactorAndSolve() => LeastSquares.Solve(Design, _response);
    [Benchmark] public MultipleLinearRegressionResult FitRegression() => MultipleLinearRegression.Fit(Features, _response);
    [Benchmark] public double PredictOne() => _model.Predict(_design.AsSpan(1, Predictors));
}
