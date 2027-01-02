// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Bayesian.Samples;

internal readonly record struct ResponseDraw(JointDraw Source, double Weight, double M, double D);

internal static class Scenario
{
    public const double SigmaM = 1;
    public const double SigmaD = 0.5;

    // A draw with zero weight can have missing values.
    public static double MeanD(ResponseDraw[] rows) => rows.Where(row => row.Weight > 0).Sum(row => row.Weight * row.D);

    public static ResponseDraw[] Simulate(ParameterDraws fit, double input, int seed, double? fixedM = null)
    {
        // Separate streams keep the outcome noise the same even when we skip the mediator.
        var mediatorNoise = new Philox(seed, 0);
        var outcomeNoise = new Philox(seed, 1);
        var weights = fit.ToWeightArray();
        var rows = new ResponseDraw[weights.Length];
        for (var i = 0; i < rows.Length; i++)
        {
            // Weights are in chain-major order. Read all five coefficients from that same row.
            var p = fit.GetDraw(i / fit.DrawsPerChain, i % fit.DrawsPerChain);
            var m = fixedM ?? (p["a"] + (p["b"] * input) + (SigmaM * NormalDistribution.Standard.Sample(mediatorNoise)));
            var d = p["c"] + (p["d"] * input) + (p["e"] * m) + (SigmaD * NormalDistribution.Standard.Sample(outcomeNoise));
            rows[i] = new ResponseDraw(p, weights[i], m, d);
        }

        return rows;
    }
}
