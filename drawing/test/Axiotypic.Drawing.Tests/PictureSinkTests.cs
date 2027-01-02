// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using Axiotypic.Testing;

namespace Axiotypic.Drawing.Tests;

public class PictureSinkTests
{
    private static readonly SizeD s_page = new(100, 100);

    [Fact]
    public void MarksArriveInPaintOrderWithTheirPicturesAndParts()
    {
        var pen = new Pen(Colors.Black, 2);
        var child = new PictureBuilder(s_page);
        child.FillRectangle(new(0, 0, 10, 10), Colors.Red);
        var layer = new PictureBuilder(s_page);
        layer.DrawPicture(child.Build(), Affine2D.CreateTranslation(5, 0), new(0, 0, 4, 4));
        layer.DrawSymbols(Square(), [new(1, 1), new(2, 2)], Colors.Transparent, pen);
        var page = new PictureBuilder(s_page);
        page.DrawLine(new(0, 0), new(1, 1), pen);
        page.DrawPart(layer.Build(), "layer");
        page.DrawOutlinedText(child.Build(), new(7, 8), "word");

        Assert.Equal(
            ["draw", "[layer", "(5,0 clip 4", "fill", ")", "2 symbols, fill no, outline yes", "layer]", "\"word\" 7,8", "(7,8 clip no", "fill", ")"],
            Read(page.Build()));
    }

    [Fact]
    public void APictureThatTheSinkDeclinesSendsNothingMore()
    {
        var child = new PictureBuilder(s_page);
        child.DrawPart(Filled(), "inside");
        var page = new PictureBuilder(s_page);
        page.DrawPicture(child.Build(), Affine2D.Identity);
        page.DrawPart(Filled(), "after");

        Assert.Equal(["(0,0 clip no", "[after", "fill", "after]"], Read(page.Build(), looksInside: false));
    }

    [Fact]
    public void AFailedCallbackEndsReplayWithoutClosingOpenPicturesOrParts()
    {
        var child = new PictureBuilder(s_page);
        child.DrawPart(Filled(), "inside");
        var page = new PictureBuilder(s_page);
        page.DrawPicture(child.Build(), Affine2D.Identity);
        page.DrawPart(Filled(), "after");
        var failure = new InvalidOperationException("Cannot fill this path.");
        var sink = new RecordingSink { FillError = failure };

        Assert.Same(failure, Assert.Throws<InvalidOperationException>(() => page.Build().Replay(sink)));
        Assert.Equal(["(0,0 clip no", "[inside", "fill"], sink.Events);
    }

    [Fact]
    public void AnEmptyPartAtTheEndOfAnotherStaysOnItsOwnSide()
    {
        var empty = new PictureBuilder(s_page).Build();
        var withEmpty = new PictureBuilder(s_page);
        withEmpty.DrawPart(Filled(), "square");
        var withoutEmpty = withEmpty.Build();
        withEmpty.DrawPart(empty, "empty");
        var inside = new PictureBuilder(s_page);
        inside.DrawPart(withEmpty.Build(), "all");
        var after = new PictureBuilder(s_page);
        after.DrawPart(withoutEmpty, "all");
        after.DrawPart(empty, "empty");

        Assert.Equal(["[all", "[square", "fill", "square]", "[empty", "empty]", "all]"], Read(inside.Build()));
        Assert.Equal(["[all", "[square", "fill", "square]", "all]", "[empty", "empty]"], Read(after.Build()));
    }

    [Fact]
    public void ShapesArriveWithTheirItemNumbers()
    {
        var page = Numbered();

        Assert.Equal(["fill 7,7", "2 symbols 3,-1", "1 symbols 4", "(item 5", "fill", ")"], NumberSink.Read(page));

        // A part keeps the numbers of its marks.
        var outer = new PictureBuilder(s_page);
        outer.DrawPart(page, "part");
        Assert.Equal(NumberSink.Read(page), NumberSink.Read(outer.Build()));
    }

    [Fact]
    public void ASinkWithoutNumbersGetsTheSameMarks()
    {
        Assert.Equal(
            ["fill", "2 symbols, fill yes, outline no", "1 symbols, fill yes, outline yes", "(0,0 clip 5", "fill", ")"],
            Read(Numbered()));
    }

    [Fact]
    public void ItemNumbersDoNotChangeTheSvgFile()
    {
        var plain = new PictureBuilder(s_page);
        plain.FillPath(TwoSquares(), Colors.Red);
        plain.DrawSymbols(Square(), [new(1, 1), new(2, 2)], Colors.Red);
        plain.DrawSymbols(Square(), [new(3, 3)], Colors.Red, new(Colors.Black, 1));
        plain.DrawPicture(Filled(), Affine2D.Identity, new(0, 0, 5, 5));

        Assert.Equal(Svg(plain.Build()), Svg(Numbered()));

        static string Svg(Picture picture)
        {
            using var stream = new MemoryStream();
            SvgWriter.Write(picture, stream);
            return Encoding.UTF8.GetString(stream.ToArray());
        }
    }

    [Fact]
    public void EachShapeNeedsOneItemNumber()
    {
        var builder = new PictureBuilder(s_page);
        var pen = new Pen(Colors.Black, 1);

        _ = Assert.Throws<ArgumentException>("items", () => builder.FillNumberedPath(TwoSquares(), [1], Colors.Red));
        _ = Assert.Throws<ArgumentException>("items", () => builder.FillNumberedPath(TwoSquares(), [], Colors.Red));
        _ = Assert.Throws<ArgumentException>("items", () => builder.DrawNumberedSymbols(Square(), [new(1, 1)], [1, 2], Colors.Red));
        _ = Assert.Throws<ArgumentException>("items", () => builder.DrawNumberedSymbols(Square(), [new(1, 1)], [], Colors.Red, pen));

        // It is a mistake even where the marks would show nothing.
        _ = Assert.Throws<ArgumentException>("items", () => builder.FillNumberedPath(TwoSquares(), [1], Colors.Transparent));
        _ = Assert.Throws<ArgumentNullException>("items", () => builder.FillNumberedPath(Square(), null!, Colors.Red));
        _ = Assert.Throws<ArgumentNullException>("items", () => builder.DrawNumberedSymbols(Square(), new PointD[1], null!, Colors.Red));
        _ = Assert.Throws<ArgumentNullException>("items", () => builder.DrawNumberedSymbols(Square(), new PointD[1], null!, Colors.Red, pen));
        Assert.Null(builder.Build().InkBounds);
    }

    [Fact]
    public void MarksWithoutNumbersCanLeaveTheirTypesOut()
    {
        // Another overload of either method can make these ambiguous, so this must compile as it is.
        PointD[] positions = [new(1, 1), new(2, 2)];
        var builder = new PictureBuilder(s_page);
        builder.DrawSymbols(Square(), positions, new(255, 0, 0, 255), new(Colors.Black, 1));
        builder.DrawSymbols(Square(), positions.AsSpan(), new(255, 0, 0, 255), new(Colors.Black, 1));
        builder.DrawSymbols(Square(), [new(3, 3)], default, new(Colors.Black, 1));
        var fill = builder.FillPath;
        fill(Square(), Colors.Red);

        Assert.Equal(
            ["2 symbols, fill yes, outline yes", "2 symbols, fill yes, outline yes", "1 symbols, fill no, outline yes", "fill"],
            Read(builder.Build()));
    }

    [Fact]
    public void PositionsAndItemNumbersCanEachBeAnArrayOrWrittenInTheCall()
    {
        PointD[] positions = [new(1, 1), new(2, 2)];
        int[] items = [7, 9];
        var pen = new Pen(Colors.Black, 1);
        var builder = new PictureBuilder(s_page);
        builder.DrawNumberedSymbols(Square(), positions, items, Colors.Red);
        builder.DrawNumberedSymbols(Square(), positions, [7, 9], Colors.Red);
        builder.DrawNumberedSymbols(Square(), [new(1, 1), new(2, 2)], items, Colors.Red);
        builder.DrawNumberedSymbols(Square(), positions.AsSpan(), [7, 9], Colors.Red);
        builder.DrawNumberedSymbols(Square(), positions, items.AsSpan(), Colors.Red);
        builder.DrawNumberedSymbols(Square(), positions, items, Colors.Red, pen);
        builder.DrawNumberedSymbols(Square(), positions, [7, 9], Colors.Red, pen);
        builder.DrawNumberedSymbols(Square(), [new(1, 1), new(2, 2)], items, Colors.Red, pen);
        builder.DrawNumberedSymbols(Square(), positions.AsSpan(), [7, 9], Colors.Red, pen);
        builder.DrawNumberedSymbols(Square(), positions, items.AsSpan(), Colors.Red, pen);

        // Reusing the caller's array cannot renumber earlier shapes.
        Array.Clear(items);
        Assert.Equal(Enumerable.Repeat("2 symbols 7,9", 10), NumberSink.Read(builder.Build()));
    }

    [Fact]
    public void OnlyRecordedContoursNeedItemNumbers()
    {
        var path = new PathBuilder();
        path.MoveTo(new(50, 50));
        AddSquare(path, 0);
        path.MoveTo(new(60, 60));
        var page = new PictureBuilder(s_page);
        int[] items = [7];
        page.FillNumberedPath(path.Build(), items, Colors.Blue);
        items[0] = 9;

        Assert.Equal(["fill 7"], NumberSink.Read(page.Build()));
    }

    [Fact]
    public void ANestedPictureThatShowsNothingDoesNotArriveAndNorDoItsParts()
    {
        var points = new PictureBuilder(s_page);
        points.DrawPart(new PictureBuilder(s_page).Build(), "points");
        var hidden = new PictureBuilder(s_page);
        hidden.DrawPart(Filled(), "square");

        var page = new PictureBuilder(s_page);
        page.DrawPicture(points.Build(), Affine2D.Identity);
        page.DrawPicture(hidden.Build(), Affine2D.Identity, new(50, 50, 10, 10));
        page.DrawPart(points.Build(), "after");

        Assert.Equal(["[points", "points]"], Read(points.Build()));
        Assert.Equal(["[after", "[points", "points]", "after]"], Read(page.Build()));
    }

    [Fact]
    public void DeepNestingDoesNotUseUpTheStack()
    {
        const int Levels = 100_000;
        var picture = Filled();
        for (var i = 0; i < Levels; i++)
        {
            var outer = new PictureBuilder(s_page);
            outer.DrawPicture(picture, Affine2D.Identity);
            picture = outer.Build();
        }

        Assert.Equal((2 * Levels) + 1, Read(picture).Count);
    }

    [Fact]
    public void TheNumberOfMarksDoesNotChangeWhatAReplayAllocates()
    {
        var sink = new RecordingSink { IsQuiet = true };
        Assert.Equal(0, Allocated(Page(100_000, isNested: false)));
        Assert.Equal(Allocated(Page(1, isNested: true)), Allocated(Page(100_000, isNested: true)));

        long Allocated(Picture picture)
        {
            picture.Replay(sink);
            var before = AllocationCounter.Start();
            picture.Replay(sink);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        static Picture Page(int marks, bool isNested)
        {
            var builder = new PictureBuilder(s_page);
            builder.DrawSymbols(Square(), new PointD[marks], Colors.Red);
            builder.DrawNumberedSymbols(Square(), new PointD[marks], new int[marks], Colors.Red);
            var page = new PictureBuilder(s_page);
            page.DrawPicture(builder.Build(), Affine2D.Identity);
            return (isNested ? page : builder).Build();
        }
    }

    private static List<string> Read(Picture picture, bool looksInside = true)
    {
        var sink = new RecordingSink { LooksInside = looksInside };
        picture.Replay(sink);
        return sink.Events;
    }

    private static Path2D Square()
    {
        var path = new PathBuilder();
        AddSquare(path, 0);
        return path.Build();
    }

    private static Path2D TwoSquares()
    {
        var path = new PathBuilder();
        AddSquare(path, 0);
        AddSquare(path, 10);
        return path.Build();
    }

    private static void AddSquare(PathBuilder path, double left)
    {
        path.MoveTo(new(left, 0));
        path.LineTo(new(left + 1, 0));
        path.LineTo(new(left + 1, 1));
        path.Close();
    }

    private static Picture Numbered()
    {
        var builder = new PictureBuilder(s_page);
        builder.FillNumberedPath(TwoSquares(), [7, 7], Colors.Red);
        builder.DrawNumberedSymbols(Square(), [new(1, 1), new(2, 2)], [3, -1], Colors.Red);
        builder.DrawNumberedSymbols(Square(), [new(3, 3)], [4], Colors.Red, new(Colors.Black, 1));
        builder.DrawNumberedPicture(Filled(), Affine2D.Identity, new(0, 0, 5, 5), 5);
        return builder.Build();
    }

    private static Picture Filled()
    {
        var builder = new PictureBuilder(s_page);
        builder.FillRectangle(new(0, 0, 10, 10), Colors.Red);
        return builder.Build();
    }

    private sealed class RecordingSink : PictureSink
    {
        private readonly Stack<string> _parts = new();

        public List<string> Events { get; } = [];

        public bool LooksInside { get; init; } = true;

        public bool IsQuiet { get; init; }

        public InvalidOperationException? FillError { get; init; }

        public override void FillPath(Path2D path, Rgba32 color)
        {
            Events.Add("fill");
            if (FillError is not null)
            {
                throw FillError;
            }
        }

        public override void DrawPath(Path2D path, Pen pen) => Events.Add("draw");

        public override void DrawSymbols(Path2D symbol, ReadOnlySpan<PointD> positions, Rgba32? fill, Pen? outline)
        {
            if (!IsQuiet)
            {
                Events.Add($"{positions.Length} symbols, fill {(fill is null ? "no" : "yes")}, outline {(outline is null ? "no" : "yes")}");
            }
        }

        public override bool BeginPicture(Picture picture, Affine2D transform, RectD? clip)
        {
            if (!IsQuiet)
            {
                Events.Add($"({transform.OffsetX},{transform.OffsetY} clip {clip?.Width.ToString("R", null) ?? "no"}");
            }

            return LooksInside;
        }

        public override void EndPicture()
        {
            if (!IsQuiet)
            {
                Events.Add(")");
            }
        }

        public override bool BeginText(string text, Picture outlines, PointD baseline)
        {
            Events.Add($"\"{text}\" {baseline.X},{baseline.Y}");
            return base.BeginText(text, outlines, baseline);
        }

        public override void BeginPart(string name)
        {
            _parts.Push(name);
            Events.Add($"[{name}");
        }

        public override void EndPart() => Events.Add($"{_parts.Pop()}]");
    }

    private sealed class NumberSink : PictureSink
    {
        private readonly List<string> _events = [];

        public static List<string> Read(Picture picture)
        {
            var sink = new NumberSink();
            picture.Replay(sink);
            return sink._events;
        }

        public override void FillPath(Path2D path, Rgba32 color) => _events.Add("fill");

        public override void FillNumberedPath(Path2D path, ReadOnlySpan<int> items, Rgba32 color) =>
            _events.Add($"fill {string.Join(',', items.ToArray())}");

        public override void DrawPath(Path2D path, Pen pen) => _events.Add("draw");

        public override void DrawSymbols(Path2D symbol, ReadOnlySpan<PointD> positions, Rgba32? fill, Pen? outline) =>
            _events.Add($"{positions.Length} symbols");

        public override void DrawNumberedSymbols(
            Path2D symbol, ReadOnlySpan<PointD> positions, ReadOnlySpan<int> items, Rgba32? fill, Pen? outline) =>
            _events.Add($"{positions.Length} symbols {string.Join(',', items.ToArray())}");

        public override bool BeginPicture(Picture picture, Affine2D transform, RectD? clip)
        {
            _events.Add("(");
            return true;
        }

        public override bool BeginNumberedPicture(Picture picture, Affine2D transform, RectD? clip, int item)
        {
            _events.Add($"(item {item}");
            return true;
        }

        public override void EndPicture() => _events.Add(")");
    }
}
