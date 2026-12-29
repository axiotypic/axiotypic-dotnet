// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Bayesian;

namespace Axiotypic.Engineering.Tests;

public class TutoringExampleTests
{
    [Fact]
    public void BothFitsGiveEachAttainmentGroupHalfTheWeight()
    {
        // A short chain suffices because the check uses the coefficients from each draw.
        var options = new NutsOptions(8128) { Chains = 1, Warmup = 20, Draws = 8 };
        TestContext.Current.TestOutputHelper?.WriteLine($"Seed {options.Seed}.");
        var example = TutoringExample.Run(options, TestContext.Current.CancellationToken);

        Assert.Equal(0.15, example.Difference, 1e-8);
        for (var i = 0; i < options.Draws; i++)
        {
            var draw = example.Posterior.GetDraw(0, i);
            var intercept = draw["beta", 0];
            var tutoring = draw["beta", 1];
            var prior = draw["beta", 2];
            var interaction = draw["beta", 3];
            var lower = Probability(intercept + tutoring) - Probability(intercept);
            var higher = Probability(intercept + tutoring + prior + interaction) - Probability(intercept + prior);

            Assert.Equal((lower + higher) / 2, draw["difference"], 1e-12);
        }
    }

    private static double Probability(double logOdds) => 1 / (1 + Math.Exp(-logOdds));
}
