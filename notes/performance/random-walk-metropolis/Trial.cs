// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Sampling;

namespace MetropolisTrial;

internal sealed record Trial(string Name, LogDensity Target, double Scale, double[][] Starts)
{
    internal const int Warmup = 5000;
    internal const int Draws = 50000;

    private static readonly double[][] s_normalStarts = [[-1.5], [0], [1.5], [3]];
    internal static readonly Trial Normal = new("normal", Targets.Normal, 1.2, s_normalStarts);
    internal static readonly Trial Small = Normal with { Name = "small", Scale = 0.01 };
    internal static readonly Trial Large = Normal with { Name = "large", Scale = 12 };
    internal static readonly Trial Correlated = new("correlated", Targets.Correlated, 0.7,
        [[-2, -2], [-1, 1], [1, -1], [2, 2]]);
    internal static readonly Trial Bounded = new("bounded", Targets.LogitBeta, 1.8, [[-4], [-2], [0], [2]]);
    internal static readonly Trial Separated = new("separated", Targets.Separated, 1.2, [[-9], [-7], [7], [9]]);
    internal static readonly Trial Simulator = new("simulator", Targets.Depletion, 0.25, [[0.1], [0.3], [0.6], [0.9]]);

    internal Fit Sample(ulong seed, CancellationToken token)
    {
        var chains = new Walk[Starts.Length];
        for (var i = 0; i < chains.Length; i++)
        {
            chains[i] = Walk.Run(Target, Starts[i], Scale, Warmup, Draws, seed, (uint)i, token);
        }

        var first = Array.ConvertAll(chains, chain => chain.Coordinates[0]);
        var second = Starts[0].Length == 2 ? Array.ConvertAll(chains, chain => chain.Coordinates[1]) : null;
        return new Fit(first, second, (double)chains.Sum(c => c.Accepted) / (chains.Length * Draws),
            chains.Sum(c => c.Outside), 0, 0);
    }

    // Use the same normal log density and dispersed starts. Provide its exact derivative only to NUTS.
    internal static Fit Nuts(ulong seed, CancellationToken token)
    {
        var chains = new double[s_normalStarts.Length][];
        var acceptance = 0.0;
        var divergences = 0;
        var depthHits = 0;
        for (var i = 0; i < chains.Length; i++)
        {
            var rng = new Philox(seed, (uint)i);
            var integrator = new LeapfrogIntegrator(new NormalGradient());
            var start = integrator.CreateState(s_normalStarts[i], [0]);
            var warm = NutsWarmup.RunAdaptive(start, rng, Warmup, cancellationToken: token);
            var state = warm.State;
            var values = chains[i] = new double[Draws];
            for (var j = 0; j < values.Length; j++)
            {
                var step = warm.Trajectory.Transition(state, rng, token);
                state = step.State;
                values[j] = state.Position[0];
                acceptance += step.MeanAcceptance;
                divergences += step.Termination == NutsTermination.Divergence ? 1 : 0;
                depthHits += step.Termination == NutsTermination.MaximumDepth ? 1 : 0;
            }
        }

        return new Fit(chains, null, acceptance / (chains.Length * Draws), 0, divergences, depthHits);
    }

    private sealed class NormalGradient : ILogDensity
    {
        public int CoordinateCount => 1;

        public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient)
        {
            gradient[0] = 3 - 4 * position[0];
            return Targets.Normal(position);
        }
    }
}

internal sealed record Fit(double[][] First, double[][]? Second, double Acceptance, int Outside,
    int Divergences, int DepthHits)
{
    // Report the bounded quantity in its original units. This transformation is outside the sampling timer.
    internal double[][] Probabilities() => Array.ConvertAll(First, row => Array.ConvertAll(row, Targets.Probability));

    internal double Correlation()
    {
        var second = Second ?? throw new InvalidOperationException("Expected a pair of coordinates.");
        var x = First.Average(row => row.Average());
        var y = second.Average(row => row.Average());
        double xx = 0, yy = 0, xy = 0;
        for (var i = 0; i < First.Length; i++)
        {
            for (var j = 0; j < First[i].Length; j++)
            {
                var a = First[i][j] - x;
                var b = second[i][j] - y;
                xx += a * a;
                yy += b * b;
                xy += a * b;
            }
        }

        return xy / Math.Sqrt(xx * yy);
    }
}

internal sealed record Estimate(double Mean, double Variance, RankDiagnostics Ranks)
{
    internal static Estimate From(double[][] values)
    {
        var mean = values.Average(row => row.Average());
        var variance = values.Average(row => row.Average(x => (x - mean) * (x - mean)));
        return new Estimate(mean, variance, ChainDiagnostics.EvaluateRanks(values));
    }
}
