// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Benchmarking.Suite;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Numerics.SignalProcessing;

namespace Axiotypic.Numerics.SciPyComparison;

/// <summary>Transforms complex numbers. The large length is not a power of 2.</summary>
internal sealed class FourierCase : Case
{
    internal override string Name => "fourier";

    internal override string Unit => "values";

    internal override int[] Sizes => [1_024, 100_000];

    internal override double Tolerance => 1e-13;

    internal override Dictionary<string, double[]> Inputs(int size)
    {
        var rng = new Pcg64Dxsm(5127);
        var (real, imaginary) = (new double[size], new double[size]);
        rng.Fill(real);
        rng.Fill(imaginary);
        return new() { ["real"] = real, ["imaginary"] = imaginary };
    }

    internal override Calculation Prepare(int size, Dictionary<string, double[]> inputs, int threads)
    {
        Complex[] signal = [.. inputs["real"].Zip(inputs["imaginary"], (re, im) => new Complex(re, im))];
        // SciPy keeps the plans of recent lengths, so a repeated call reuses one there too.
        var plan = FourierPlan.Create(size);
        return Calculation.Of(() => plan.Forward(signal),
            spectrum => [.. spectrum.Select(z => z.Real), .. spectrum.Select(z => z.Imaginary)]);
    }
}
