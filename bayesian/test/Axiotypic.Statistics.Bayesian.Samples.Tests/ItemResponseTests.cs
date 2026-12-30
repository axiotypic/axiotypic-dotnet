// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;

namespace Axiotypic.Statistics.Bayesian.Samples;

// Each program fits four chains and scores the draws in parallel. Run it apart from other CPU-intensive samples.
[Collection(nameof(ItemResponseTests))]
[CollectionDefinition(nameof(ItemResponseTests), DisableParallelization = true)]
[Trait("Tier", "Functional")]
public sealed class ItemResponseTests
{
    [Fact]
    public async Task BothLanguagesFindTheTrueValuesAndTheCopiedPair()
    {
        // The C# sample reached the five-minute limit during a full Windows x64 test run.
        var limit = TimeSpan.FromMinutes(10);
        var lines = await TimedOutputAsync("ItemResponse.cs");
        Assert.Equal(lines, await TimedOutputAsync("ItemResponse.fsx"));
        Assert.Contains("Every check passed: True", lines);

        // The limits on the average standard deviation stop estimates that have learned nothing from passing. The priors
        // have standard deviations of about 0.6 for discrimination, 2 for difficulty and 1 for ability.
        CheckEstimates("How well does each word separate children?", "Word", 15, 0.4);
        CheckEstimates("How hard is each word?", "Word", 15, 0.4);
        CheckEstimates("How able are the first five children?", "Child", 5, 0.6);

        var scores = new SampleTable(lines, "Method");
        var fitted = scores.Number("Fitted ability", "Log score");
        var averaged = scores.Number("Average over ability", "Log score");
        var truth = SampleTable.Value(lines, "Log score of the true values: ");
        Assert.True(scores.Number("Fitted ability", "Warnings") > 100);
        Assert.Equal("0", scores["Average over ability", "Warnings"]);

        // The 30 values of the words cost about half a unit each, so a sound score is about 15 below the truth. Half of
        // a chi-squared value with 30 degrees of freedom has a standard deviation of 3.9.
        Assert.InRange(averaged, truth - 15 - (4 * 3.9), truth - 15 + (4 * 3.9));
        Assert.True(fitted > truth);

        // The answers for "ship" copy those for "boat". The rest of the 105 pairs follow the model.
        var pairs = new SampleTable(lines, "Pair");
        Assert.Contains("Pairs: 105", lines);
        Assert.Equal("boat, ship", pairs.Labels.First());
        Assert.True(pairs.Number("boat, ship", "Share at least as large") < 0.001);
        Assert.InRange(SampleTable.Value(lines, "Pairs with a share below 0.01: "), 1, 6);

        async Task<string[]> TimedOutputAsync(string name)
        {
            var start = Stopwatch.GetTimestamp();
            try
            {
                return await SampleProgram.OutputAsync(name, limit);
            }
            finally
            {
                // The CI test command shows console output but hides xUnit output for passing tests.
                var elapsed = Stopwatch.GetElapsedTime(start);
                Console.WriteLine(FormattableString.Invariant($"{name} took {elapsed.TotalSeconds:F3} seconds."));
            }
        }

        void CheckEstimates(string heading, string firstColumn, int count, double limit)
        {
            var table = new SampleTable(SampleTable.Section(lines, heading), firstColumn);
            Assert.Equal(count, table.Rows.Count);
            Assert.InRange(table.Labels.Average(label => table.Number(label, "SD")), 0.01, limit);
            foreach (var label in table.Labels)
            {
                var deviation = table.Number(label, "SD");
                Assert.Equal(table.Number(label, "True value"), table.Number(label, "Mean"), (4 * deviation) + 0.01);
            }
        }
    }
}
