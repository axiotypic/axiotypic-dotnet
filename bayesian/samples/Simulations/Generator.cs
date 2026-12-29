// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Bayesian.Samples.Simulations;

// No model, prior sampler or likelihood code enters the generator.
internal static class Generator
{
    internal static Dataset Generate(Scenario scenario, ulong seed)
    {
        var random = new Philox(seed);
        return scenario switch
        {
            Scenario.Recovery => Counts(0.30, 12),
            Scenario.Weak => Counts(0.60, 2),
            Scenario.Calibration => Counts(Prior(random), 4),
            _ => Tutoring(random, scenario is Scenario.TargetedStraight or Scenario.TargetedCurved,
                scenario is Scenario.RandomCurved or Scenario.TargetedCurved)
        };

        Dataset Counts(double truth, int trials)
        {
            var successes = 0;
            for (var i = 0; i < trials; i++)
            {
                if (random.NextDouble() < truth)
                {
                    successes++;
                }
            }

            return new(truth, [successes], [trials]);
        }
    }

    private static double Prior(Philox random)
    {
        // The second smallest of seven uniforms has the Beta(2, 6) distribution.
        Span<double> values = stackalloc double[7];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = random.NextDouble();
        }

        values.Sort();
        return values[1];
    }

    internal static Dataset Tutoring(Philox random, bool targeted, bool curved, int perGroup = 60)
    {
        // For each level of prior attainment, store untreated then tutored students.
        double[] rates = [0.20, 0.40, Middle(0.20, 0.70), Middle(0.40, 0.80), 0.70, 0.80];
        var successes = new int[6];
        var trials = new int[6];
        var gain = 0.0;
        for (var group = 0; group < 3; group++)
        {
            var assignment = targeted ? 0.8 - (0.3 * group) : 0.5;
            var first = 2 * group;
            gain += (rates[first + 1] - rates[first]) / 3;
            for (var i = 0; i < perGroup; i++)
            {
                var cell = first + (random.NextDouble() < assignment ? 1 : 0);
                trials[cell]++;
                if (random.NextDouble() < rates[cell])
                {
                    successes[cell]++;
                }
            }
        }

        return new(gain, [.. successes], [.. trials], [.. rates],
            trials.Contains(0) ? "Empty tutoring cell" : null);

        double Middle(double low, double high)
        {
            var odds = Math.Sqrt(low * high / ((1 - low) * (1 - high))) * Math.Exp(curved ? 1.5 : 0);
            return odds / (1 + odds);
        }
    }
}
