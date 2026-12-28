// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.Integration;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

[MemoryDiagnoser]
public class FunctionIntegrationBenchmarks
{
    private readonly Func<double, double> _sine = Math.Sin;
    private readonly Func<double, double> _peak = x => 1 / (1 + 10000 * (x - 0.37) * (x - 0.37));
    private readonly Func<double, double> _gaussian = x => Math.Exp(-x * x);
    private readonly Func<double, double> _singular = x => 1 / Math.Sqrt(x - 1);
    private readonly Func<double, double> _logistic = x => 1 / (1 + Math.Exp(-x));

    [GlobalSetup]
    public void Setup()
    {
        var smooth = Smooth();
        var peak = Peak();
        var infinite = Infinite();
        var singular = Singular();
        if (!smooth.Converged || !peak.Converged || !infinite.Converged || !singular.Converged)
        {
            throw new InvalidOperationException("The adaptive integrals must converge.");
        }

        BenchmarkCheck.Near(2, smooth.Value, 1e-10);
        BenchmarkCheck.Near(2, GaussLegendre(), 1e-12);
        BenchmarkCheck.Near(2, PairedGaussLegendre().Value, 1e-12);
        BenchmarkCheck.Near(0.5, GaussHermite(), 1e-15);
        BenchmarkCheck.Near(2, Trapezoid().Value, 5e-4);
        BenchmarkCheck.Near(2, Simpson().Value, 1e-7);
        BenchmarkCheck.Near((Math.Atan(37) + Math.Atan(63)) / 100, peak.Value, 1e-10);
        BenchmarkCheck.Near(Math.Sqrt(Math.PI), infinite.Value, 1e-10);
        BenchmarkCheck.Near(2, singular.Value, 1e-10);
    }

    [Benchmark]
    public QuadratureEstimate Trapezoid() => Integrate.Trapezoid(_sine, 0, Math.PI);

    [Benchmark]
    public QuadratureEstimate Simpson() => Integrate.Simpson(_sine, 0, Math.PI);

    [Benchmark]
    public double GaussLegendre() => Integrate.GaussLegendre(_sine, 0, Math.PI);

    [Benchmark]
    public QuadratureEstimate PairedGaussLegendre() => Integrate.EstimateGaussLegendre(_sine, 0, Math.PI);

    [Benchmark]
    public double GaussHermite() => Integrate.GaussHermite(_logistic, 0, 2);

    [Benchmark]
    public IntegrationResult Smooth() => Integrate.GaussKronrod(_sine, 0, Math.PI);

    [Benchmark]
    public IntegrationResult Peak() => Integrate.GaussKronrod(_peak, 0, 1);

    [Benchmark]
    public IntegrationResult Infinite() =>
        Integrate.GaussKronrod(_gaussian, double.NegativeInfinity, double.PositiveInfinity);

    [Benchmark]
    public IntegrationResult Singular() => Integrate.GaussKronrod(_singular, 1, 2);
}
