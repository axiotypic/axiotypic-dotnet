// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Samples;

/// <summary>Check both staged programs against the independent Workflow scores. The gallery tests check the figures.</summary>
[Trait("Tier", "Functional")]
public sealed class BatchPlotsTests
{
    [Fact]
    public async Task BothStagedProgramsWriteTheSameTablesAndFigures()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var csharp = await Run("BatchPlots.cs");
            Assert.Equal(["balanced-count.svg", "balanced-process.svg", "balanced.csv", "original-count.svg",
                "original-process.svg", "original.csv"], csharp.Keys);
            Assert.Equal(csharp, await Run("BatchPlots.fsx"));
            CheckScores(csharp["original.csv"], WorkflowReferenceTests.Separate, 0.30);
            CheckScores(csharp["balanced.csv"], WorkflowReferenceTests.Balanced, 0.60);

            async Task<SortedDictionary<string, string>> Run(string sample)
            {
                var directory = Path.Combine(root.FullName, Path.GetExtension(sample)[1..]);
                var result = await SampleProgram.RunSampleAsync(sample, SampleProgram.DefaultLimit, directory);
                result.EnsureSuccess();
                var files = new SortedDictionary<string, string>(StringComparer.Ordinal);
                foreach (var path in Directory.EnumerateFiles(directory))
                {
                    files.Add(Path.GetFileName(path), await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
                }

                return files;
            }
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    private static void CheckScores(string csv, double separate, double tolerance)
    {
        var table = csv.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Assert.Equal("batch,process,successes,varying,separate,difference,varying_k,separate_k", table[0]);
        Assert.Equal(21, table.Length);
        var total = table.Skip(1).Sum(row => SampleEstimate.Number(row.Split(',')[5]));
        Assert.Equal(separate - WorkflowReferenceTests.Varying, total, tolerance);
    }
}
