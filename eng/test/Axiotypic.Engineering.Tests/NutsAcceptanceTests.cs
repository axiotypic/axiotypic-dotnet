// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using NutsAcceptance;

namespace Axiotypic.Engineering.Tests;

public sealed class NutsAcceptanceTests
{
    [Fact]
    public void EachTargetAppearsTwiceInEveryPositionAcrossSixSeeds()
    {
        for (var order = 0; order < 3; order++)
        {
            var targets = Enumerable.Range(1, 6).Select(seed => Experiment.Target(seed, order));
            Assert.Equal([0.8, 0.8, 0.9, 0.9, 0.95, 0.95], targets.Order());
        }
    }

    [Fact]
    public void TheComparisonIncludesWarmupAndKeepsFailedPairs()
    {
        var summary = Results.Summarize(OneSeed()).ToArray();
        Assert.Equal(37, summary.Length);
        var fields = summary[0].Split(',').Zip(summary[2].Split(',')).ToDictionary(p => p.First, p => p.Second);
        Assert.Equal("0.9", fields["target"]);
        Assert.Equal("1", fields["cleanGain"]);
        Assert.Equal("0", fields["cleanPairs"]);
        Assert.Equal("1", fields["strictFits"]);
        // Same ESS, but 300 evaluations including warm-up versus 200 for the baseline.
        Assert.Equal(1.5, double.Parse(fields["evalRatio"], CultureInfo.InvariantCulture), 12);
        Assert.Equal(2.0 / 3, double.Parse(fields["bulkEff"], CultureInfo.InvariantCulture), 12);
    }

    [Fact]
    public void DuplicateFitsCannotReplaceMissingPairs()
    {
        var rows = OneSeed().ToArray();
        rows[2] = rows[1];
        Assert.Throws<InvalidDataException>(() => Results.Summarize(rows).ToArray());
    }

    private static IEnumerable<string> OneSeed()
    {
        yield return Experiment.Header;
        foreach (var name in new[] { "groups", "schools", "saturation", "sigmoid", "banana", "growth" })
        {
            foreach (var warmup in new[] { 500, 1000 })
            {
                var prefix = FormattableString.Invariant($"{name},2,{warmup}");
                yield return prefix + ",0.8,1,0,50,1,100,100,0,0,1,0,0.9,0.2,1,1,400,400,0,0,1,1,1";
                yield return prefix + ",0.9,1,1,50,1,200,100,0,0,0,0,0.9,0.2,1,1,400,400,0,0,1,1,1";
                yield return prefix + ",0.95,1,2,50,1,300,100,0,0,0,0,0.9,0.2,1,1,400,400,0,0,1,1,1";
            }
        }
    }
}
