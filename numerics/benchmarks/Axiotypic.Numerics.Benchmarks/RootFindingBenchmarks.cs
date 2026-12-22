// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.Optimization;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

[MemoryDiagnoser]
public class RootFindingBenchmarks
{
    private readonly Func<double, double> _quadratic = static x => x * x - 2;
    private readonly Func<double, double> _fixedPoint = static x => Math.Cos(x) - x;
    private readonly Func<double, double> _flatRoot = static x =>
    {
        var offset = x - 1.0 / 3;
        return offset * offset * offset;
    };

    [GlobalSetup]
    public void Setup()
    {
        if (!BrentQuadratic().Converged || !BisectionQuadratic().Converged ||
            !BrentFixedPoint().Converged || !BisectionFixedPoint().Converged ||
            !BrentFlatRoot().Converged || !BisectionFlatRoot().Converged)
        {
            throw new InvalidOperationException("All root searches must converge before timing.");
        }
    }

    [Benchmark]
    public ScalarSolverResult BrentQuadratic() => RootFinding.Brent(_quadratic, 1, 2);

    [Benchmark]
    public ScalarSolverResult BisectionQuadratic() => RootFinding.Bisection(_quadratic, 1, 2);

    [Benchmark]
    public ScalarSolverResult BrentFixedPoint() => RootFinding.Brent(_fixedPoint, 0, 1);

    [Benchmark]
    public ScalarSolverResult BisectionFixedPoint() => RootFinding.Bisection(_fixedPoint, 0, 1);

    [Benchmark]
    public ScalarSolverResult BrentFlatRoot() => RootFinding.Brent(_flatRoot, 0, 1);

    [Benchmark]
    public ScalarSolverResult BisectionFlatRoot() => RootFinding.Bisection(_flatRoot, 0, 1);
}
