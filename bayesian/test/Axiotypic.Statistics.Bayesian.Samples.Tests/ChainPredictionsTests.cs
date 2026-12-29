// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Xml.Linq;

namespace Axiotypic.Statistics.Bayesian.Samples;

[Trait("Tier", "Functional")]
public sealed class ChainPredictionsTests
{
    [Fact]
    public async Task BothLanguagesLocateTheSameDivergenceInTheTableAndTheFigure()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var csharp = await Run("ChainPredictions.cs");
            var fsharp = await Run("ChainPredictions.fsx");
            Assert.Equal(csharp.Table, fsharp.Table);
            Assert.Equal(csharp.Svg, fsharp.Svg);

            var lines = csharp.Table.Split('\n');
            Assert.StartsWith("Expected response next[0] ", lines[0], StringComparison.Ordinal);
            var rows = new SampleTable(lines, "Chain").Rows;
            // The second chain shifts every level by ten. The expected response is twice the level plus one.
            int[] levels = [0, 2, 1, 4, 3, 6, 5, 7];
            Assert.Equal(2 * levels.Length, rows.Count);
            for (var chain = 0; chain < 2; chain++)
            {
                for (var draw = 0; draw < levels.Length; draw++)
                {
                    var response = 2 * (levels[draw] + 10 * chain) + 1;
                    var row = rows[chain * levels.Length + draw];
                    Assert.Equal($"{chain}", row["Chain"]);
                    Assert.Equal($"{draw}", row["Retained draw"]);
                    Assert.Equal($"{response}", row["Expected response"]);
                    Assert.Equal((chain, draw) == (1, 3) ? "yes" : "no", row["Diverged"]);
                    Assert.Equal("unavailable", row["Energy"]);
                    Assert.Equal("unavailable", row["Termination"]);
                }
            }

            Assert.Contains("The sampling check did not pass. It found 7 problems, and 2 checks could not run.", lines);
            var warnings = lines.Where(line => line.StartsWith("Warning: ", StringComparison.Ordinal)).ToArray();
            Assert.Equal(9, warnings.Length);
            Assert.Contains(warnings, line => line.StartsWith("Warning: Chain 1: divergences 1 (maximum 0).", StringComparison.Ordinal));
            Assert.Contains(warnings, line => line.StartsWith("Warning: next[0]: rank R-hat ", StringComparison.Ordinal));
            Assert.Contains(warnings, line => line.StartsWith("Warning: The check of depth limit hits could not run.", StringComparison.Ordinal));
            Assert.Contains(warnings, line => line.StartsWith("Warning: The check of E-BFMI could not run.", StringComparison.Ordinal));
            var svg = XDocument.Parse(csharp.Svg).Root!;
            var ns = svg.Name.Namespace;
            Assert.Equal("Expected response by chain", svg.Element(ns + "title")!.Value);
            var description = svg.Element(ns + "desc")!.Value;
            Assert.Contains("Chain 1 diverged at draw 3, where next[0] was 29.", description, StringComparison.Ordinal);
            Assert.Contains("7 warnings", description, StringComparison.Ordinal);
            Assert.Contains("E-BFMI unavailable", description, StringComparison.Ordinal);
            Assert.Contains("Sampling checks did not pass.", description, StringComparison.Ordinal);

            async Task<(string Table, string Svg)> Run(string sample)
            {
                var directory = Path.Combine(root.FullName, Path.GetExtension(sample)[1..]);
                var result = await SampleProgram.RunSampleAsync(sample, SampleProgram.DefaultLimit, directory);
                result.EnsureSuccess();
                var path = Path.Combine(directory, "ChainPredictions.svg");
                return (result.StandardOutput, await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
            }
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
