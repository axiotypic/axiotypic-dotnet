// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;

namespace Axiotypic.Plot.Tests;

/// <summary>Lists each shape that has a number, with the part that holds it.</summary>
internal sealed class NumberSink : PictureSink
{
    private readonly Stack<string> _parts = new();
    private readonly List<(string? Layer, string Kind, int Item)> _marks = [];

    public static List<(string? Layer, string Kind, int Item)> Read(Picture picture)
    {
        var sink = new NumberSink();
        picture.Replay(sink);
        return sink._marks;
    }

    public override void FillPath(Path2D path, Rgba32 color)
    {
    }

    public override void FillNumberedPath(Path2D path, ReadOnlySpan<int> items, Rgba32 color) => Add("fill", items);

    public override void DrawPath(Path2D path, Pen pen)
    {
    }

    public override void DrawSymbols(Path2D symbol, ReadOnlySpan<PointD> positions, Rgba32? fill, Pen? outline)
    {
    }

    public override void DrawNumberedSymbols(
        Path2D symbol, ReadOnlySpan<PointD> positions, ReadOnlySpan<int> items, Rgba32? fill, Pen? outline) =>
        Add("symbol", items);

    public override bool BeginPicture(Picture picture, Affine2D transform, RectD? clip) => true;

    public override bool BeginNumberedPicture(Picture picture, Affine2D transform, RectD? clip, int item)
    {
        Add("picture", [item]);
        return true;
    }

    public override void EndPicture()
    {
    }

    public override void BeginPart(string name) => _parts.Push(name);

    public override void EndPart() => _ = _parts.Pop();

    private void Add(string kind, ReadOnlySpan<int> items)
    {
        foreach (var item in items)
        {
            _marks.Add((_parts.TryPeek(out var name) ? name : null, kind, item));
        }
    }
}
