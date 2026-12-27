// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Security.Cryptography;
using System.Xml.Linq;
using Axiotypic.Drawing;
using Axiotypic.Plot.Svg;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Plot.Tests;

public class LabelTests
{
    [Fact]
    public void ADeclinedScriptStopsLayout()
    {
        var panel = Plot.Points([1, 2], [0, 1]).WithX(Axis.Linear().WithTitle("Dose 漢"));
        var prepared = Figure.Single(panel).Prepare();

        Assert.False(prepared.TryLayout(new SizeD(640, 480), new TextStyle(DejaVuSans.Regular, 12), out var layout, out var problems));
        Assert.Null(layout);
        Assert.Equal("x", Assert.Single(problems).Channel);
        using var output = new MemoryStream();
        var error = Assert.Throws<PlotException>(() => PlotSvg.Write(panel, output));
        Assert.Equal(0, output.Length);
        Assert.Equal(PlotDiagnosticCode.UnsupportedLabel, Assert.Single(error.Diagnostics).Code);
        Assert.Equal("Dose 漢", problems[0].Label);
        Assert.Equal(5, problems[0].Text!.Start);
    }

    [Fact]
    public void ReplacementsAreReportedForEachLabelWithTheOriginalRange()
    {
        var axis = Axis.Linear().WithTitle("a漢");
        var figure = Figure.Single(Plot.Line([0, 1], [1, 2]).WithX(axis).WithY(axis));
        var style = new TextStyle(DejaVuSans.Regular, 12) { UnsupportedText = UnsupportedText.Replace };
        Assert.True(figure.Prepare().TryLayout(new(640, 480), style, out var layout, out var diagnostics));
        Assert.Equal(diagnostics, layout.Diagnostics);
        Assert.Equal(["x", "y"], diagnostics.Select(problem => problem.Channel));
        Assert.All(diagnostics, problem =>
        {
            Assert.Equal("a漢", problem.Label);
            Assert.Equal((1, 1), (problem.Text!.Start, problem.Text.Length));
        });
    }

    [Fact]
    public void TheBundledFaceProducesTheSameBytesOnEveryRunner()
    {
        using var stream = new MemoryStream();
        PlotSvg.Write(Figure.Single(Plot.Line([0, 1], [1, 0])).WithTitle("Dose & response"), stream);
        var bytes = stream.ToArray();
        stream.Position = 0;
        var root = XDocument.Load(stream).Root!;
        Assert.Equal("Dose & response", root.Element(root.Name.Namespace + "title")!.Value);
        Assert.NotEmpty(root.Element(root.Name.Namespace + "desc")!.Value);
        Assert.Empty(root.Descendants(root.Name.Namespace + "text"));
        var digest = Convert.ToHexString(SHA256.HashData(bytes));
        Assert.Equal("CAD2CEDF468EF86C2874073DA36E7A132E4A1A297104EF5980DAA9C7383DAFF7", digest);
    }

    [Fact]
    public void OnlyTickLabelsUseTheSelectedCulture()
    {
        var figure = Figure.Single(Plot.Points([0, 1], [0, 1]));
        var style = new TextStyle(DejaVuSans.Regular, 12);
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NumberDecimalSeparator = ",";
        var size = new SizeD(640.5, 480);
        var layout = figure.Prepare().Layout(size, style, culture);
        Assert.Contains(layout.Labels, label => label.Text == "0,5");
        using var output = new MemoryStream();
        PlotSvg.Write(figure, output, size, style, culture);
        output.Position = 0;
        Assert.Equal("640.5", XDocument.Load(output).Root!.Attribute("width")!.Value);
    }
}
