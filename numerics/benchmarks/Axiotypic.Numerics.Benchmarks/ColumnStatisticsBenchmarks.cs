// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Statistics;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

[MemoryDiagnoser]
public class ColumnStatisticsBenchmarks
{
    private double[] _data = [];

    [Params(64, 512, 4096)]
    public int Rows { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _data = new double[2 * Rows];
        double sumX = 0, sumY = 0, products = 0;
        for (var i = 0; i < Rows; i++)
        {
            var x = (31 * i % 67) - 14.0;
            var y = (0.02 * x * x) + (2 * Math.Sin(i));
            _data[2 * i] = x;
            _data[(2 * i) + 1] = y;
            sumX += x;
            sumY += y;
            products += x * y;
        }

        BenchmarkCheck.Near((products - (sumX * sumY / Rows)) / (Rows - 1), CovarianceMatrix(), 1e-10);
    }

    [Benchmark]
    public double CovarianceMatrix() =>
        ColumnStatistics.CovarianceMatrix(new ReadOnlyTensorSpan<double>(_data, [Rows, 2]))[0, 1];
}
