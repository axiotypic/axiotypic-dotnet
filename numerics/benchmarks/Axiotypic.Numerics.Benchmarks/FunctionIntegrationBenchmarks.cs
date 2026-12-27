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
        if (!smooth.Converged || !peak.Converged || !infinite.Converged || !singular.Converged ||
            Math.Abs(smooth.Value - 2) > 1e-10 || Math.Abs(GaussLegendre() - 2) > 1e-12 ||
            Math.Abs(PairedGaussLegendre().Value - 2) > 1e-12 || Math.Abs(GaussHermite() - 0.5) > 1e-15 ||
            Math.Abs(Trapezoid().Value - 2) > 5e-4 || Math.Abs(Simpson().Value - 2) > 1e-7 ||
            Math.Abs(peak.Value - (Math.Atan(37) + Math.Atan(63)) / 100) > 1e-10 ||
            Math.Abs(infinite.Value - Math.Sqrt(Math.PI)) > 1e-10 || Math.Abs(singular.Value - 2) > 1e-10)
        {
            throw new InvalidOperationException("The quadrature rules must match their analytical integrals.");
        }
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
