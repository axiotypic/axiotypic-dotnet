// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;

namespace Axiotypic.DrawingReader;

/// <summary>Lists the symbols and pictures that one picture holds, without looking into those pictures.</summary>
internal sealed class LevelSink : PictureSink
{
    public List<(Path2D Symbol, bool IsOutlined)> Symbols { get; } = [];

    public List<(Picture Picture, Affine2D Transform, RectD? Clip)> Children { get; } = [];

    public bool HasText { get; private set; }

    public static LevelSink Read(Picture picture)
    {
        var level = new LevelSink();
        picture.Replay(level);
        return level;
    }

    public override void FillPath(Path2D path, Rgba32 color)
    {
    }

    public override void DrawPath(Path2D path, Pen pen)
    {
    }

    public override void DrawSymbols(Path2D symbol, ReadOnlySpan<PointD> positions, Rgba32? fill, Pen? outline)
    {
        Symbols.Add((symbol, outline is not null));
    }

    public override bool BeginPicture(Picture picture, Affine2D transform, RectD? clip)
    {
        Children.Add((picture, transform, clip));
        return false;
    }

    public override void EndPicture()
    {
    }

    public override bool BeginText(string text, Picture outlines, PointD baseline)
    {
        HasText = true;
        return base.BeginText(text, outlines, baseline);
    }
}

/// <summary>Lists the texts in paint order. A picture that is placed more than once counts only the first time.</summary>
internal sealed class TextSink : PictureSink
{
    private readonly HashSet<Picture> _seen = [];
    private readonly List<string> _texts = [];

    public static List<string> TextsOf(Picture picture)
    {
        var sink = new TextSink();
        _ = sink._seen.Add(picture);
        picture.Replay(sink);
        return sink._texts;
    }

    public override void FillPath(Path2D path, Rgba32 color)
    {
    }

    public override void DrawPath(Path2D path, Pen pen)
    {
    }

    public override void DrawSymbols(Path2D symbol, ReadOnlySpan<PointD> positions, Rgba32? fill, Pen? outline)
    {
    }

    public override bool BeginPicture(Picture picture, Affine2D transform, RectD? clip) => _seen.Add(picture);

    public override void EndPicture()
    {
    }

    public override bool BeginText(string text, Picture outlines, PointD baseline)
    {
        _texts.Add(text);
        return base.BeginText(text, outlines, baseline);
    }
}
