// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;

namespace Axiotypic.DrawingReader;

/// <summary>Finds what the file defines once, and how much each picture is enlarged. It reads one picture at a time.</summary>
internal sealed class SvgPlan
{
    // Pictures and paths do not compare by value, so each object counts as itself.
    private readonly Dictionary<Picture, Use> _pictures = [];
    private readonly Dictionary<Picture, LevelSink> _levels = [];

    public SvgPlan(Picture root)
    {
        var order = FindOrder(root);
        _pictures[root].Scale = 1;
        foreach (var picture in order)
        {
            var (level, own) = (_levels[picture], _pictures[picture]);
            Depth = Math.Max(Depth, own.Depth);
            HasText |= level.HasText;
            CheckDistance(picture, own.Scale);
            foreach (var (symbol, isOutlined) in level.Symbols)
            {
                if (!Symbols.TryGetValue(symbol, out var use))
                {
                    Symbols.Add(symbol, use = new() { Id = $"symbol{Symbols.Count + 1}" });
                }

                use.Scale = Math.Max(use.Scale, own.Scale);
                use.IsOutlined |= isOutlined;
            }

            foreach (var (child, transform, _) in level.Children)
            {
                var use = _pictures[child];
                use.Scale = Math.Max(use.Scale, own.Scale * SvgNumber.Stretch(transform));
                use.Depth = Math.Max(use.Depth, own.Depth + 1);
                use.Count++;
            }
        }

        foreach (var picture in order)
        {
            if (_pictures[picture].Count > 1)
            {
                Shared.Add(picture);
                _pictures[picture].Id = $"picture{Shared.Count}";
            }

            foreach (var (child, _, clip) in _levels[picture].Children)
            {
                if (clip is { } area)
                {
                    _ = Clips.TryAdd(ShapeOf(child, area), $"clip{Clips.Count + 1}");
                }
            }
        }
    }

    public int Depth { get; }

    public bool HasText { get; }

    public OrderedDictionary<Path2D, Use> Symbols { get; } = [];

    /// <summary>Gets the name of each clip by its path data.</summary>
    public OrderedDictionary<string, string> Clips { get; } = [];

    /// <summary>Gets the pictures that are placed more than once.</summary>
    public List<Picture> Shared { get; } = [];

    public double ScaleOf(Picture picture) => _pictures[picture].Scale;

    public string? IdOf(Picture picture) => _pictures[picture].Id;

    public string ShapeOf(Picture picture, RectD clip)
    {
        var (ink, scale) = (picture.InkBounds!.Value, ScaleOf(picture));
        var margin = Math.Max(10_000 / scale, 10 * Math.Max(ink.Width, ink.Height));
        var decimals = SvgNumber.PositionDecimals(scale);
        var left = SvgNumber.Format(Math.Max(clip.X, ink.X - margin), decimals);
        var top = SvgNumber.Format(Math.Max(clip.Y, ink.Y - margin), decimals);
        var right = SvgNumber.Format(Math.Min(clip.Right, ink.Right + margin), decimals);
        var bottom = SvgNumber.Format(Math.Min(clip.Bottom, ink.Bottom + margin), decimals);
        return $"M{left} {top}L{right} {top}L{right} {bottom}L{left} {bottom}Z";
    }

    public string? TransformOf(Picture picture, Affine2D transform, Picture parent)
    {
        var decimals = SvgNumber.TransformDecimals(transform, ScaleOf(parent), picture.InkBounds!.Value, default, Depth);
        var (a, b) = (Format(transform.M11), Format(transform.M12));
        var (c, d) = (Format(transform.M21), Format(transform.M22));
        var (x, y) = (Format(transform.OffsetX), Format(transform.OffsetY));
        return (a, b, c, d) != ("1", "0", "0", "1") ? $"matrix({a} {b} {c} {d} {x} {y})"
            : x == "0" && y == "0" ? null
            : $"translate({x} {y})";

        string Format(double value) => value is 0 or 1 ? value == 0 ? "0" : "1" : SvgNumber.Format(value, decimals);
    }

    /// <summary>Reads each picture once, and puts it after all the pictures that it is placed in.</summary>
    private List<Picture> FindOrder(Picture root)
    {
        // Visit siblings backward, so that the reversed order is that of painting where it can be. The stack is explicit because
        // pictures can be nested more deeply than calls.
        var order = new List<Picture>();
        var open = new Stack<(Picture Picture, int Next)>();
        Open(root);
        while (open.TryPop(out var place))
        {
            var (picture, next) = place;
            if (next == 0)
            {
                order.Add(picture);
                continue;
            }

            open.Push((picture, next - 1));
            var child = _levels[picture].Children[next - 1].Picture;
            if (!_levels.ContainsKey(child))
            {
                Open(child);
            }
        }

        order.Reverse();
        return order;

        void Open(Picture picture)
        {
            var level = LevelSink.Read(picture);
            _pictures.Add(picture, new());
            _levels.Add(picture, level);
            open.Push((picture, level.Children.Count));
        }
    }

    private static void CheckDistance(Picture picture, double scale)
    {
        if (picture.InkBounds is { } ink
            && scale * Math.Max(Math.Max(-ink.X, ink.Right), Math.Max(-ink.Y, ink.Bottom)) > 10_000)
        {
            throw new NotSupportedException("The writer measures a picture this far from its origin from another point. This sink does not.");
        }
    }

    internal sealed class Use
    {
        public double Scale { get; set; }

        public int Depth { get; set; }

        public int Count { get; set; }

        public bool IsOutlined { get; set; }

        public string? Id { get; set; }
    }
}
