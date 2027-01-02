// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;

namespace Axiotypic.Statistics.Bayesian.Stan;

// Runs our sampler on log densities that Stan calculates, and compares the draws with reference draws that posteriordb
// published. Only the sampler and the code around it are ours. The posteriors, the seed, the depth limits and the rules in
// PosteriorComparison were fixed before the first comparison. If a check fails, look for the cause. Another seed would hide
// it.
[Trait("Tier", "Functional")]
public sealed class StanPosteriorTests(StanPrograms programs) : IClassFixture<StanPrograms>
{
    private const ulong Seed = 20270101;

    public static TheoryData<string> Names => [.. StanPosteriors.All.Select(posterior => posterior.Name)];

    [Theory(Skip = StanPrograms.SkipReason, SkipType = typeof(StanPrograms), SkipUnless = nameof(StanPrograms.IsAvailable))]
    [MemberData(nameof(Names))]
    public void DrawsMatchThePublishedPosterior(string name)
    {
        var result = Run(name);
        Assert.True(result.Sampled, result.Report);
        Assert.True(result.Matches, result.Report);
    }

    // The factor turns the half-Cauchy prior of tau from a scale of 5 to one of 2.5, as in PublishedPosteriorTests. The last
    // coordinate is the logarithm of tau.
    [Fact(Skip = StanPrograms.SkipReason, SkipType = typeof(StanPrograms), SkipUnless = nameof(StanPrograms.IsAvailable))]
    public void AnExtraFactorFails()
    {
        var result = Run(StanPosteriors.EightSchools, position =>
        {
            var tau = Functions.Exp(position[9]);
            return Functions.Log(1 + (tau * tau / 25)) - Functions.Log(1 + (tau * tau / 6.25));
        });
        Assert.True(result.Sampled, result.Report);
        Assert.False(result.Matches, result.Report);
    }

    [Fact(Skip = StanPrograms.SkipReason, SkipType = typeof(StanPrograms), SkipUnless = nameof(StanPrograms.IsAvailable))]
    public void APositionThatStanRejectsGivesNaN()
    {
        using var stan = StanPrograms.Load(StanPrograms.Rejecting, "{}");
        var gradient = new double[1];
        Assert.Equal(-0.125, stan.LogDensity([0.5], gradient));
        Assert.Equal(-0.5, gradient[0]);
        Assert.Equal(0, stan.Rejections);

        Assert.Equal(double.NaN, stan.LogDensity([1.5], gradient));
        Assert.Equal(1, stan.Rejections);
        Assert.Contains("x is 1.5", stan.LastRejection, StringComparison.Ordinal);

        // The sampler sees a density of zero there.
        Assert.Equal(double.NegativeInfinity, stan.ToModel().Compile().Evaluate([1.5], gradient));
    }

    private PosteriorComparison Run(string name, Func<Expr, Expr>? addFactor = null)
    {
        var options = PosteriorComparison.Options(Seed, StanPosteriors.All.Single(posterior => posterior.Name == name).MaxDepth);
        var clock = Stopwatch.StartNew();
        // Sample returns, or throws, only after every chain has stopped. The model is then free to go.
        using var stan = programs.Load(name);
        var posterior = stan.ToModel(addFactor).Sample(options, cancellationToken: TestContext.Current.CancellationToken);
        var time = clock.Elapsed;

        var reference = programs.Reference(name);
        var draws = Constrain(stan, posterior, reference.Parameters);
        var result = PosteriorComparison.Compare(reference, Seed, posterior, label => draws[label],
            PosteriorComparison.ThresholdFor(StanPosteriors.Comparisons), time);
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{result.Report}Stan rejected {stan.Rejections} positions. {stan.LastRejection}");
        return result;
    }

    /// <summary>Converts every draw with BridgeStan. Gives the draws of the named parameters for each chain.</summary>
    private static Dictionary<string, double[][]> Constrain(StanModel stan, Posterior posterior, IReadOnlyList<string> names)
    {
        var coordinates = Enumerable.Range(0, stan.Coordinates).Select(i => posterior["position"].ByChain(i)).ToArray();
        var chains = coordinates[0].Count;
        var count = coordinates[0][0].Length;
        // A program can have thousands of transformed parameters, so keep only what the reference lists.
        var kept = names.Select(name => (Index: stan.Parameters.IndexOf(name), Draws: NewChains())).ToArray();
        Assert.DoesNotContain(-1, kept.Select(parameter => parameter.Index));
        var position = new double[stan.Coordinates];
        var values = new double[stan.Parameters.Length];
        for (var chain = 0; chain < chains; chain++)
        {
            for (var draw = 0; draw < count; draw++)
            {
                for (var i = 0; i < position.Length; i++)
                {
                    position[i] = coordinates[i][chain][draw];
                }

                stan.Constrain(position, values);
                foreach (var (index, draws) in kept)
                {
                    draws[chain][draw] = values[index];
                }
            }
        }

        return names.Zip(kept).ToDictionary(pair => pair.First, pair => pair.Second.Draws);

        double[][] NewChains() => [.. Enumerable.Range(0, chains).Select(_ => new double[count])];
    }
}
