// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.Statistics;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

[MemoryDiagnoser]
public class ChiSquaredTestBenchmarks
{
    private long[] _counts = [];
    private double[] _expected = [];
    private NumericMatrix<long> _ordinary;
    private NumericMatrix<long> _large;
    private ulong[] _unsigned = [];
    private double[] _upper = [];

    [Params(2, 64)]
    public int Size { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        long[] cells = Size == 2
            ? [8, 10, 10, 8]
            : Enumerable.Range(0, Size * Size).Select(i => 8L + (i % 31)).ToArray();
        _ordinary = new NumericMatrix<long>(cells, Size, Size);
        _counts = Array.ConvertAll(cells, x => (1L << 60) + x);
        _large = new NumericMatrix<long>(_counts, Size, Size);
        _expected = Enumerable.Repeat(Math.ScaleB(1, 60), cells.Length).ToArray();
        _unsigned = Array.ConvertAll(cells, x => ulong.MaxValue - (ulong)x);
        _upper = Enumerable.Repeat(Math.ScaleB(1, 64), cells.Length).ToArray();
    }

    [Benchmark]
    public ChiSquaredTestResult OrdinaryIndependence() => ChiSquaredTest.Independence(_ordinary);

    [Benchmark]
    public ChiSquaredTestResult LargeIndependence() => ChiSquaredTest.Independence(_large);

    [Benchmark]
    public ChiSquaredTestResult EqualGoodnessOfFit() => ChiSquaredTest.GoodnessOfFit(_counts);

    [Benchmark]
    public ChiSquaredTestResult LargeGoodnessOfFit() => ChiSquaredTest.GoodnessOfFit(_counts, _expected);

    [Benchmark]
    public ChiSquaredTestResult UnsignedGoodnessOfFit() => ChiSquaredTest.GoodnessOfFit(_unsigned, _upper);
}
