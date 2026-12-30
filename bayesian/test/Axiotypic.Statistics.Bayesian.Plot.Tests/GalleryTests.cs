// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Xml.Linq;
using Axiotypic.Plot.Tests;
using Axiotypic.Processes;

namespace Axiotypic.Statistics.Bayesian.Plot;

[Trait("Tier", "Functional")]
public sealed class GalleryTests
{
    [Fact]
    public async Task BayesianOnlyDoesNotLoadPlotDrawingOrTypography()
    {
        var output = await RunScript(Path.Combine(AppContext.BaseDirectory, "BayesianOnly.fsx")).ConfigureAwait(true);
        Assert.Contains("mu", output, StringComparison.Ordinal);
        Assert.Contains("2 paired rows", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BatchPlotsAndTheirTablesMatchInBothLanguages()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var samples = Path.Combine(AppContext.BaseDirectory, "programs", "samples");
            Directory.CreateDirectory(Path.Combine(samples, "bin"));
            var fixture = Path.Combine(samples, "Workflow", "Batches.csv");
            var input = await File.ReadAllLinesAsync(fixture, TestContext.Current.CancellationToken).ConfigureAwait(true);
            var batches = input.Skip(1).Select(line => line.Split(',')).ToArray();
            var csharp = Path.Combine(root.FullName, "csharp");
            var fsharp = Path.Combine(root.FullName, "fsharp");
            BatchFigures.Write(fixture, csharp, TestContext.Current.CancellationToken);
            await RunScript(Path.Combine(samples, "BatchPlots", "BatchPlots.fsx"), fsharp).ConfigureAwait(true);
            Check("original", 3);
            Check("balanced", 4);

            void Check(string assignment, int label)
            {
                var path = Path.Combine(csharp, assignment);
                var other = Path.Combine(fsharp, assignment);
                var table = File.ReadAllLines(path + ".csv");
                Assert.Equal(table, File.ReadAllLines(other + ".csv"));
                Assert.Equal(batches.Length + 1, table.Length);
                var atFive = 0;
                var total = 0.0;
                for (var i = 0; i < batches.Length; i++)
                {
                    var row = table[i + 1].Split(',');
                    Assert.Equal(batches[i][0], row[0]);
                    Assert.Equal(batches[i][label], row[1]);
                    Assert.Equal(batches[i][1], row[2]);
                    var change = Number(row[5]);
                    Assert.Equal(Number(row[4]) - Number(row[3]), change);
                    total += change;
                    if (row[2] == "5")
                    {
                        atFive++;
                        Assert.Equal(assignment == "balanced", change > 0);
                    }
                }

                Assert.Equal(4, atFive);
                Assert.Equal(assignment == "original", total > 0);
                CheckFigure("-process.svg", "Known process");
                CheckFigure("-count.svg", "Observed successes per ten trials");

                void CheckFigure(string suffix, string predictor)
                {
                    var svg = File.ReadAllText(path + suffix);
                    Assert.Equal(svg, File.ReadAllText(other + suffix));
                    AxisClearance.Check(svg, (0, 0));
                    var document = XDocument.Parse(svg).Root!;
                    var ns = document.Name.Namespace;
                    Assert.Equal($"Separate minus varying with {assignment} labels", document.Element(ns + "title")!.Value);
                    var description = document.Element(ns + "desc")!.Value;
                    Assert.Contains("20 points", description, StringComparison.Ordinal);
                    Assert.Contains(predictor, description, StringComparison.Ordinal);
                    Assert.Contains("Above zero favors separate", description, StringComparison.Ordinal);
                    Assert.Contains("nats per batch", description, StringComparison.Ordinal);
                }
            }

            static double Number(string value) => double.Parse(value, CultureInfo.InvariantCulture);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task BothGalleriesWriteTheSameFiveFiguresWithTitlesAndDescriptions()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var samples = Path.Combine(AppContext.BaseDirectory, "programs", "samples");
            Directory.CreateDirectory(Path.Combine(samples, "bin"));
            var csharp = Path.Combine(root.FullName, "csharp");
            var fsharp = Path.Combine(root.FullName, "fsharp");
            using var output = new StringWriter { NewLine = "\n" };
            GalleryFigures.Write(csharp, output, TestContext.Current.CancellationToken);
            var printed = output.ToString();
            var script = await RunScript(Path.Combine(samples, "Gallery", "Gallery.fsx"), fsharp).ConfigureAwait(true);
            Assert.Equal(printed.Replace(csharp, fsharp, StringComparison.Ordinal).TrimEnd(), script.TrimEnd());
            Check("rank", "Chain ranks", "4 chains of 250 draws");
            Check("forest", "Means and credible intervals", "50 rows");
            Check("compare", "Model ranking by WAIC", "3 models, best first");
            Check("densities", "Observed and simulated densities", "50 thin curves");
            Check("pit", "Predictive PIT values", "50 PIT values");

            void Check(string name, string title, string description)
            {
                var svg = File.ReadAllText(Path.Combine(csharp, name + ".svg"));
                Assert.Equal(svg, File.ReadAllText(Path.Combine(fsharp, name + ".svg")));
                var root = XDocument.Parse(svg).Root!;
                var ns = root.Name.Namespace;
                Assert.Equal(title, root.Element(ns + "title")!.Value);
                var text = root.Element(ns + "desc")!.Value;
                Assert.Contains(description, text, StringComparison.Ordinal);
                // The file adds the labels in the drawing below the description.
                Assert.Contains($"{name}.svg\n{title}\n{text.Split('\n')[0]}\n", printed, StringComparison.Ordinal);
                // The other two figures have fixed limits, from 0 to 1.
                if (name is "forest" or "compare" or "densities")
                {
                    AxisClearance.Check(svg);
                }

                if (name == "forest")
                {
                    for (var i = 0; i < 50; i++)
                    {
                        Assert.Contains(FormattableString.Invariant($"trend[{i}]"), text, StringComparison.Ordinal);
                    }
                }
            }
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    private static async Task<string> RunScript(string script, params string[] arguments)
    {
        var command = new ProcessCommand("dotnet",
            ["fsi", "--warnaserror+", "--lib:" + AppContext.BaseDirectory, "--exec", script, .. arguments])
        {
            Timeout = TimeSpan.FromMinutes(5), // A slow CI machine needs far longer than this script takes alone.
        };
        var result = await new ProcessRunner().RunAsync(command, TestContext.Current.CancellationToken).ConfigureAwait(true);
        result.EnsureSuccess();
        return result.StandardOutput;
    }
}
