// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Holds the limit for comparing splits on categories with LightGBM. See <c>ReferenceValues/README.md</c>.</summary>
public sealed class CategorySplitReferenceTests
{
    // Set before the first comparison: how far our mean held-out log loss over the seeds can be above that of LightGBM, as a
    // share of it. Do not change either number after a comparison.
    private const double LogLossMargin = 0.01;
    private const int LeastSeeds = 20;

    // The means of these scores are easy to check by hand. The limit for a peer mean of 0.5 is 0.505.
    [Theory]
    [InlineData(20, 0.5, true)]
    [InlineData(20, 0.4, true)]
    [InlineData(20, 0.50499, true)]
    [InlineData(20, 0.50501, false)]
    [InlineData(20, double.NaN, false)]
    [InlineData(19, 0.4, false)]
    public void TheMeanLogLossCanBeAtMostOnePercentAboveThatOfLightGbm(int seeds, double mean, bool passes)
    {
        // The scores of single seeds can be further apart. Only the means count.
        double[] ours = [.. Enumerable.Range(0, seeds).Select(seed => mean + (seed == 0 ? 0.1 : seed == 1 ? -0.1 : 0))];
        double[] peer = [.. Enumerable.Repeat(0.5, seeds)];
        Assert.Equal(passes, IsCloseEnough(ours, peer));
    }

    // Each array has one held-out log loss for each seed.
    internal static bool IsCloseEnough(double[] ours, double[] peer) =>
        ours.Length >= LeastSeeds && ours.Length == peer.Length && ours.Average() <= peer.Average() * (1 + LogLossMargin);
}
