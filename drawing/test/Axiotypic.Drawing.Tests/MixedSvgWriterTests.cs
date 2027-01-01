// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Xml.Linq;
using Axiotypic.Drawing.Raster;
using Axiotypic.Drawing.Text;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Drawing.Tests;

public class MixedSvgWriterTests
{
    private static readonly XNamespace s_svg = "http://www.w3.org/2000/svg";
    private static readonly XNamespace s_xlink = "http://www.w3.org/1999/xlink";
    private static readonly SizeD s_page = new(120, 90);
    private static readonly string[] s_both = ["first", "second"];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void ImagesKeepTheirPlaceBetweenTheVectors()
    {
        var page = new PictureBuilder(s_page);
        page.FillRectangle(new(0, 0, 120, 90), Colors.White);
        page.DrawPart(Discs(1, Colors.Blue), "first");
        page.DrawLine(new(5, 80), new(115, 10), new(Colors.Black, 3));
        page.DrawPart(Discs(2, Colors.Red), "second");
        page.DrawText(Label(), new(40, 85), Colors.Black);

        var file = Mixed(page.Build(), s_both, 2);

        Assert.Equal(["desc", "defs", "path", "image", "path", "image", "g"], file.Elements().Select(e => e.Name.LocalName));
        Assert.Equal("Dose", file.Element(s_svg + "desc")!.Value);
        Assert.Equal("none", file.Elements(s_svg + "image").First().Attribute("preserveAspectRatio")!.Value);

        // Leave out the images, and the rest is the file of the same picture without those parts.
        var rest = new PictureBuilder(s_page);
        rest.FillRectangle(new(0, 0, 120, 90), Colors.White);
        rest.DrawLine(new(5, 80), new(115, 10), new(Colors.Black, 3));
        rest.DrawText(Label(), new(40, 85), Colors.Black);
        file.Elements(s_svg + "image").Remove();
        Assert.Equal(XElement.Parse(Vector(rest.Build())).ToString(), file.ToString());
    }

    [Theory]
    [InlineData(2, false)]
    [InlineData(4, false)]
    [InlineData(2, true)]
    [InlineData(4, true)]
    public void ThePageMatchesARenderingOfTheWholePicture(int scale, bool isGrid)
    {
        // The second panel starts between two pixels, and its clip cuts both layers.
        (double X, double Y)[] places = isGrid ? [(0, 0), (120.3, 5.7)] : [(0, 0)];
        var size = isGrid ? new SizeD(250, 100) : s_page;
        var clip = new RectD(0, 0, 113.4, 71.2);
        var page = new PictureBuilder(size);
        var parts = new List<Picture>();
        foreach (var (x, y) in places)
        {
            var line = new PictureBuilder(s_page);
            line.DrawLine(new(5, 80), new(115, 10), new(Colors.Black, 3));
            var panel = new PictureBuilder(s_page);
            panel.DrawPart(Discs(1 + x, new(0, 114, 178, 77)), "first");
            panel.DrawPart(line.Build(), "line");
            panel.DrawPart(Discs(2 + x, new(213, 94, 0, 128)), "second");
            page.DrawPicture(panel.Build(), Affine2D.CreateTranslation(x, y), clip);

            // The line on its own, in its place on the page.
            var alone = new PictureBuilder(size);
            alone.DrawPicture(line.Build(), Affine2D.CreateTranslation(x, y), clip);
            parts.Add(alone.Build());
        }

        var picture = page.Build();
        using var reference = Rasterizer.Render(picture, scale, Colors.White, Token);
        var file = Mixed(picture, s_both, scale);
        AssertClipsHoldThePanels(file, places, clip);
        var images = Images(file, scale);
        Assert.Equal(2 * places.Length, images.Count);

        List<Layer> layers = [];
        for (var i = 0; i < places.Length; i++)
        {
            // The clip in the file is a vector around the image. Cut the pixels here in the same way.
            var (x, y) = places[i];
            var window = new RectD(x + clip.X, y + clip.Y, clip.Width, clip.Height);
            layers.Add(images[2 * i] with { Window = window });
            layers.Add(Draw(parts[i], scale));
            layers.Add(images[(2 * i) + 1] with { Window = window });
        }

        Assert.True(Matches(layers, reference, scale));

        // The same check has to notice a wrong order and a wrong place.
        Assert.False(Matches([layers[2], layers[1], layers[0], .. layers[3..]], reference, scale));
        Assert.False(Matches([layers[0] with { Left = layers[0].Left + 1 }, .. layers[1..]], reference, scale));
        Assert.False(Matches(layers[..^1], reference, scale));
    }

    [Fact]
    public void WithoutNamesTheFileIsTheOneFromTheVectorWriter()
    {
        var page = new PictureBuilder(s_page);
        page.DrawPart(Discs(1, Colors.Blue), "first");
        page.DrawPart(new PictureBuilder(s_page).Build(), "empty");
        var picture = page.Build();
        using var none = new MemoryStream();
        using var empty = new MemoryStream();

        MixedSvgWriter.Write(picture, none, [], 2, cancellationToken: Token);
        MixedSvgWriter.Write(picture, empty, ["empty"], 2, cancellationToken: Token);

        Assert.Equal(Vector(picture), System.Text.Encoding.UTF8.GetString(none.ToArray()));
        Assert.Equal(none.ToArray(), empty.ToArray());
        Assert.True(none.CanWrite);
    }

    [Fact]
    public void PartsShareAnImageOnlyWithNothingBetweenThem()
    {
        var adjacent = new PictureBuilder(s_page);
        adjacent.DrawPart(Discs(1, new(0, 0, 255, 100)), "first");
        adjacent.DrawPart(new PictureBuilder(s_page).Build(), "nothing");
        adjacent.DrawPart(Discs(2, new(255, 0, 0, 100)), "second");
        var apart = new PictureBuilder(s_page);
        apart.DrawPart(Discs(1, new(0, 0, 255, 100)), "first");
        apart.FillRectangle(new(0, 0, 1, 1), Colors.Black);
        apart.DrawPart(Discs(2, new(255, 0, 0, 100)), "second");

        Assert.Single(Images(Mixed(adjacent.Build(), s_both, 2), 2));
        Assert.Equal(2, Images(Mixed(apart.Build(), s_both, 2), 2).Count);
        Assert.Single(Images(Mixed(apart.Build(), ["second"], 2), 2));
    }

    [Fact]
    public void ASelectedPartCanEncloseSeveralRunsAndTouchTheNextOne()
    {
        var group = new PictureBuilder(s_page);
        group.DrawPart(Rectangle(new(6, 6, 4, 4)), "first");
        group.FillRectangle(new(14, 6, 4, 4), Colors.Red);
        group.DrawPart(Rectangle(new(22, 6, 4, 4)), "second");
        var page = new PictureBuilder(s_page);
        page.DrawPart(group.Build(), "group");
        page.DrawPart(Rectangle(new(30, 6, 4, 4)), "second");
        page.FillRectangle(new(38, 6, 4, 4), Colors.Red);
        page.DrawPart(Rectangle(new(46, 6, 4, 4)), "first");
        var picture = page.Build();

        // The middle red square stays a vector unless the whole group is selected.
        var inside = Mixed(picture, s_both, 1);
        Assert.Equal(2, inside.Elements(s_svg + "path").Count());
        Assert.Equal([(4, 8), (20, 16), (44, 8)], Images(inside, 1).Select(i => (i.Left, i.Width)));

        var all = Mixed(picture, ["group", "first", "second"], 1);
        Assert.Single(all.Elements(s_svg + "path"));
        Assert.Equal([(4, 32), (44, 8)], Images(all, 1).Select(i => (i.Left, i.Width)));
    }

    [Fact]
    public void AnImageHoldsOnlyTheMarksThatShow()
    {
        var marks = new PictureBuilder(s_page);
        marks.FillRectangle(new(10.25, 20, 30, 5), Colors.Red);
        marks.FillRectangle(new(-50, 20, 10, 5), Colors.Red);
        var hidden = new PictureBuilder(s_page);
        hidden.FillRectangle(new(200, 200, 10, 10), Colors.Red);
        var page = new PictureBuilder(s_page);
        page.DrawPart(marks.Build(), "marks");
        page.DrawPart(hidden.Build(), "hidden");

        // The left edge is that of the page. Each side gets one more pixel and then goes out to a multiple of four units.
        var (file, scale) = (Mixed(page.Build(), ["marks"], 2), 2);
        var image = Assert.Single(Images(file, scale));
        Assert.Equal((-8, 32, 96, 24), (image.Left, image.Top, image.Width, image.Height));
        Assert.Empty(Images(Mixed(page.Build(), ["hidden"], 2), 2));

        // These edges lie at 32.5, 63.75, 94.0625 and 125.3125 pixels. Four units have no whole number of pixels here.
        var inside = new PictureBuilder(s_page);
        inside.FillRectangle(RectD.FromCorners(new(10.4, 20.4), new(30.1, 40.1)), Colors.Red);
        var edges = new PictureBuilder(s_page);
        edges.DrawPart(inside.Build(), "inside");
        image = Assert.Single(Images(Mixed(edges.Build(), ["inside"], 3.125), 3.125));
        Assert.Equal((31, 62, 65, 65), (image.Left, image.Top, image.Width, image.Height));
    }

    [Fact]
    public void AnEnlargedPictureGetsMorePixelsAndCopiesShareThem()
    {
        var panel = new PictureBuilder(s_page);
        panel.DrawPart(Discs(1, Colors.Blue), "first");
        var child = panel.Build();
        var page = new PictureBuilder(new(400, 200));
        page.DrawPicture(child, Affine2D.Identity);
        page.DrawPicture(child, Affine2D.CreateScale(2).Then(Affine2D.CreateTranslation(130, 0)));

        var file = Mixed(page.Build(), ["first"], 1.5);

        var image = Assert.Single(file.Descendants(s_svg + "image"));
        Assert.Equal("picture1", image.Parent!.Attribute("id")!.Value);
        Assert.Equal(2, file.Elements(s_svg + "use").Count());
        var pixels = PngSize(Png(image)).Width;
        Assert.Equal(3 * SvgReader.Number(image.Attribute("width")!.Value), pixels, 0.001);
    }

    [Fact]
    public void ATurnedPictureKeepsItsTransformAroundTheImage()
    {
        var panel = new PictureBuilder(s_page);
        panel.DrawPart(Discs(1, Colors.Blue), "first");
        var page = new PictureBuilder(s_page);
        page.DrawPicture(panel.Build(), Affine2D.CreateRotationDegrees(90).Then(Affine2D.CreateTranslation(100, 0)));

        var image = Assert.Single(Mixed(page.Build(), ["first"], 2).Descendants(s_svg + "image"));

        Assert.Equal("matrix(0 1 -1 0 100 0)", image.Parent!.Attribute("transform")!.Value);
    }

    [Fact]
    public void LabelsThatBecomePixelsStayInTheDescription()
    {
        var label = new PictureBuilder(s_page);
        label.DrawText(Label(), new(40, 85), Colors.Black);
        var page = new PictureBuilder(s_page);
        page.DrawPart(label.Build(), "label");

        var file = Mixed(page.Build(), ["label"], 2);

        Assert.Equal("Dose", file.Element(s_svg + "desc")!.Value);
        Assert.Equal(["desc", "image"], file.Elements().Select(e => e.Name.LocalName));
    }

    [Fact]
    public void ARefusedRequestWritesNothing()
    {
        var page = new PictureBuilder(s_page);
        page.DrawPart(Discs(1, Colors.Blue), "first");
        page.FillRectangle(new(0, 0, 1, 1), Colors.Black);
        var many = new PictureBuilder(s_page);
        many.DrawSymbols(Disc(), new PointD[1_000_001], Colors.Red);
        page.DrawPart(many.Build(), "many");
        var picture = page.Build();
        using var file = new MemoryStream();

        var unknown = Assert.Throws<ArgumentException>(() => Write(["first", "First"], 2));
        Assert.Equal("parts", unknown.ParamName);
        Assert.Contains("'First'", unknown.Message, StringComparison.Ordinal);
        var large = Assert.Throws<ArgumentOutOfRangeException>(() => Write(["first"], 1000));
        Assert.Equal("scale", large.ParamName);
        Assert.Equal("scale", Assert.Throws<ArgumentOutOfRangeException>(() => Write([], double.NaN)).ParamName);
        Assert.Equal("scale", Assert.Throws<ArgumentOutOfRangeException>(() => Write([], 0)).ParamName);
        Assert.Throws<InvalidOperationException>(() => Write(["first", "many"], 1));
        Assert.Throws<OperationCanceledException>(() =>
            MixedSvgWriter.Write(picture, file, ["first"], 1, cancellationToken: new(true)));
        Assert.Equal(0, file.Length);

        using var readOnly = new MemoryStream([], writable: false);
        Assert.Throws<ArgumentException>(() => MixedSvgWriter.Write(picture, readOnly, ["first"], 1, cancellationToken: Token));

        void Write(string[] parts, double scale) =>
            MixedSvgWriter.Write(picture, file, parts, scale, cancellationToken: Token);
    }

    [Fact]
    public void ACopyThatDoesNotShowDoesNotEnlargeTheImage()
    {
        var page = new PictureBuilder(new(100, 100));
        page.DrawPicture(Square(), Affine2D.Identity);
        page.DrawPicture(Square(), Affine2D.Identity);
        var square = Square();
        page.DrawPicture(square, Affine2D.Identity);
        page.DrawPicture(square, Affine2D.CreateScale(100).Then(Affine2D.CreateTranslation(200, 200)));
        page.DrawPicture(square, Affine2D.CreateScale(100).Then(Affine2D.CreateTranslation(-20_000, 0)));

        Assert.All(Sizes(Mixed(page.Build(), ["square"], 1)), size => Assert.Equal((108, 108), size));
    }

    [Fact]
    public void ACopyWhoseOtherMarksShowDoesNotEnlargeTheImage()
    {
        // The enlarged copy shows only its small mark. The named square starts beyond the page.
        var child = new PictureBuilder(new(300, 100));
        child.FillRectangle(new(0, 0, 1, 1), Colors.Red);
        var square = new PictureBuilder(new(300, 100));
        square.FillRectangle(new(100, 0, 100, 100), Colors.Blue);
        child.DrawPart(square.Build(), "square");
        var picture = child.Build();
        var page = new PictureBuilder(new(300, 100));
        page.DrawPicture(picture, Affine2D.Identity);
        page.DrawPicture(picture, Affine2D.CreateScale(100));

        Assert.Equal([(108, 108)], Sizes(Mixed(page.Build(), ["square"], 1)));
    }

    [Theory]
    [InlineData(100, 1)]
    [InlineData(1, 100)]
    public void TransformsThatCancelLeaveTheImageAsItIs(double x, double y)
    {
        var inner = new PictureBuilder(new(10_000, 10_000));
        inner.DrawPicture(Square(), new(x, 0, 0, y, 0, 0));
        var page = new PictureBuilder(new(100, 100));
        page.DrawPicture(inner.Build(), new(1 / x, 0, 0, 1 / y, 0, 0));

        Assert.Equal([(108, 108)], Sizes(Mixed(page.Build(), ["square"], 1)));
    }

    [Fact]
    public void EachAxisGetsThePixelsThatItNeeds()
    {
        var page = new PictureBuilder(new(10_000, 100));
        page.DrawPicture(Square(), new(100, 0, 0, 1, 0, 0));
        var turned = new PictureBuilder(new(100, 10_000));
        var place = new Affine2D(100, 0, 0, 1, 0, 0)
            .Then(Affine2D.CreateRotationDegrees(90))
            .Then(Affine2D.CreateTranslation(100, 0));
        turned.DrawPicture(Square(), place);

        Assert.Equal([(10_008, 108)], Sizes(Mixed(page.Build(), ["square"], 1)));
        Assert.Equal([(10_008, 108)], Sizes(Mixed(turned.Build(), ["square"], 1)));
    }

    [Fact]
    public void ACopyBehindAClipCountsForWhatItShows()
    {
        // One copy shows the top left corner, the other the bottom right one. The image has to hold both.
        var square = Square();
        var page = new PictureBuilder(new(300, 100));
        page.DrawPicture(square, Affine2D.Identity, new(0, 0, 20, 30));
        Assert.Equal([(28, 36)], Sizes(Mixed(page.Build(), ["square"], 1)));

        page.DrawPicture(square, Affine2D.CreateTranslation(100, 0), new(60, 50, 20, 30));
        Assert.Equal([(88, 88)], Sizes(Mixed(page.Build(), ["square"], 1)));
    }

    [Fact]
    public void ANestedPictureThatDoesNotShowLeavesNoVectorsBehind()
    {
        var panel = new PictureBuilder(s_page);
        panel.DrawPart(Discs(1, Colors.Blue), "first");
        panel.FillRectangle(new(0, 0, 1, 1), Colors.Red);
        var page = new PictureBuilder(s_page);
        page.DrawPicture(Wrap(panel.Build(), 2), Affine2D.CreateTranslation(1000, 0));

        var file = Mixed(page.Build(), ["first"], 2);

        Assert.Empty(file.Descendants(s_svg + "use"));
        Assert.Empty(file.Descendants(s_svg + "image"));
        Assert.Single(file.Descendants(s_svg + "path"));
    }

    [Theory]
    [InlineData(64)]
    [InlineData(300)]
    public void ManyCopiesDoNotChangeWhatEachOneNeeds(int copies)
    {
        // The last copy shows only its other mark, however large it is.
        var child = new PictureBuilder(new(300, 100));
        child.FillRectangle(new(0, 0, 1, 1), Colors.Red);
        var square = new PictureBuilder(new(300, 100));
        square.FillRectangle(new(100, 0, 100, 100), Colors.Blue);
        child.DrawPart(square.Build(), "square");
        var picture = Wrap(child.Build(), 2);
        var page = new PictureBuilder(new(300, 100));

        // This square is stretched, turned and undone again.
        var stretch = new Affine2D(100, 0, 0, 1, 0, 0).Then(Affine2D.CreateRotationDegrees(45));
        Assert.True(stretch.TryInvert(out var back));
        var outer = new PictureBuilder(new(100, 100));
        outer.DrawPicture(Square(), stretch);
        var undone = new PictureBuilder(new(300, 100));
        for (var i = 0; i < copies; i++)
        {
            page.DrawPicture(picture, Affine2D.CreateTranslation(i / 100.0, 0));
            undone.DrawPicture(outer.Build(), back.Then(Affine2D.CreateTranslation(i / 100.0, 0)));
        }

        page.DrawPicture(picture, Affine2D.CreateScale(400));

        Assert.Equal([(108, 108)], Sizes(Mixed(page.Build(), ["square"], 1)));
        Assert.All(Sizes(Mixed(undone.Build(), ["square"], 1)), size =>
        {
            Assert.InRange(size.Width, 104, 112);
            Assert.InRange(size.Height, 104, 112);
        });
    }

    [Fact]
    public void MoreCopiesThanTheWriterTellsApartShareOneImageThatHoldsThemAll()
    {
        // Each copy shows another cell of the square through its clip. Some are turned or mirrored, and one is enlarged.
        var square = Square();
        var page = new PictureBuilder(new(1000, 1000));
        var count = PartImages.MaximumPlaces + 100;
        for (var i = 0; i < count; i++)
        {
            var place = (i % 3) switch
            {
                0 => Affine2D.Identity,
                1 => Affine2D.CreateRotationDegrees(30),
                _ => new Affine2D(-1, 0, 0, 1, 0, 0),
            };
            var column = i % 80;
            var row = i / 80;
            page.DrawPicture(
                square,
                place.Then(Affine2D.CreateTranslation(300 + (i / 1000.0), 300)),
                new(10 + column, 5 + row, 1, 1));
        }

        // Columns 10 to 90 and rows 5 to 58 show, one unit of margin and then out to multiples of four.
        Assert.Equal(4196, count);
        Assert.Equal([(84, 56)], Sizes(Mixed(page.Build(), ["square"], 1)));

        page.DrawPicture(
            square,
            new Affine2D(3, 0, 0, 2, 0, 0).Then(Affine2D.CreateTranslation(300, 300)),
            new(10, 5, 1, 1));
        Assert.Equal([(244, 112)], Sizes(Mixed(page.Build(), ["square"], 1)));
    }

    [Fact]
    public void TheCopyThatReachesTheLimitCountsToo()
    {
        // All copies but the last show one corner of the square. The last shows another and is one too many.
        var square = Square();
        var page = new PictureBuilder(new(200, 100));
        for (var i = 0; i < PartImages.MaximumPlaces; i++)
        {
            page.DrawPicture(square, Affine2D.CreateTranslation(i / 100.0, 0), new(0, 0, 10, 10));
        }

        page.DrawPicture(square, Affine2D.Identity, new(60, 60, 10, 10));
        var images = new PartImages(page.Build(), new HashSet<string> { "square" }, 1, Token);
        images.FindPlaces();

        // One place for the page, and one that stands for all the others.
        Assert.Equal(2, images.PlaceCount);
        Assert.Equal([(76, 76)], Sizes(Mixed(page.Build(), ["square"], 1)));
    }

    [Fact]
    public void APictureInsideTooManyCopiesGetsEnoughPixels()
    {
        // Half of the panels are three times as wide and half are twice as high. The square in them has a quarter turn, so
        // it needs twice the pixels across and three times the pixels down.
        var panel = new PictureBuilder(new(100, 100));
        panel.DrawPicture(Square(), Affine2D.CreateRotationDegrees(90).Then(Affine2D.CreateTranslation(100, 0)));
        var child = panel.Build();
        var page = new PictureBuilder(new(1000, 1000));
        for (var i = 0; i < PartImages.MaximumPlaces + 100; i++)
        {
            var size = i % 2 == 0 ? new Affine2D(3, 0, 0, 1, 0, 0) : new Affine2D(1, 0, 0, 2, 0, 0);
            page.DrawPicture(child, size.Then(Affine2D.CreateTranslation(i / 100.0, 0)));
        }

        var (width, height) = Assert.Single(Sizes(Mixed(page.Build(), ["square"], 1)));

        Assert.InRange(width, 204, 212);
        Assert.InRange(height, 304, 312);
    }

    [Fact]
    public void CancellationStopsTheSearchForCopies()
    {
        var page = new PictureBuilder(new(100, 100));
        page.DrawPicture(Square(), Affine2D.Identity);
        var images = new PartImages(page.Build(), new HashSet<string> { "square" }, 1, new(true));

        Assert.Throws<OperationCanceledException>(() => images.FindPlaces());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CancellationWhileReadingNamesStopsBeforeWriting(bool hasName)
    {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        using var stream = new MemoryStream();
        var page = new PictureBuilder(s_page);
        page.DrawPart(new PictureBuilder(s_page).Build(), "empty");

        var error = Assert.Throws<OperationCanceledException>(() =>
            MixedSvgWriter.Write(page.Build(), stream, Names(), 1, cancellationToken: source.Token));

        Assert.Equal(source.Token, error.CancellationToken);
        Assert.Equal(0, stream.Length);

        IEnumerable<string> Names()
        {
            source.Cancel();
            if (hasName)
            {
                yield return "empty";
                Assert.Fail("The writer asked for another name after cancellation.");
            }
        }
    }

    [Theory]
    [InlineData(8000, 8000)]
    [InlineData(65_536, 10)]
    public void TheMarginDoesNotCountTowardTheLimit(int width, int height)
    {
        var part = new PictureBuilder(new(width, height));
        part.FillRectangle(new(0, 0, width, height), Colors.Blue);
        var page = new PictureBuilder(new(width, height));
        page.DrawPart(part.Build(), "all");

        Assert.Equal([(width, height)], Sizes(Mixed(page.Build(), ["all"], 1)));
    }

    [Fact]
    public void ThePartsWithOneNameInANestedPictureAllShow()
    {
        var child = new PictureBuilder(new(100, 100));
        child.DrawPart(Rectangle(new(5, 5, 20, 20)), "a");
        child.DrawLine(new(0, 50), new(100, 50), new(Colors.Black, 1));
        child.DrawPart(Rectangle(new(70, 70, 20, 20)), "a");
        var page = new PictureBuilder(new(100, 100));
        page.DrawPicture(child.Build(), Affine2D.Identity);

        var images = Images(Mixed(page.Build(), ["a"], 2), 2);

        // From 10 to 50 pixels and from 140 to 180, a margin of one and then out to multiples of eight.
        Assert.Equal([(8, 8, 48, 48), (136, 136, 48, 48)], images.Select(i => (i.Left, i.Top, i.Width, i.Height)));
    }

    [Fact]
    public void AMarginOfOnePixelStaysWhereARoundedOneIsTooLarge()
    {
        var page = new PictureBuilder(new(65_532, 10));
        var child = new PictureBuilder(new(65_532, 10));
        child.DrawPart(Rectangle(new(-10, -10, 70_000, 100)), "wide");
        page.DrawPicture(child.Build(), Affine2D.Identity, new(0, 0, 65_532, 10));

        Assert.Equal([(65_534, 12)], Sizes(Mixed(page.Build(), ["wide"], 1)));
    }

    [Fact]
    public void ManyPicturesInManyCopiesShareALimitedNumberOfPlaces()
    {
        // Without a common limit, each of the 200 pictures would keep 4,000 places.
        var panel = new PictureBuilder(new(200, 10));
        for (var i = 0; i < 200; i++)
        {
            var named = new PictureBuilder(new(200, 10));
            named.DrawPart(Rectangle(new(i, 1, 0.5, 8)), "bar");
            panel.DrawPicture(named.Build(), Affine2D.Identity);
        }

        var child = panel.Build();
        var page = new PictureBuilder(new(200, 1000));
        for (var i = 0; i < 4000; i++)
        {
            page.DrawPicture(child, Affine2D.CreateTranslation(0, i / 5.0));
        }

        var images = new PartImages(page.Build(), new HashSet<string> { "bar" }, 1, Token);
        images.FindPlaces();

        // The limit is 65,536, and each picture can add one more. A number shows a change of the limit, which the constant hides.
        Assert.InRange(images.PlaceCount, 4001, 65_737);
        var file = Mixed(page.Build(), ["bar"], 1);
        Assert.Equal(200, file.Descendants(s_svg + "image").Count());
        Assert.All(Sizes(file), size => Assert.True(size.Width <= 8 && size.Height <= 16));
    }

    [Fact]
    public void TheErrorSaysThatTheLargestCopySetsTheSize()
    {
        var square = Square();
        var page = new PictureBuilder(new(200, 100));
        page.DrawPicture(square, Affine2D.Identity);
        page.DrawPicture(square, Affine2D.CreateScale(100).Then(Affine2D.CreateTranslation(100, 0)), new(0, 0, 1, 1));

        var error = Assert.Throws<ArgumentOutOfRangeException>(() => Mixed(page.Build(), ["square"], 1));

        Assert.Contains("the largest sets its size", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1, 0, 0, 1)]
    [InlineData(-1, 0, 0, 1)]
    [InlineData(1, 0, 0, -1)]
    [InlineData(3, 0, 0, 0.5)]
    [InlineData(0, 1, -1, 0)]
    [InlineData(0, -1, 1, 0)]
    [InlineData(0, 2, 1, 0)]
    public void TheEdgesOfAnImageLieBetweenPixelsOfThePage(double a, double b, double c, double d)
    {
        // The outer picture is enlarged after the inner one is moved, so the order of the two matters.
        const int scale = 7;
        var middle = new PictureBuilder(new(1000, 1000));
        middle.DrawPicture(Square(), new(a, b, c, d, 300.37, 200.81));
        var page = new PictureBuilder(new(2000, 2000));
        page.DrawPicture(middle.Build(), Affine2D.CreateScale(2).Then(Affine2D.CreateTranslation(5.3, 1.9)));

        var image = Assert.Single(Mixed(page.Build(), ["square"], scale).Descendants(s_svg + "image"));

        // Follow the corners of the image to the page. The numbers in the file are rounded.
        var place = new Affine2D(a, b, c, d, 300.37, 200.81)
            .Then(Affine2D.CreateScale(2))
            .Then(Affine2D.CreateTranslation(5.3, 1.9));
        var (x, y) = (Attribute("x"), Attribute("y"));
        foreach (var corner in new[] { new PointD(x, y), new PointD(x + Attribute("width"), y + Attribute("height")) })
        {
            var pixel = place.Transform(corner);
            Assert.Equal(Math.Round(pixel.X * scale), pixel.X * scale, 0.0002);
            Assert.Equal(Math.Round(pixel.Y * scale), pixel.Y * scale, 0.0002);

            // Four units have a whole number of pixels, so the edges also lie at multiples of four units.
            Assert.Equal(4 * Math.Round(pixel.X / 4), pixel.X, 0.0001);
            Assert.Equal(4 * Math.Round(pixel.Y / 4), pixel.Y, 0.0001);
        }

        var (width, height) = PngSize(Png(image));
        Assert.InRange(width - (1400 * Math.Max(Math.Abs(a), Math.Abs(b))), 2, 2 + (8 * scale));
        Assert.InRange(height - (1400 * Math.Max(Math.Abs(c), Math.Abs(d))), 2, 2 + (8 * scale));

        double Attribute(string name) => SvgReader.Number(image.Attribute(name)!.Value);
    }

    [Fact]
    public void ATurnedPictureUsesItsOwnPixels()
    {
        var page = new PictureBuilder(new(300, 300));
        page.DrawPicture(Square(), Affine2D.CreateRotationDegrees(30).Then(Affine2D.CreateTranslation(120.3, 40.9)));

        var image = Assert.Single(Mixed(page.Build(), ["square"], 2).Descendants(s_svg + "image"));

        Assert.Equal(("-4", "-4"), (image.Attribute("x")!.Value, image.Attribute("y")!.Value));
    }

    [Fact]
    public void AnImageFarFromItsOriginLandsOnThePage()
    {
        // A date in seconds. The file measures the picture from a point near the marks.
        const double start = 1_790_000_000;
        var marks = new PictureBuilder(new(100, 100));
        marks.FillRectangle(new(start + 10, start + 20, 30, 40), Colors.Blue);
        var child = new PictureBuilder(new(100, 100));
        child.DrawPart(marks.Build(), "marks");
        var page = new PictureBuilder(new(100, 100));
        page.DrawPicture(child.Build(), Affine2D.CreateTranslation(-start, -start));

        var image = Assert.Single(Images(Mixed(page.Build(), ["marks"], 2), 2));

        Assert.Equal((16, 32, 72, 96), (image.Left, image.Top, image.Width, image.Height));
    }

    [Theory]
    [InlineData(1e-160)]
    [InlineData(double.Epsilon)]
    public void ATinyScaleGivesOnePixelOrNamesTheScale(double scale)
    {
        var page = new PictureBuilder(new(100, 100));
        page.DrawPicture(Square(), Affine2D.Identity);

        if (scale == double.Epsilon)
        {
            Assert.Equal("scale", Assert.Throws<ArgumentOutOfRangeException>(() => Mixed(page.Build(), ["square"], scale)).ParamName);
        }
        else
        {
            Assert.Equal([(3, 3)], Sizes(Mixed(page.Build(), ["square"], scale)));
        }
    }

    [Fact]
    public void CancellationReachesTheImages()
    {
        var images = new PartImages(Square(), new HashSet<string> { "square" }, 1, new(true));

        Assert.Throws<OperationCanceledException>(images.Replace);
    }

    [Fact]
    public void ManyDifferentCopiesStillGetEnoughPixels()
    {
        var square = Square();
        var page = new PictureBuilder(new(1000, 1000));

        // Start with the largest, which is then one of the places that the writer has to combine.
        for (var i = 500; i >= 1; i--)
        {
            page.DrawPicture(square, Affine2D.CreateScale(i / 100.0).Then(Affine2D.CreateTranslation(i, i / 2.0)));
        }

        // The largest copy spans 500 units. Its edges go out to a multiple of four.
        var (width, height) = Assert.Single(Sizes(Mixed(page.Build(), ["square"], 1)));
        Assert.InRange(width, 504, 512);
        Assert.InRange(height, 504, 512);
    }

    [Fact]
    public void AnEmptyPartKeepsItsNameInANestedPicture()
    {
        var panel = new PictureBuilder(s_page);
        panel.DrawPart(new PictureBuilder(s_page).Build(), "points");
        var page = new PictureBuilder(s_page);
        page.FillRectangle(new(0, 0, 1, 1), Colors.Black);
        page.DrawPicture(panel.Build(), Affine2D.Identity);

        // This one has marks, but its clip hides all of them.
        page.DrawPicture(Wrap(Square(), 2), Affine2D.Identity, new(500, 500, 10, 10));
        var picture = Wrap(page.Build(), 2);
        var part = new PictureBuilder(s_page);
        part.DrawPart(page.Build(), "all");

        foreach (var tested in new[] { picture, part.Build() })
        {
            var file = Mixed(tested, ["points", "square"], 2);
            Assert.Empty(file.Descendants(s_svg + "image"));
            Assert.Equal(XElement.Parse(Vector(tested)).ToString(), file.ToString());
            Assert.Throws<ArgumentException>(() => Mixed(tested, ["point"], 2));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheLongestWayToAPartCountsInAnyOrder(bool isLongFirst)
    {
        var shared = Wrap(Square(), 200);
        var page = new PictureBuilder(new(100, 100));
        page.DrawPicture(isLongFirst ? Wrap(shared, 100) : shared, Affine2D.Identity);
        page.DrawPicture(isLongFirst ? shared : Wrap(shared, 100), Affine2D.Identity);
        var picture = page.Build();

        Assert.Throws<InvalidOperationException>(() => Mixed(picture, ["square"], 1));
        Assert.Single(Mixed(Wrap(Square(), 256), ["square"], 1).Descendants(s_svg + "image"));
        Assert.Throws<InvalidOperationException>(() => Mixed(Wrap(Square(), 257), ["square"], 1));
    }

    [Fact]
    public void APartCanHoldAsManyLevelsAsTheRasterizerAllows()
    {
        var deepest = Part(256);
        var tooDeep = Part(257);

        using var bitmap = Rasterizer.Render(deepest, cancellationToken: Token);
        Assert.Equal([(108, 108)], Sizes(Mixed(deepest, ["deep"], 1)));
        Assert.Throws<InvalidOperationException>(() => Rasterizer.Render(tooDeep, cancellationToken: Token));
        Assert.Throws<InvalidOperationException>(() => Mixed(tooDeep, ["deep"], 1));

        static Picture Part(int levels)
        {
            var page = new PictureBuilder(new(100, 100));
            page.DrawPart(Wrap(Square(), levels), "deep");
            return page.Build();
        }
    }

    [Fact]
    public void PicturesWithoutNamesDoNotStopTheOthers()
    {
        // The vector writer takes both, so an image elsewhere on the page must not refuse them.
        var plain = new PictureBuilder(s_page);
        plain.FillRectangle(new(0, 0, 1, 1), Colors.Red);
        var page = new PictureBuilder(new(100, 100));
        page.DrawPicture(Square(), Affine2D.Identity);
        page.DrawPicture(Wrap(plain.Build(), 300), Affine2D.Identity);
        page.DrawPicture(plain.Build(), new(1e-307, 0, 0, 1, 0, 0));

        Assert.Equal([(108, 108)], Sizes(Mixed(page.Build(), ["square"], 1)));
    }

    [Fact]
    public void PicturesThatRepeatEachOtherTakeOneStepEach()
    {
        // Sixty doublings would take forever if each copy counted.
        var inner = new PictureBuilder(s_page);
        inner.DrawPart(Discs(1, Colors.Blue), "first");
        var picture = inner.Build();
        for (var i = 0; i < 60; i++)
        {
            var outer = new PictureBuilder(s_page);
            outer.DrawPicture(picture, Affine2D.Identity);
            outer.DrawPicture(picture, Affine2D.Identity);
            picture = outer.Build();
        }

        Assert.Single(Mixed(picture, ["first"], 1).Descendants(s_svg + "image"));
    }

    private static TextLine Label() => TextLayout.SingleLine("Dose", new TextStyle(DejaVuSans.Regular, 12), Token);

    /// <summary>Checks that the file itself clips each panel, with both images and the line between them inside.</summary>
    private static void AssertClipsHoldThePanels(XElement file, (double X, double Y)[] places, RectD clip)
    {
        var panels = file.Elements(s_svg + "g").ToList();
        Assert.Equal(places.Length, panels.Count);
        foreach (var (panel, (x, y)) in panels.Zip(places))
        {
            Assert.Equal(["image", "path", "image"], panel.Elements().Select(e => e.Name.LocalName));
            Assert.Equal(x == 0 && y == 0 ? null : FormattableString.Invariant($"translate({x} {y})"), panel.Attribute("transform")?.Value);
            var reference = panel.Attribute("clip-path")!.Value;
            var definition = Assert.Single(
                file.Descendants(s_svg + "clipPath"), e => $"url(#{e.Attribute("id")!.Value})" == reference);
            Assert.Equal(
                FormattableString.Invariant($"M0 0L{clip.Width} 0L{clip.Width} {clip.Height}L0 {clip.Height}Z"),
                Assert.Single(definition.Elements()).Attribute("d")!.Value);
        }
    }

    /// <summary>Draws a square of 100 units and names it.</summary>
    private static Picture Square()
    {
        var square = new PictureBuilder(new(100, 100));
        square.FillRectangle(new(0, 0, 100, 100), Colors.Blue);
        var named = new PictureBuilder(new(100, 100));
        named.DrawPart(square.Build(), "square");
        return named.Build();
    }

    private static Picture Rectangle(RectD area)
    {
        var builder = new PictureBuilder(new(100, 100));
        builder.FillRectangle(area, Colors.Blue);
        return builder.Build();
    }

    private static Picture Wrap(Picture picture, int levels)
    {
        for (var i = 0; i < levels; i++)
        {
            var outer = new PictureBuilder(picture.Size);
            outer.DrawPicture(picture, Affine2D.Identity);
            picture = outer.Build();
        }

        return picture;
    }

    private static Path2D Disc()
    {
        var disc = new PathBuilder();
        disc.AddEllipse(new(0, 0), 3, 3);
        return disc.Build();
    }

    /// <summary>Draws discs that overlap one another and the edges of the page.</summary>
    private static Picture Discs(double seed, Rgba32 color)
    {
        var random = new GeneratedNumbers((ulong)(seed * 10));
        var positions = new PointD[300];
        for (var i = 0; i < positions.Length; i++)
        {
            positions[i] = new(random.Next(0, 120_000) / 1000.0, random.Next(0, 90_000) / 1000.0);
        }

        var builder = new PictureBuilder(s_page);
        builder.DrawSymbols(Disc(), positions, color);
        return builder.Build();
    }

    private static XElement Mixed(Picture picture, string[] parts, double scale)
    {
        using var stream = new MemoryStream();
        MixedSvgWriter.Write(picture, stream, parts, scale, cancellationToken: Token);
        stream.Position = 0;
        return XElement.Load(stream);
    }

    private static string Vector(Picture picture)
    {
        using var stream = new MemoryStream();
        SvgWriter.Write(picture, stream);
        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>Reads each image of a file whose groups are only moved, with its place in pixels of the page.</summary>
    private static List<Layer> Images(XElement file, double scale)
    {
        return [.. file.Descendants(s_svg + "image").Select(image =>
        {
            var (x, y) = (0.0, 0.0);
            foreach (var group in image.Ancestors().Where(group => group.Attribute("transform") is not null))
            {
                var numbers = group.Attribute("transform")!.Value.Split('(', ' ', ')');
                Assert.Equal("translate", numbers[0]);
                x += SvgReader.Number(numbers[1]);
                y += SvgReader.Number(numbers[2]);
            }

            var png = Png(image);
            var (width, height) = PngSize(png);
            return new Layer(
                Whole("x", x), Whole("y", y), width, height, PngWriterTests.Decode(png, width, height, out _), null);

            int Whole(string name, double offset)
            {
                var pixels = (SvgReader.Number(image.Attribute(name)!.Value) + offset) * scale;
                Assert.Equal(Math.Round(pixels), pixels, 0.0001);
                return (int)Math.Round(pixels);
            }
        })];
    }

    private static IEnumerable<(int Width, int Height)> Sizes(XElement file)
    {
        return file.Descendants(s_svg + "image").Select(image => PngSize(Png(image)));
    }

    private static byte[] Png(XElement image)
    {
        const string start = "data:image/png;base64,";
        var data = image.Attribute(s_xlink + "href")!.Value;
        Assert.StartsWith(start, data, StringComparison.Ordinal);
        return Convert.FromBase64String(data[start.Length..]);
    }

    private static (int Width, int Height) PngSize(byte[] png)
    {
        return (System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16)),
            System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20)));
    }

    private static Layer Draw(Picture picture, double scale)
    {
        using var bitmap = Rasterizer.Render(picture, scale, cancellationToken: Token);
        var pixels = new byte[bitmap.Width * bitmap.Height * 4];
        bitmap.CopyPixelsTo(pixels, bitmap.Width * 4);
        return new(0, 0, bitmap.Width, bitmap.Height, pixels, null);
    }

    /// <summary>Paints the layers on white and compares every pixel with a rendering of the whole page.</summary>
    /// <remarks>
    /// A layer rounds its color and its alpha to a byte. Each can move the result by half a level, so every layer may add
    /// one level. One of the 64 samples in a pixel can also fall on the other side of an edge, because the image starts
    /// from another corner. This moves a pixel by up to four more levels, in at most one of a thousand.
    /// <para>
    /// Leave out the pixels that the edge of a clip cuts in two. There the rasterizer cuts each mark, and the file cuts
    /// the finished image. Overlapping marks that are partly transparent then add up differently.
    /// </para>
    /// </remarks>
    private static bool Matches(List<Layer> layers, RasterBitmap reference, double scale)
    {
        var (flipped, count) = (0, reference.Width * reference.Height);
        for (var y = 0; y < reference.Height; y++)
        {
            for (var x = 0; x < reference.Width; x++)
            {
                if (layers.Exists(layer => layer.IsCut(x, y, scale)))
                {
                    continue;
                }

                var color = new Vector3(255);
                foreach (var layer in layers)
                {
                    color = layer.Over(color, x, y, scale);
                }

                var expected = reference.GetRowSpan(y).Slice(x * 4, 3);
                var difference = Vector3.Abs(color - new Vector3(expected[0], expected[1], expected[2]));
                var largest = Math.Max(difference.X, Math.Max(difference.Y, difference.Z));
                if (largest > layers.Count + 4)
                {
                    return false;
                }

                flipped += largest > layers.Count ? 1 : 0;
            }
        }

        return flipped <= count / 1000;
    }

    /// <summary>Straight RGBA pixels at a place on the page.</summary>
    /// <param name="Left">The first column.</param>
    /// <param name="Top">The first row.</param>
    /// <param name="Width">The number of columns.</param>
    /// <param name="Height">The number of rows.</param>
    /// <param name="Pixels">The rows from the top.</param>
    /// <param name="Window">The part of the page where the layer shows, in logical units, or all of it.</param>
    private sealed record Layer(int Left, int Top, int Width, int Height, byte[] Pixels, RectD? Window)
    {
        internal Vector3 Over(Vector3 below, int x, int y, double scale)
        {
            if (x < Left || y < Top || x >= Left + Width || y >= Top + Height)
            {
                return below;
            }

            var i = (((y - Top) * Width) + x - Left) * 4;
            var isHidden = Window is { } window
                && (x < window.X * scale || x >= window.Right * scale || y < window.Y * scale || y >= window.Bottom * scale);
            var alpha = isHidden ? 0 : Pixels[i + 3] / 255f;
            return (new Vector3(Pixels[i], Pixels[i + 1], Pixels[i + 2]) * alpha) + (below * (1 - alpha));
        }

        /// <summary>Says whether an edge of the window passes through a pixel.</summary>
        internal bool IsCut(int x, int y, double scale)
        {
            return Window is { } window
                && (Cuts(window.X, x) || Cuts(window.Right, x) || Cuts(window.Y, y) || Cuts(window.Bottom, y));

            bool Cuts(double edge, int pixel) => edge * scale > pixel && edge * scale < pixel + 1;
        }
    }
}
