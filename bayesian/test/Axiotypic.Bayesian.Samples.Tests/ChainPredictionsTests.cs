// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Xml.Linq;

namespace Axiotypic.Bayesian.Samples;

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

            var rows = csharp.Table.Split('\n').Where(line => line.Length > 0 && char.IsAsciiDigit(line[0])).ToArray();
            Assert.Equal(16, rows.Length);
            var divergent = Assert.Single(rows, row => row.Contains(" | yes | ", StringComparison.Ordinal));
            Assert.Equal("1 | 3 | 29 | yes | unavailable | unavailable", divergent.TrimEnd());
            var svg = XDocument.Parse(csharp.Svg).Root!;
            var ns = svg.Name.Namespace;
            Assert.Equal("Expected response by chain", svg.Element(ns + "title")!.Value);
            var description = svg.Element(ns + "desc")!.Value;
            Assert.Contains("Chain 1 diverged at draw 3.", description, StringComparison.Ordinal);
            Assert.Contains("E-BFMI unavailable", description, StringComparison.Ordinal);
            Assert.Contains("Sampling checks did not pass.", description, StringComparison.Ordinal);

            async Task<(string Table, string Svg)> Run(string sample)
            {
                var directory = Path.Combine(root.FullName, Path.GetExtension(sample)[1..]);
                var result = await SampleProgram.RunSampleAsync(sample, TimeSpan.FromMinutes(2), directory);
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
