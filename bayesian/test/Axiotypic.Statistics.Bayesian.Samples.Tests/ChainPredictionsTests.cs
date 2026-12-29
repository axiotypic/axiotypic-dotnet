// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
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
            var rows = lines.Skip(2).TakeWhile(line => line.Length != 0).ToArray();
            // The second chain shifts every level by ten. The expected response is twice the level plus one.
            int[] levels = [0, 2, 1, 4, 3, 6, 5, 7];
            Assert.Equal(2 * levels.Length, rows.Length);
            for (var chain = 0; chain < 2; chain++)
            {
                for (var draw = 0; draw < levels.Length; draw++)
                {
                    var response = 2 * (levels[draw] + 10 * chain) + 1;
                    var flag = (chain, draw) == (1, 3) ? "yes" : "no";
                    // Each chain has several draws. Read just this transition under the original headings.
                    var table = new SampleTable([lines[0], lines[1], rows[chain * levels.Length + draw]], "Chain");
                    var label = chain.ToString(CultureInfo.InvariantCulture);
                    Assert.Equal(draw, table.Number(label, "Retained draw"));
                    Assert.Equal(response, table.Number(label, "Expected response (next[0])"));
                    Assert.Equal(flag, table[label, "Diverged"]);
                    Assert.Equal("unavailable", table[label, "Energy"]);
                    Assert.Equal("unavailable", table[label, "Termination"]);
                }
            }

            Assert.Contains("It found 7 problems, and 2 checks could not run.", csharp.Table, StringComparison.Ordinal);
            var warnings = lines.Where(line => line.StartsWith("Warning: ", StringComparison.Ordinal)).ToArray();
            Assert.Equal(9, warnings.Length);
            Assert.Contains(warnings, line => line.Contains("Chain 1: divergences 1 (maximum 0)", StringComparison.Ordinal));
            foreach (var name in new[] { "level", "next[0]" })
            {
                foreach (var diagnostic in new[] { "rank R-hat", "bulk ESS", "tail ESS" })
                {
                    Assert.Contains(warnings, line => line.Contains($"{name}: {diagnostic}", StringComparison.Ordinal));
                }
            }

            Assert.Contains(warnings, line => line.Contains("depth limit hits could not run", StringComparison.Ordinal)
                && line.Contains("why each trajectory stopped", StringComparison.Ordinal));
            Assert.Contains(warnings, line => line.Contains("E-BFMI could not run", StringComparison.Ordinal)
                && line.Contains("energy of each draw", StringComparison.Ordinal));
            using var image = new MemoryStream(csharp.Svg);
            var svg = XDocument.Load(image).Root!;
            var ns = svg.Name.Namespace;
            Assert.Equal("Expected response by chain", svg.Element(ns + "title")!.Value);
            var description = svg.Element(ns + "desc")!.Value;
            Assert.Contains("Chain 1 diverged at draw 3, where next[0] was 29.", description, StringComparison.Ordinal);
            Assert.Contains("7 warnings", description, StringComparison.Ordinal);
            Assert.Contains("E-BFMI unavailable", description, StringComparison.Ordinal);
            Assert.Contains("Sampling checks did not pass.", description, StringComparison.Ordinal);

            async Task<(string Table, byte[] Svg)> Run(string sample)
            {
                var directory = Path.Combine(root.FullName, Path.GetExtension(sample)[1..]);
                var result = await SampleProgram.RunSampleAsync(sample, SampleProgram.DefaultLimit, directory);
                result.EnsureSuccess();
                var path = Path.Combine(directory, "ChainPredictions.svg");
                return (result.StandardOutput, await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
            }
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
