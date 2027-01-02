// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using System.Xml.Linq;
using Axiotypic.Causal.Bayesian;
using Axiotypic.Causal.Regression;
using Axiotypic.Drawing;
using Axiotypic.Plot.Tests;
using Axiotypic.Processes;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Causal.Plot;

public sealed class EffectFitTests
{
    [Fact]
    public void ThePlotLibraryHasNoDependencyOnEitherFitter()
    {
        // The compiler can omit an unused project reference from the assembly.
        var project = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "Axiotypic.Causal.Plot.csproj"));
        var references = project.Descendants("ProjectReference").Select(node => node.Attribute("Include")!.Value);
        Assert.NotEmpty(references);
        Assert.DoesNotContain(references, IsFitter);
        Assert.DoesNotContain(typeof(CausalPlot).Assembly.GetReferencedAssemblies(), reference => IsFitter(reference.Name!));

        static bool IsFitter(string name) =>
            name.Contains("Bayesian", StringComparison.Ordinal) || name.Contains("Regression", StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void TheTwoFitsKeepTheirOwnRowsInTheFigureAndTheDiagram()
    {
        var comparison = TutoringStudy.Compare();
        var fit = comparison.FitLogistic(TestContext.Current.CancellationToken);
        var options = new NutsOptions(8128);
        TestContext.Current.TestOutputHelper?.WriteLine($"Seed {options.Seed}.");
        var draws = comparison.SampleLogistic(new Normal(0, 2), options, cancellationToken: TestContext.Current.CancellationToken);
        var plot = CausalPlot.Effects(fit.Summary, draws.Summary);

        Assert.Equal(fit.Summary.Concat(draws.Summary), plot.Rows);
        var intervals = plot.Figure.Prepare(TestContext.Current.CancellationToken).GetTable("intervals");
        Assert.Equal([fit.Summary[2].Lower!.Value, draws.Summary[2].Lower!.Value], intervals.Values<double>("lower"));
        Assert.Equal([fit.Summary[2].Upper!.Value, draws.Summary[2].Upper!.Value], intervals.Values<double>("upper"));

        var style = new TextStyle(DejaVuSans.Regular, 14);
        var page = new SizeD(840, 400);
        var report = comparison.Plan.Report;
        var diagram = CausalPlot.Diagram(report.Graph).Highlight(report).Layout(new SizeD(340, 400), style);
        using var stream = new MemoryStream();
        plot.Figure.WriteSvg(stream);
        CheckSvg(stream.ToArray(), combined: false);
        stream.SetLength(0);
        plot.WriteSvg(stream, diagram, page, style);
        Assert.True(stream.CanWrite);
        CheckSvg(stream.ToArray(), combined: true);
    }

    [Fact]
    [Trait("Tier", "Functional")]
    public async Task TheFSharpProgramWritesTheTwoFitsWithAndWithoutTheDiagram()
    {
        var script = Path.Combine(AppContext.BaseDirectory, "Effects.fsx");
        var command = new ProcessCommand("dotnet", ["fsi", "--warnaserror+", "--exec", script])
        {
            Timeout = TimeSpan.FromMinutes(5), // A slow CI machine needs far longer than this script takes alone.
        };
        var output = await new ProcessRunner().RunAsync(command, TestContext.Current.CancellationToken).ConfigureAwait(true);
        output.EnsureSuccess();
        var images = output.StandardOutput.ReplaceLineEndings("\n").Split('\n');
        Assert.Equal(2, images.Length);
        CheckSvg(Convert.FromBase64String(images[0]), combined: false);
        CheckSvg(Convert.FromBase64String(images[1]), combined: true);
    }

    private static void CheckSvg(byte[] image, bool combined)
    {
        using var input = new MemoryStream(image);
        var root = XDocument.Load(input).Root!;
        XNamespace svg = "http://www.w3.org/2000/svg";
        Assert.Equal(svg + "svg", root.Name);
        var description = root.Element(svg + "desc")!.Value;
        Assert.Contains("All 200 training rows, equally weighted", description, StringComparison.Ordinal);
        Assert.Contains("tutoring = 1 minus tutoring = 0", description, StringComparison.Ordinal);
        Assert.Contains("Confidence interval", description, StringComparison.Ordinal);
        Assert.Contains("Credible interval", description, StringComparison.Ordinal);
        Assert.Contains("0.45", description, StringComparison.Ordinal);
        Assert.Contains("0.6", description, StringComparison.Ordinal);
        Assert.NotEmpty(root.Descendants(svg + "path"));
        if (!combined)
        {
            AxisClearance.Check(Encoding.UTF8.GetString(image), (1, 0));
        }
        else
        {
            Assert.Contains("prior -> tutoring", description, StringComparison.Ordinal);
            Assert.Contains("tutoring -> passed", description, StringComparison.Ordinal);
        }
    }
}
