// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.GaussianProcesses;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.MachineLearning.Benchmarks;

/// <summary>Covariance matrices of 100 rows and one column, for a length scale of 0.2.</summary>
[MemoryDiagnoser]
public class CovarianceKernelBenchmarks
{
    private const int Rows = 100;
    private readonly Kernel _smooth = Kernels.SquaredExponential(variance: 1, lengthScale: 0.2);
    private readonly Kernel _shifted = Kernels.Constant(1) + Kernels.SquaredExponential(variance: 1, lengthScale: 0.2);
    private readonly Kernel _affine = Kernels.Constant(1) + Kernels.Linear(1);
    private readonly double[] _matrix = new double[Rows * Rows];
    private readonly double[] _product = new double[Rows];
    private Tensor<double> _features = null!;
    private ScaledLinearSolution _weights = null!;

    /// <summary>
    /// Extent of the grid, whose rows are a hundredth of it apart. At 40 most correlations round to
    /// zero or lose range.
    /// </summary>
    [Params(1, 40)]
    public double Range { get; set; }

    /// <summary>Creates an evenly spaced grid and one weight per row.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _features = Tensor.Create(Enumerable.Range(0, Rows).Select(i => Range * i / Rows).ToArray(), [Rows, 1]);
        var identity = new double[Rows * Rows];
        for (var i = 0; i < Rows; i++)
        {
            identity[i * Rows + i] = 1;
        }

        _weights = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>(identity, [Rows, Rows]))
            .SolveScaled(Enumerable.Range(0, Rows).Select(i => 1.0 + i).ToArray());
    }

    /// <summary>Squared exponential alone.</summary>
    [Benchmark(Baseline = true)]
    public void SquaredExponential() => _smooth.Symmetric(_features.AsReadOnlyTensorSpan(), _matrix);

    /// <summary>Constant plus squared exponential.</summary>
    [Benchmark]
    public void ConstantPlusSquaredExponential() => _shifted.Symmetric(_features.AsReadOnlyTensorSpan(), _matrix);

    /// <summary>Constant plus linear.</summary>
    [Benchmark]
    public void ConstantPlusLinear() => _affine.Symmetric(_features.AsReadOnlyTensorSpan(), _matrix);

    /// <summary>All pairs of rows, and the product of each row with the weights.</summary>
    [Benchmark]
    public void CrossAndMultiply() => _smooth.CrossAndMultiply(_features.AsReadOnlyTensorSpan(),
        _features.AsReadOnlyTensorSpan(), _weights, _matrix, _product);
}
