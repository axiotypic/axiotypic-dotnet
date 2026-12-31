// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;

namespace Axiotypic.DrawingReader;

/// <summary>Counts the shapes of each named part, under the names of all the parts around it.</summary>
internal sealed class PartSink : PictureSink
{
    private readonly Stack<string> _names = new();

    /// <summary>Gets the shapes of each part. A contour of a path and a copy of a symbol each count as one.</summary>
    public OrderedDictionary<string, int> Shapes { get; } = [];

    public static OrderedDictionary<string, int> Read(Picture picture)
    {
        var sink = new PartSink();
        picture.Replay(sink);
        return sink.Shapes;
    }

    public override void FillPath(Path2D path, Rgba32 color) => Count(path.Commands.Count(PathCommand.Move));

    public override void DrawPath(Path2D path, Pen pen) => Count(path.Commands.Count(PathCommand.Move));

    public override void DrawSymbols(Path2D symbol, ReadOnlySpan<PointD> positions, Rgba32? fill, Pen? outline) =>
        Count(positions.Length);

    public override bool BeginPicture(Picture picture, Affine2D transform, RectD? clip) => true;

    public override void EndPicture()
    {
    }

    public override void BeginPart(string name)
    {
        // Each name ends the path of the names around it.
        _names.Push(_names.TryPeek(out var outer) ? $"{outer} > {name}" : name);
        Shapes[_names.Peek()] = 0;
    }

    public override void EndPart() => _ = _names.Pop();

    private void Count(int shapes)
    {
        if (_names.TryPeek(out var name))
        {
            Shapes[name] += shapes;
        }
    }
}

/// <summary>Takes every mark and does nothing, to measure what a replay itself allocates.</summary>
internal sealed class EmptySink : PictureSink
{
    public int Calls { get; private set; }

    public override void FillPath(Path2D path, Rgba32 color) => Calls++;

    public override void DrawPath(Path2D path, Pen pen) => Calls++;

    public override void DrawSymbols(Path2D symbol, ReadOnlySpan<PointD> positions, Rgba32? fill, Pen? outline) => Calls++;

    public override bool BeginPicture(Picture picture, Affine2D transform, RectD? clip)
    {
        Calls++;
        return true;
    }

    public override void EndPicture()
    {
    }
}
