// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Xml.Linq;
using Axiotypic.Drawing.Raster;
using Axiotypic.Plot.Raster;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Plot.Tests;

public class RenderingTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("The line rises from one to three.")]
    public void TheLayoutKeepsTheFigureTitleAndDescription(string? description)
    {
        var figure = Figure.Single(Plots.Line([0, 1], [1, 3])).WithTitle("A & B");
        if (description is not null)
        {
            figure = figure.WithDescription(description);
        }

        var prepared = figure.Prepare();
        var layout = prepared.Layout(
            new(640, 480), new(DejaVuSans.Regular, 12), CultureInfo.InvariantCulture, TestContext.Current.CancellationToken);
        using var direct = new MemoryStream();
        using var reused = new MemoryStream();
        figure.WriteSvg(direct);
        layout.WriteSvg(reused);
        Assert.True(direct.CanWrite);
        Assert.True(reused.CanWrite);
        Assert.Equal(direct.ToArray(), reused.ToArray());

        reused.Position = 0;
        var root = XDocument.Load(reused).Root!;
        Assert.Equal("A & B", root.Element(root.Name.Namespace + "title")!.Value);
        Assert.StartsWith(description ?? prepared.Summary, root.Element(root.Name.Namespace + "desc")!.Value, StringComparison.Ordinal);
    }

    [Fact]
    public void TheFigureAndItsLayoutProduceTheSameScaledPixelsAndPng()
    {
        var figure = Figure.Single(Plots.Points([1, 2, 3], [2, 4, 3])).WithTheme(PlotTheme.Dark);
        var token = TestContext.Current.CancellationToken;
        var layout = figure.Layout(token);
        const double scale = 0.5;
        using var bitmap = figure.ToBitmap(scale, token);
        Assert.Equal((320, 240), (bitmap.Width, bitmap.Height));
        Assert.Equal<byte>([26, 31, 40, 255], bitmap.GetRowSpan(0)[..4]);
        using var expected = new MemoryStream();
        PngWriter.WriteBitmap(bitmap, expected, token);

        using var direct = new MemoryStream();
        using var reused = new MemoryStream();
        figure.WritePng(direct, scale, token);
        layout.WritePng(reused, scale, token);
        Assert.True(direct.CanWrite);
        Assert.True(reused.CanWrite);
        Assert.Equal(expected.ToArray(), direct.ToArray());
        Assert.Equal(expected.ToArray(), reused.ToArray());
    }

    [Fact]
    public void AnUnsupportedLabelStopsRasterOutputBeforeWriting()
    {
        var figure = Figure.Single(Plots.Line([0, 1], [1, 2])).WithTitle("Dose 漢");
        var token = TestContext.Current.CancellationToken;
        using var stream = new MemoryStream();
        var error = Assert.Throws<PlotException>(() => figure.WritePng(stream, cancellationToken: token));
        Assert.Equal(PlotDiagnosticCode.UnsupportedLabel, Assert.Single(error.Diagnostics).Code);
        Assert.Equal(0, stream.Length);
        Assert.Throws<PlotException>(() => figure.ToBitmap(cancellationToken: token));
    }

    [Fact]
    public void APreCanceledDefaultLayoutStopsBeforePreparation()
    {
        var figure = Figure.Single(Plots.Line([0, 1], [1.0, double.PositiveInfinity]));
        var token = new CancellationToken(true);
        Assert.False(figure.TryPrepare(out _, out _));
        var error = Assert.Throws<OperationCanceledException>(() => figure.Layout(token));
        Assert.Equal(token, error.CancellationToken);
    }

    [Fact]
    public void CancellationStopsBothRasterOutputs()
    {
        var figure = Figure.Single(Plots.Line([0, 1], [1, 2]));
        var layout = figure.Layout(TestContext.Current.CancellationToken);
        var canceled = new CancellationToken(true);
        using var stream = new MemoryStream();
        Assert.Throws<OperationCanceledException>(() => figure.WritePng(stream, cancellationToken: canceled));
        Assert.Throws<OperationCanceledException>(() => layout.WritePng(stream, cancellationToken: canceled));
        Assert.Equal(0, stream.Length);
        Assert.Throws<OperationCanceledException>(() => figure.ToBitmap(cancellationToken: canceled));
        Assert.Throws<OperationCanceledException>(() => layout.ToBitmap(cancellationToken: canceled));
    }
}
