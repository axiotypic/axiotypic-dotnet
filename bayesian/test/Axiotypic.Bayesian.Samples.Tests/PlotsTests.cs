// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian.Samples;

/// <summary>The gallery tests check what the files say. This checks that both staged programs find their data.</summary>
[Trait("Tier", "Functional")]
public sealed class PlotsTests
{
    [Fact]
    public async Task BothStagedProgramsWriteTheSameTablesAndFigures()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var csharp = await Run("Plots.cs");
            Assert.Equal(["balanced-count.svg", "balanced-process.svg", "balanced.csv", "original-count.svg",
                "original-process.svg", "original.csv"], csharp.Keys);
            Assert.Equal(csharp, await Run("Plots.fsx"));

            async Task<SortedDictionary<string, string>> Run(string sample)
            {
                var directory = Path.Combine(root.FullName, Path.GetExtension(sample)[1..]);
                var result = await SampleProgram.RunSampleAsync(sample, TimeSpan.FromMinutes(2), directory);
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
}
