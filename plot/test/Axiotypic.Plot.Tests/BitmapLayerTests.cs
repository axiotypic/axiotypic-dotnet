// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Xml.Linq;
using Axiotypic.Drawing;
using Axiotypic.Drawing.Raster;
using Axiotypic.Plot.Raster;
using Axiotypic.Typography.Fonts;
using Gallery = Axiotypic.Plot.FSharp.Tests.Gallery;

namespace Axiotypic.Plot.Tests;

/// <summary>Checks SVG files in which some layers are images.</summary>
public class BitmapLayerTests
{
    private static readonly XNamespace _svg = "http://www.w3.org/2000/svg";
    private static readonly string[] _clouds = ["morning", "evening"];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void OnePanelHasAnImageOnEachSideOfItsLine()
    {
        var layout = OnePanel().Layout(Token);
        var vector = Vector(layout);
        var mixed = Mixed(layout, _clouds, 1);

        // Only the two clouds differ. Everything before, between and after them is the same element in the same place.
        var drawn = Drawn(vector);
        var replaced = Drawn(mixed);
        Assert.Equal(drawn.Length, replaced.Length);
        var images = Places(replaced, IsImage);
        Assert.Equal(2, images.Length);
        Assert.Equal(images[0] + 2, images[1]);
        var line = replaced[images[0] + 1];
        Assert.Equal("path", line.Name.LocalName);
        Assert.Equal("none", line.Attribute("fill")!.Value);
        Assert.All(images, place => Assert.Equal(400, drawn[place].Descendants(_svg + "use").Count()));
        Assert.Equal(Texts(vector, drawn, images), Texts(mixed, replaced, images));

        // The title, and the summary with the labels below it, are the same too.
        Assert.Equal(vector.Element(_svg + "title")!.Value, mixed.Element(_svg + "title")!.Value);
        Assert.Equal(vector.Element(_svg + "desc")!.Value, mixed.Element(_svg + "desc")!.Value);
    }

    [Fact]
    public void EachPanelOfASharedGridKeepsItsClipAroundItsImages()
    {
        var layout = SharedGrid().Layout(Token);
        var vector = Vector(layout);
        var mixed = Mixed(layout, _clouds, 1);

        var before = Clipped(vector);
        var after = Clipped(mixed);
        Assert.Equal(2, before.Length);
        Assert.Equal(before.Select(panel => (panel.Place, panel.Clip)), after.Select(panel => (panel.Place, panel.Clip)));
        Assert.Equal(4, mixed.Descendants(_svg + "image").Count());
        foreach (var (drawn, replaced) in before.Zip(after))
        {
            var (old, current) = (drawn.Marks, replaced.Marks);
            Assert.Equal(old.Length, current.Length);
            var images = Places(current, IsImage);
            Assert.Equal(2, images.Length);
            Assert.Equal(images[0] + 2, images[1]);
            Assert.Equal("path", current[images[0] + 1].Name.LocalName);
            Assert.Equal(Texts(vector, old, images), Texts(mixed, current, images));
        }

        Assert.Equal(vector.Element(_svg + "desc")!.Value, mixed.Element(_svg + "desc")!.Value);
    }

    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(2, false)]
    [InlineData(3.125, false)]
    [InlineData(2, true)]
    [InlineData(3.125, true)]
    public void TheFileLooksLikeTheWholeFigureDrawnAsABitmap(double scale, bool isGrid)
    {
        // A transparent page shows errors in the alpha of an image too, which a white page can hide.
        // The smaller page leaves enough room for every label and halves the work.
        var layout = (isGrid ? SharedGrid() : OnePanel()).WithBackground(Colors.Transparent)
            .Prepare(Token).Layout(new(isGrid ? 480 : 320, 240), new(DejaVuSans.Regular, 9), CultureInfo.InvariantCulture, Token);
        using var reference = Rasterizer.Render(layout.Picture, scale, cancellationToken: Token);
        var images = Images(Mixed(layout, _clouds, scale), scale);
        var vectors = VectorRuns.Read(layout.Picture, name => _clouds.Any(key => name.EndsWith("/" + key, StringComparison.Ordinal)))
            .Select(picture => Render(picture, scale)).ToArray();
        Assert.Equal(isGrid ? 4 : 2, images.Length);
        Assert.Equal(images.Length + 1, vectors.Length);

        // In the file, each image comes between two runs of vectors.
        Pixels[] layers = [vectors[0], .. images.Zip(vectors[1..]).SelectMany(pair => new[] { pair.First, pair.Second })];
        Assert.True(Matches(layers, reference));

        // The same check has to notice a wrong order, a wrong place and a missing image.
        Assert.False(Matches([layers[0], layers[3], layers[2], layers[1], .. layers[4..]], reference));
        Assert.False(Matches([layers[0], layers[1] with { Left = layers[1].Left + 1 }, .. layers[2..]], reference));
        Assert.False(Matches([layers[0], .. layers[2..]], reference));
    }

    [Fact]
    public void WithoutLayersEveryFigureKeepsItsBytes()
    {
        foreach (var figure in Figures())
        {
            var layout = figure.Layout(Token);

            Assert.Equal(Write(layout.WriteSvg), Write(file => layout.WriteSvg(file, [], 2, cancellationToken: Token)));
            Assert.Equal(
                Write(file => layout.WriteSvg(file, "a-")), Write(file => layout.WriteSvg(file, [], 2, "a-", Token)));
        }
    }

    [Fact]
    public void EveryKindOfLayerCanBecomeAnImage()
    {
        foreach (var figure in Figures())
        {
            var layout = figure.Layout(Token);
            var keys = figure.Panels.SelectMany(panel => panel.Layers).Select(layer => layer.Key!).ToArray();

            var mixed = Mixed(layout, keys, 0.25);

            Assert.Equal(Vector(layout).Element(_svg + "desc")!.Value, mixed.Element(_svg + "desc")!.Value);
            Assert.InRange(
                mixed.Descendants(_svg + "image").Count(), figure.Prepare(Token).IsEmpty ? 0 : 1, figure.Panels.Length);
        }
    }

    [Fact]
    public void AKeyChoosesEveryPanelAndAPairChoosesOne()
    {
        var layout = SharedGrid().Layout(Token);

        Assert.Equal([1, 1], ImagesPerPanel(layout, "morning"));
        Assert.Equal([1, 1], ImagesPerPanel(layout, "morning", "morning"));
        Assert.Equal([0, 1], ImagesPerPanel(layout, ("panel-2", "morning")));
        Assert.Equal([1, 2], ImagesPerPanel(layout, ("panel-2", "morning"), ("panel-1", "evening"), ("panel-2", "evening")));

        // With nothing left between them, the layers of a panel share an image.
        Assert.Equal([1, 1], ImagesPerPanel(layout, "morning", "limit", "evening"));
    }

    [Fact]
    public void EachLayerCanBeChosenAloneWhateverItsKey()
    {
        // The first layer has a key that is also the name of the second panel's layer in the drawing.
        var first = Panel.Create(
            Mark.Points([1, 2], [1, 2]).WithKey("panel-2/points"), Mark.RuleY(1.5), Mark.Points([1, 2], [2, 1]).WithKey("points"));
        var second = Panel.Create(Mark.Points([1, 2], [1, 2]).WithKey("points"));
        var layout = Figure.Grid(1, 2, first, second).Layout(Token);

        Assert.Equal([1, 1], ImagesPerPanel(layout, "points"));
        Assert.Equal([1, 0], ImagesPerPanel(layout, "panel-2/points"));
        Assert.Equal([2, 1], ImagesPerPanel(layout, "points", "panel-2/points"));
        Assert.Equal([0, 1], ImagesPerPanel(layout, ("panel-2", "points")));
        Assert.Equal([1, 0], ImagesPerPanel(layout, ("panel-1", "points")));
        Assert.Equal([1, 0], ImagesPerPanel(layout, ("panel-1", "panel-2/points")));
    }

    [Fact]
    public void RepeatedKeysAndPairsFindEachPartOnce()
    {
        var panel = Panel.Create(Mark.Points([1, 2], [1, 2]).WithKey("points"));
        var figure = Figure.Grid(2, 3, [.. Enumerable.Repeat(panel, 6)]);
        var layout = figure.Layout(Token);
        var pairs = figure.PanelKeys.Select(key => (key, "points"));
        var parts = figure.PanelKeys.Select(key => $"{key}/points").Order().ToArray();

        Assert.Equal(parts, layout.FindParts(Enumerable.Repeat("points", 6), "keys", Token).Order());
        Assert.Equal(parts, layout.FindParts([.. pairs, .. pairs], "layers", Token).Order());
    }

    [Fact]
    public void ALabelStaysInTheDescriptionWhenItsLayerBecomesAnImage()
    {
        var figure = Figure.Single(Plots.Points([1, 2], [1, 2]).Add(Mark.Text([1, 2], [1, 2], ["Ashby", "Brook"]).WithKey("names")));

        var mixed = Mixed(figure.Layout(Token), ["names"], 1);

        Assert.Single(mixed.Descendants(_svg + "image"));
        Assert.Contains("Ashby", mixed.Element(_svg + "desc")!.Value, StringComparison.Ordinal);
    }

    [Fact]
    public void TheFigureAndItsLayoutWriteTheSameFile()
    {
        var figure = OnePanel();
        var layout = figure.Layout(Token);

        var direct = Write(file => figure.WriteSvg(file, _clouds, 0.5, "a-", Token));

        Assert.Equal(Write(file => layout.WriteSvg(file, _clouds, 0.5, "a-", Token)), direct);
        Assert.NotEqual(Write(file => layout.WriteSvg(file, _clouds, 0.5, cancellationToken: Token)), direct);

        (string, string)[] pairs = [("panel-1", "evening"), ("panel-1", "morning")];
        Assert.Equal(direct, Write(file => figure.WriteSvg(file, pairs, 0.5, "a-", Token)));
        Assert.Equal(direct, Write(file => layout.WriteSvg(file, pairs, 0.5, "a-", Token)));
        Assert.All(
            XElement.Load(new MemoryStream(direct)).Descendants().Attributes("id"),
            id => Assert.StartsWith("a-", id.Value, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Morning")]
    [InlineData("panel-1")]
    [InlineData("panel-1/morning")]
    [InlineData("")]
    public void AnUnknownLayerIsNamedAndNothingIsWritten(string name)
    {
        var layout = OnePanel().Layout(Token);
        using var file = new MemoryStream();

        var error = Assert.Throws<ArgumentException>(
            "bitmapLayers", () => layout.WriteSvg(file, ["morning", name], 2, cancellationToken: Token));

        Assert.Contains($"'{name}'", error.Message, StringComparison.Ordinal);
        Assert.Equal(0, file.Length);
    }

    [Theory]
    [InlineData("panel-1", "Morning")]
    [InlineData("panel-2", "morning")]
    [InlineData("", "morning")]
    [InlineData("panel-1", "panel-1/morning")]
    public void AnUnknownPairIsNamedAndNothingIsWritten(string panelKey, string key)
    {
        var layout = OnePanel().Layout(Token);
        using var file = new MemoryStream();

        var error = Assert.Throws<ArgumentException>(
            "bitmapLayers",
            () => layout.WriteSvg(file, [("panel-1", "morning"), (panelKey, key)], 2, cancellationToken: Token));

        Assert.Contains($"'{panelKey}'", error.Message, StringComparison.Ordinal);
        Assert.Contains($"'{key}'", error.Message, StringComparison.Ordinal);
        Assert.Equal(0, file.Length);
    }

    [Fact]
    public void ARequestOverALimitWritesNothing()
    {
        var layout = OnePanel().Layout(Token);
        using var file = new MemoryStream();

        // The clouds cover most of the 640 by 480 page, which has more than 64 million pixels from a scale of 15.
        Assert.Throws<ArgumentOutOfRangeException>("scale", () => layout.WriteSvg(file, _clouds, 30, cancellationToken: Token));

        // The renderer allows a million marks in one image.
        var many = Figure.Single(Plots.Points(new double[1_000_001], new double[1_000_001])).Layout(Token);
        var error = Assert.Throws<RasterizationException>(() => many.WriteSvg(file, ["layer-1"], 1, cancellationToken: Token));
        Assert.Equal(RasterizationFailureReason.TooManyMarks, error.Reason);
        Assert.Equal(1_000_000, error.Limit);
        Assert.Equal(0, file.Length);
    }

    [Fact]
    public void ABadArgumentIsRejectedBeforeTheFigureIsPrepared()
    {
        // This figure has a problem of its own, which preparing it would report.
        var figure = Figure.Single(Plots.Line([0, 1], [1.0, double.PositiveInfinity]));
        var layout = OnePanel().Layout(Token);
        using var file = new MemoryStream();
        using var readOnly = new MemoryStream([], writable: false);

        Action<Stream, IEnumerable<string>, double, string>[] writers =
        [
            (stream, layers, scale, prefix) => figure.WriteSvg(stream, layers, scale, prefix, Token),
            (stream, layers, scale, prefix) => layout.WriteSvg(stream, layers, scale, prefix, Token),
            (stream, layers, scale, prefix) => figure.WriteSvg(stream, Pairs(layers), scale, prefix, Token),
            (stream, layers, scale, prefix) => layout.WriteSvg(stream, Pairs(layers), scale, prefix, Token),
        ];
        Assert.All(writers, write =>
        {
            _ = Assert.Throws<ArgumentNullException>("stream", () => write(null!, [], 1, ""));
            _ = Assert.Throws<ArgumentNullException>("bitmapLayers", () => write(file, null!, 1, ""));
            _ = Assert.Throws<ArgumentNullException>("idPrefix", () => write(file, [], 1, null!));
            _ = Assert.Throws<ArgumentException>("idPrefix", () => write(file, [], 1, "a b"));
            _ = Assert.Throws<ArgumentException>("stream", () => write(readOnly, [], 1, ""));
            Assert.All([0, -1, double.NaN, double.PositiveInfinity], scale =>
                Assert.Throws<ArgumentOutOfRangeException>(nameof(scale), () => write(file, [], scale, "")));
        });
        _ = Assert.Throws<PlotException>(() => figure.WriteSvg(file, [], 1, cancellationToken: Token));
        _ = Assert.Throws<ArgumentNullException>("figure", () => ((Figure)null!).WriteSvg(file, [], 1, cancellationToken: Token));
        _ = Assert.Throws<ArgumentNullException>("layout", () => ((PlotLayout)null!).WriteSvg(file, [], 1, cancellationToken: Token));
        Assert.Equal(0, file.Length);

        static IEnumerable<(string, string)> Pairs(IEnumerable<string>? keys) => keys?.Select(key => ("panel-1", key))!;
    }

    [Fact]
    public void CancellationStopsTheImagesBeforeWriting()
    {
        var figure = OnePanel();
        var layout = figure.Layout(Token);
        using var file = new MemoryStream();

        _ = Assert.Throws<OperationCanceledException>(() => figure.WriteSvg(file, _clouds, 1, cancellationToken: new(true)));
        _ = Assert.Throws<OperationCanceledException>(() => layout.WriteSvg(file, _clouds, 1, cancellationToken: new(true)));
        Assert.Equal(0, file.Length);
    }

    [Fact]
    public void CancellationStopsReadingTheNamesOfTheLayers()
    {
        var layout = OnePanel().Layout(Token);
        using var file = new MemoryStream();
        using var source = new CancellationTokenSource();
        var read = 0;

        _ = Assert.Throws<OperationCanceledException>(() => layout.WriteSvg(file, Names(), 1, cancellationToken: new(true)));
        Assert.Equal(0, read);

        _ = Assert.Throws<OperationCanceledException>(() => layout.WriteSvg(file, Names(), 1, cancellationToken: source.Token));
        Assert.Equal(3, read);
        Assert.Equal(0, file.Length);

        // The list ends, so that a writer that ignores the token fails the test rather than hang it.
        IEnumerable<string> Names()
        {
            while (read < 1_000)
            {
                if (++read == 3)
                {
                    source.Cancel();
                }

                yield return "morning";
            }
        }
    }

    [Fact]
    public void BothLanguagesMakeTheSameFigure()
    {
        // The sample tests compare the files of both programs. This compares the figures before they are drawn.
        const int count = 400;
        var dose = Enumerable.Range(0, count).Select(i => 10.0 * i / (count - 1)).ToArray();
        var morning = dose.Select((x, i) => (2 * x) + Math.Sin(i)).ToArray();
        var evening = dose.Select((x, i) => (2 * x) + (1 + Math.Cos(2.0 * i))).ToArray();
        var panel = Panel.Create(
                Mark.Points(dose, morning).WithKey("morning").WithColor(Colors.SteelBlue).WithOpacity(0.05),
                Mark.RuleY(10.0).WithKey("limit").WithLineWidth(3),
                Mark.Points(dose, evening).WithKey("evening").WithColor(Colors.Maroon).WithOpacity(0.05))
            .WithX(Axis.Linear().WithTitle("Dose"))
            .WithY(Axis.Linear().WithTitle("Response"));

        Assert.Equal(panel, Gallery.clouds(count));
    }

    /// <summary>Two translucent clouds with a line between them, and a legend.</summary>
    /// <remarks>Fixed limits put points on the left and right edges of the plot area, where half of each one sticks out.</remarks>
    private static Panel Clouds(int count)
    {
        var panel = Gallery.clouds(count);
        foreach (var layer in panel.Layers)
        {
            panel = panel.ReplaceLayer(layer.Key!, layer.WithTitle($"The {layer.Key}").WithOpacity(0.3));
        }

        return panel.WithX(Axis.Linear(new Range<int>(0, 10)).WithTitle("Dose"));
    }

    private static Figure OnePanel() => Figure.Single(Clouds(400)).WithTitle("Response by dose");

    private static Figure SharedGrid() =>
        Figure.Grid(1, 2, Clouds(400), Clouds(300)).WithSharedX().WithSharedY().WithSharedLegend();

    private static Figure[] Figures() =>
    [
        Gallery.grid(), Gallery.sharedGrid(), Gallery.utc(), Gallery.groupedBars(), Gallery.stackedBars(), Gallery.step(),
        Gallery.residuals(), Gallery.quantiles(), Gallery.ecdf(), Gallery.nonlinear(), Gallery.fit(), Gallery.stages(),
        Gallery.density(), Gallery.contours(), Gallery.boxes(), Gallery.histogram(), Gallery.countHistogram(), Gallery.intervals(),
        Gallery.ranges(), Gallery.area(), Gallery.uncertainty(), Gallery.band(), Gallery.precise(), Gallery.gap(),
        Gallery.records(), Gallery.empty(), Gallery.frame(), Gallery.styled(), Gallery.marked(), Gallery.shared(), OnePanel(),
        SharedGrid(),
    ];

    private static byte[] Write(Action<Stream> write)
    {
        using var file = new MemoryStream();
        write(file);
        Assert.True(file.CanWrite);
        return file.ToArray();
    }

    private static XElement Vector(PlotLayout layout) => XElement.Load(new MemoryStream(Write(layout.WriteSvg)));

    private static XElement Mixed(PlotLayout layout, string[] layers, double scale) =>
        XElement.Load(new MemoryStream(Write(file => layout.WriteSvg(file, layers, scale, cancellationToken: Token))));

    private static int[] ImagesPerPanel(PlotLayout layout, params string[] keys) => ImagesPerPanel(Mixed(layout, keys, 0.25));

    private static int[] ImagesPerPanel(PlotLayout layout, params (string, string)[] pairs) => ImagesPerPanel(
        XElement.Load(new MemoryStream(Write(file => layout.WriteSvg(file, pairs, 0.25, cancellationToken: Token)))));

    private static int[] ImagesPerPanel(XElement file) => [.. Clipped(file).Select(panel => panel.Marks.Count(IsImage))];

    private static bool IsImage(XElement element) => element.Name.LocalName == "image";

    private static XElement[] Drawn(XElement parent) =>
        [.. parent.Elements().Where(element => element.Name.LocalName is not ("title" or "desc" or "defs"))];

    private static int[] Places(XElement[] elements, Func<XElement, bool> matches) =>
        [.. elements.Index().Where(item => matches(item.Item)).Select(item => item.Index)];

    /// <summary>Writes each element except those at some places. Replaces every reference by the shape that it names.</summary>
    /// <remarks>The images need no shape for a point, so the names of the other shapes can count from another number.</remarks>
    private static string[] Texts(XElement file, XElement[] elements, int[] except)
    {
        var shapes = file.Descendants().Where(element => element.Attribute("id") is not null)
            .ToDictionary(element => "#" + element.Attribute("id")!.Value, element =>
            {
                var shape = new XElement(element);
                shape.Attribute("id")!.Remove();
                return shape.ToString();
            });
        return
        [
            .. elements.Index().Where(item => !except.Contains(item.Index)).Select(item =>
            {
                var copy = new XElement(item.Item);
                foreach (var reference in copy.DescendantsAndSelf().Attributes().Where(attribute => attribute.Name.LocalName == "href"))
                {
                    reference.Value = shapes[reference.Value];
                }

                return copy.ToString();
            }),
        ];
    }

    /// <summary>Lists the panels of a grid, with the clip and the place of each.</summary>
    private static (string? Place, string Clip, XElement[] Marks)[] Clipped(XElement file) =>
    [
        .. file.Elements(_svg + "g").Where(group => group.Attribute("clip-path") is not null).Select(group =>
        {
            var clip = Assert.Single(
                file.Descendants(_svg + "clipPath"), e => $"url(#{e.Attribute("id")!.Value})" == group.Attribute("clip-path")!.Value);
            return (group.Attribute("transform")?.Value, Assert.Single(clip.Elements()).ToString(), Drawn(group));
        }),
    ];

    private static Pixels Render(Picture picture, double scale)
    {
        using var bitmap = Rasterizer.Render(picture, scale, cancellationToken: Token);
        var data = new byte[bitmap.RowBytes * bitmap.Height];
        bitmap.CopyPixelsTo(data, bitmap.RowBytes);
        return new(0, 0, bitmap.Width, bitmap.Height, data);
    }

    /// <summary>Reads each image with its place in pixels of the page. The file moves panels and does nothing else to them.</summary>
    private static Pixels[] Images(XElement file, double scale) =>
    [
        .. file.Descendants(_svg + "image").Select(image =>
        {
            var (x, y) = (0.0, 0.0);
            foreach (var place in image.Ancestors().Attributes("transform"))
            {
                var numbers = place.Value.Split('(', ' ', ')');
                Assert.Equal("translate", numbers[0]);
                x += Number(numbers[1]);
                y += Number(numbers[2]);
            }

            const string start = "data:image/png;base64,";
            var data = image.Attributes().Single(attribute => attribute.Name.LocalName == "href").Value;
            Assert.StartsWith(start, data, StringComparison.Ordinal);
            var (width, height, pixels) = PngReader.Read(Convert.FromBase64String(data[start.Length..]));
            Assert.Equal(width, Number(image.Attribute("width")!.Value) * scale, 0.001);
            Assert.Equal(height, Number(image.Attribute("height")!.Value) * scale, 0.001);
            return new Pixels(Whole("x", x), Whole("y", y), width, height, pixels);

            int Whole(string name, double offset)
            {
                var position = (Number(image.Attribute(name)!.Value) + offset) * scale;
                Assert.Equal(Math.Round(position), position, 0.001);
                return (int)Math.Round(position);
            }
        }),
    ];

    private static double Number(string text) => double.Parse(text, CultureInfo.InvariantCulture);

    /// <summary>Paints the layers over each other and compares color and alpha with a rendering of the whole page.</summary>
    /// <remarks>
    /// This uses the tolerances of the Drawing tests. Each layer rounds its color and its alpha to a byte, which can add one
    /// level of 255. One of the 64 samples in a pixel can fall on the other side of an edge, because an image starts from
    /// another corner. That adds up to four levels, in at most one pixel of a thousand.
    /// </remarks>
    private static bool Matches(Pixels[] layers, RasterBitmap reference)
    {
        var moved = 0;
        for (var y = 0; y < reference.Height; y++)
        {
            var row = reference.GetRowSpan(y);
            for (var x = 0; x < reference.Width; x++)
            {
                var painted = Vector4.Zero;
                foreach (var layer in layers)
                {
                    var color = layer.At(x, y);
                    painted = color + (painted * (1 - (color.W / 255)));
                }

                var difference = Vector4.Abs(painted - Multiply(row.Slice(4 * x, 4)));
                var largest = Math.Max(Math.Max(difference.X, difference.Y), Math.Max(difference.Z, difference.W));
                if (largest > layers.Length + 4)
                {
                    return false;
                }

                moved += largest > layers.Length ? 1 : 0;
            }
        }

        return moved <= reference.Width * reference.Height / 1000;
    }

    private static Vector4 Multiply(ReadOnlySpan<byte> pixel)
    {
        var alpha = pixel[3] / 255f;
        return new(pixel[0] * alpha, pixel[1] * alpha, pixel[2] * alpha, pixel[3]);
    }

    /// <summary>RGBA pixels at a place on the page.</summary>
    private sealed record Pixels(int Left, int Top, int Width, int Height, byte[] Data)
    {
        public Vector4 At(int x, int y)
        {
            var (column, row) = (x - Left, y - Top);
            return column < 0 || row < 0 || column >= Width || row >= Height
                ? Vector4.Zero
                : Multiply(Data.AsSpan(4 * ((row * Width) + column), 4));
        }
    }

    /// <summary>Copies the marks outside some parts, as one picture for each run between two of those parts.</summary>
    private sealed class VectorRuns(SizeD size, Func<string, bool> isChosen) : PictureSink
    {
        private readonly List<PictureBuilder> _runs = [new(size)];
        private readonly Stack<(Affine2D Transform, RectD? Clip)> _places = new();
        private readonly Stack<bool> _parts = new();

        public static Picture[] Read(Picture picture, Func<string, bool> isChosen)
        {
            var sink = new VectorRuns(picture.Size, isChosen);
            picture.Replay(sink);
            return [.. sink._runs.Select(run => run.Build())];
        }

        public override void FillPath(Path2D path, Rgba32 color) => Add(builder => builder.FillPath(path, color));

        public override void DrawPath(Path2D path, Pen pen) => Add(builder => builder.DrawPath(path, pen));

        public override void DrawSymbols(Path2D symbol, ReadOnlySpan<PointD> positions, Rgba32? fill, Pen? outline)
        {
            var copy = positions.ToArray();
            var color = fill ?? Colors.Transparent;
            Add(builder =>
            {
                if (outline is null)
                {
                    builder.DrawSymbols(symbol, copy, color);
                }
                else
                {
                    builder.DrawSymbols(symbol, copy, color, outline);
                }
            });
        }

        public override bool BeginPicture(Picture picture, Affine2D transform, RectD? clip)
        {
            _places.Push((transform, clip));
            return true;
        }

        public override void EndPicture() => _places.Pop();

        public override void BeginPart(string name)
        {
            _parts.Push(isChosen(name));
            if (_parts.Peek())
            {
                _runs.Add(new(size));
            }
        }

        public override void EndPart() => _parts.Pop();

        private void Add(Action<PictureBuilder> draw)
        {
            if (_parts.Contains(true))
            {
                return;
            }

            var builder = new PictureBuilder(size);
            draw(builder);
            foreach (var (transform, clip) in _places)
            {
                var outer = new PictureBuilder(size);
                if (clip is { } shown)
                {
                    outer.DrawPicture(builder.Build(), transform, shown);
                }
                else
                {
                    outer.DrawPicture(builder.Build(), transform);
                }

                builder = outer;
            }

            _runs[^1].DrawPicture(builder.Build(), Affine2D.Identity);
        }
    }
}
