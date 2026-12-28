// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Xml.Linq;
using Axiotypic.Processes;

namespace Axiotypic.Bayesian.Plot;

[Trait("Tier", "Functional")]
public sealed class GalleryTests
{
    [Fact]
    public async Task BayesianOnlyDoesNotLoadPlotDrawingOrTypography()
    {
        var output = await RunScript(Path.Combine(AppContext.BaseDirectory, "BayesianOnly.fsx")).ConfigureAwait(true);
        Assert.Contains("mu", output, StringComparison.Ordinal);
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
            GalleryFigures.Write(csharp, TestContext.Current.CancellationToken);
            await RunScript(Path.Combine(samples, "Gallery", "Gallery.fsx"), fsharp).ConfigureAwait(true);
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
            Timeout = TimeSpan.FromMinutes(2),
        };
        var result = await new ProcessRunner().RunAsync(command, TestContext.Current.CancellationToken).ConfigureAwait(true);
        result.EnsureSuccess();
        return result.StandardOutput;
    }
}
