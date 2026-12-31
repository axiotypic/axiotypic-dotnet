// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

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
        layer.DrawPicture(child.Build(), Affine2D.Translation(5, 0), new(0, 0, 4, 4));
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
        path.MoveTo(new(0, 0));
        path.LineTo(new(1, 0));
        path.LineTo(new(1, 1));
        path.Close();
        return path.Build();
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

        public override void FillPath(Path2D path, Rgba32 color) => Events.Add("fill");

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
}
