// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Statistics.Bayesian.Sampling;
using NutsAcceptance;

namespace Axiotypic.Statistics.Bayesian;

public sealed class TargetAcceptanceStudyTests
{
    [Theory]
    [InlineData(500)]
    [InlineData(1000)]
    public void RecordedFinalWindowMatchesTheProductionMassSchedule(int budget)
    {
        var mass = new MassAdaptation(1, budget);
        var last = 0;
        for (var i = 1; i <= budget; i++)
        {
            if (mass.Observe(i, [i]) is not null)
            {
                last = i;
            }
        }

        Assert.Equal(Experiment.FinalWindow, budget - last);
    }

    [Fact]
    public void QuadratureRecoversNormalMomentsAndBothQuantiles()
    {
        var expected = MarginalReference.Gaussian(-1, 2.25);
        var actual = MarginalReference.Integrate(s => -0.5 * Math.Pow((s + 1) / 1.5, 2));
        AssertClose(expected, actual);
    }

    [Fact]
    public void MarginalReferencesAgreeAfterDoublingResolutionAndExtendingBounds()
    {
        foreach (var id in Enumerable.Range(1, Dataset.Count))
        {
            var centered = Dataset.Create("centered", id);
            Assert.Equal(centered.Reference, Dataset.Create("noncentered", id).Reference);
            AssertClose(centered.Reference, Dataset.Create("centered", id, refine: true).Reference);
            AssertClose(Dataset.Create("curve", id).Reference, Dataset.Create("curve", id, refine: true).Reference);
        }
    }

    [Fact]
    public void DataVaryIndependentlyOfBalancedSamplingOrders()
    {
        foreach (var name in Dataset.Names)
        {
            var references = Enumerable.Range(1, Dataset.Count).Select(id => Dataset.Create(name, id).Reference);
            Assert.Equal(Dataset.Count, references.Distinct().Count());
        }

        var seeds = new HashSet<int>();
        foreach (var id in Enumerable.Range(1, Dataset.Count))
        {
            var orders = new HashSet<(double, double, double)>();
            foreach (var seed in Enumerable.Range(Dataset.FirstSeed(id), Dataset.Seeds))
            {
                Assert.True(seeds.Add(seed));
                var targets = Enumerable.Range(0, 3).Select(order => Experiment.Target(seed, order)).ToArray();
                Assert.Equal([0.8, 0.9, 0.95], targets.Order());
                Assert.True(orders.Add((targets[0], targets[1], targets[2])));
            }
        }
    }

    [Fact]
    public void PairedVariationSeparatesDatasetMeansFromSeedNoise()
    {
        var result = Review.Variation([[1, 3], [4, 8]]);
        Assert.Equal(4, result.Mean);
        Assert.Equal(Math.Sqrt(8), result.Between);
        Assert.Equal(Math.Sqrt(5), result.Within);
        Assert.Null(Review.Variation([[1, 3]]).Between);
    }

    [Fact]
    public void BothMomentsAndBothTailsMustPass()
    {
        var boundary = new Review.Accuracy(0, 5, 5, 0.01, 0.04);
        Assert.True(boundary.Pass);
        Assert.False((boundary with { MeanZ = 5.01 }).Pass);
        Assert.False((boundary with { SecondZ = 5.01 }).Pass);
        Assert.False((boundary with { Lower = 0 }).Pass);
        Assert.False((boundary with { Upper = 0.041 }).Pass);
    }

    [Fact]
    public void ReviewRequiresCompleteMatchedArmsAndKeepsFailedFits()
    {
        var datasets = Rows(false).ToArray();
        var growth = Rows(true).ToArray();
        var rows = Review.Summarize(datasets, growth).ToArray();
        Assert.Equal(37, rows.Length);
        var columns = rows[0].Split(',');
        var fields = columns.Zip(rows[1].Split(',')).ToDictionary(p => p.First, p => p.Second, StringComparer.Ordinal);
        Assert.Equal("36", fields["fits"]);
        Assert.Equal("30", fields["pass"]);
        Assert.Equal("36", fields["pass102"]);
        Assert.Equal("6", fields["onlyRhatCaught"]);
        Assert.Equal("30", fields["passingPairs"]);
        Assert.Equal("0", fields["costChange"]);
        Assert.Throws<InvalidDataException>(() => Review.Summarize(datasets[..^1], growth).ToArray());
        Assert.Throws<InvalidDataException>(() => Review.Summarize(datasets, [.. growth, growth[^1]]).ToArray());
        datasets[1] = datasets[1].Replace(",50,", ",40,", StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => Review.Summarize(datasets, growth).ToArray());
    }

    private static IEnumerable<string> Rows(bool growth)
    {
        yield return Experiment.Header + (growth ? "" : Dataset.Columns);
        foreach (var name in growth ? ["growth"] : Dataset.Names)
        {
            foreach (var id in Enumerable.Range(1, growth ? 1 : Dataset.Count))
            {
                var first = growth ? 7 : Dataset.FirstSeed(id);
                foreach (var seed in Enumerable.Range(first, growth ? 12 : Dataset.Seeds))
                {
                    foreach (var budget in new[] { 500, 1000 })
                    {
                        for (var order = 0; order < 3; order++)
                        {
                            var target = Experiment.Target(seed, order);
                            var fail = seed == first && target == 0.8;
                            var rhat = fail ? 1.011 : 1.01;
                            var row = string.Create(CultureInfo.InvariantCulture,
                                $"{name},2,{budget},{target},{seed},{order},50,1,10,20,0,0,0,0,0.9,1,0.3,{rhat},400,400,0,0,1,1,");
                            yield return growth ? row : row + $",{id},0,1,-2,2,0.1,0.1,{(fail ? "0" : "0.025")},0.025";
                        }
                    }
                }
            }
        }
    }

    private static void AssertClose(MarginalReference expected, MarginalReference actual)
    {
        Assert.InRange(Math.Abs(expected.Mean - actual.Mean), 0, 1e-9);
        Assert.InRange(Math.Abs(expected.Second - actual.Second), 0, 1e-9);
        Assert.InRange(Math.Abs(expected.Lower - actual.Lower), 0, 2e-6);
        Assert.InRange(Math.Abs(expected.Upper - actual.Upper), 0, 2e-6);
    }
}
