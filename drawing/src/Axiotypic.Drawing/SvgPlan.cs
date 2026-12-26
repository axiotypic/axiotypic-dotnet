// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;

namespace Axiotypic.Drawing;

/// <summary>
/// Finds what an SVG file should define once and refer to, where each picture is measured from and how many decimals
/// each part needs, before any of it is written.
/// </summary>
internal sealed class SvgPlan
{
    // Neither type compares by value, so each object counts as itself.
    private readonly Dictionary<Picture, Part> _pictures = [];
    private readonly Dictionary<Path2D, Part> _symbols = [];
    private readonly Dictionary<string, string> _clips = [];
    private readonly int _depth;

    internal SvgPlan(Picture root)
    {
        var order = new List<Picture>();
        AddWithChildren(root, order);
        order.Reverse();
        _pictures[root].Scale = 1;
        _pictures[root].Focus = new(root.Size.Width / 2, root.Size.Height / 2);

        // Every picture now comes after all the pictures that it is placed in, so its own part is final here.
        foreach (var picture in order)
        {
            var part = _pictures[picture];
            _depth = Math.Max(_depth, part.Depth);
            foreach (var command in picture.Commands)
            {
                switch (command)
                {
                    case PictureCommand.Symbols symbols:
                        AddSymbol(symbols, part.Scale);
                        break;
                    case PictureCommand.Nested nested:
                        _pictures[nested.Picture].Place(nested, part);
                        break;
                    default:
                        break;
                }
            }
        }

        foreach (var picture in order)
        {
            var part = _pictures[picture];
            if (part.Uses > 1)
            {
                Shared.Add(picture);
                part.Id = $"picture{Shared.Count}";
            }

            foreach (var nested in picture.Commands.OfType<PictureCommand.Nested>())
            {
                if (ClipOf(nested) is { } shape && _clips.TryAdd(shape, $"clip{Clips.Count + 1}"))
                {
                    Clips.Add((shape, _clips[shape]));
                }
            }
        }
    }

    /// <summary>Gets the shapes that symbols repeat, in the order of their names.</summary>
    internal List<Path2D> Symbols { get; } = [];

    /// <summary>Gets the path data of each clip and the name that the file gives it.</summary>
    internal List<(string Shape, string Id)> Clips { get; } = [];

    /// <summary>Gets the pictures that are placed more than once.</summary>
    internal List<Picture> Shared { get; } = [];

    /// <summary>Lists the texts of a picture and the pictures inside it, in paint order.</summary>
    /// <remarks>A picture that is placed more than once counts only the first time.</remarks>
    internal static List<string> TextsOf(Picture root)
    {
        var texts = new List<string>();
        var seen = new HashSet<Picture> { root };
        var open = new Stack<(Picture Picture, int Next)>();
        open.Push((root, 0));
        while (open.TryPop(out var place))
        {
            var (picture, next) = place;
            if (next == picture.Commands.Length)
            {
                continue;
            }

            open.Push((picture, next + 1));
            if (picture.Commands[next] is PictureCommand.Nested nested)
            {
                if (nested.Text is not null)
                {
                    texts.Add(nested.Text);
                }

                if (seen.Add(nested.Picture))
                {
                    open.Push((nested.Picture, 0));
                }
            }
        }

        return texts;
    }

    /// <summary>Gets the most that a picture is enlarged on the page. It can be too high, but never too low.</summary>
    internal double ScaleOf(Picture picture)
    {
        return _pictures[picture].Scale;
    }

    internal double ScaleOf(Path2D symbol)
    {
        return _symbols[symbol].Scale;
    }

    /// <summary>Gets the point that the file measures a picture from.</summary>
    internal PointD OriginOf(Picture picture)
    {
        return _pictures[picture].Origin;
    }

    /// <summary>Gets whether a pen goes around any copy of a symbol.</summary>
    internal bool IsOutlined(Path2D symbol)
    {
        return _symbols[symbol].IsOutlined;
    }

    /// <summary>Gets the name of a picture that is placed more than once, or <see langword="null"/>.</summary>
    internal string? IdOf(Picture picture)
    {
        return _pictures[picture].Id;
    }

    internal string IdOf(Path2D symbol)
    {
        return _symbols[symbol].Id!;
    }

    /// <summary>Gets the name of the clip around a nested picture, or <see langword="null"/>.</summary>
    internal string? IdOfClip(PictureCommand.Nested nested)
    {
        return ClipOf(nested) is { } shape ? _clips[shape] : null;
    }

    /// <summary>
    /// Gets the value of the transform attribute of a nested picture, or <see langword="null"/> if it would change
    /// nothing.
    /// </summary>
    internal string? TransformOf(PictureCommand.Nested nested, Picture parent)
    {
        var (inner, outer) = (_pictures[nested.Picture], _pictures[parent]);
        var transform = SvgOrigin.Move(nested.Transform, inner.Origin, outer.Origin);
        var decimals = SvgNumber.TransformDecimals(
            transform, outer.Scale, nested.Picture.InkBounds!.Value, inner.Origin, _depth);
        double[] numbers =
            [transform.M11, transform.M12, transform.M21, transform.M22, transform.OffsetX, transform.OffsetY];

        // Compare the rounded text. A turn and its opposite can leave a factor one digit away from 1 on some platforms.
        return Array.ConvertAll(numbers, number => SvgNumber.Format(number, decimals)) switch
        {
            ["1", "0", "0", "1", "0", "0"] => null,
            ["1", "0", "0", "1", var x, var y] => $"translate({x} {y})",
            var all => $"matrix({string.Join(' ', all)})",
        };
    }

    /// <summary>Gets the path data of the clip around a nested picture, or <see langword="null"/>.</summary>
    /// <remarks>
    /// A huge number is the way to leave one side of a clip open, but viewers lose a clip with such an edge. Edges far
    /// outside the ink therefore move closer to it. They stay too far away to share a pixel with it.
    /// </remarks>
    private string? ClipOf(PictureCommand.Nested nested)
    {
        if (nested.Clip is not { } clip)
        {
            return null;
        }

        var part = _pictures[nested.Picture];
        var ink = nested.Picture.InkBounds!.Value;
        var margin = Math.Max(10_000 / part.Scale, 10 * Math.Max(ink.Width, ink.Height));
        var decimals = SvgNumber.PositionDecimals(part.Scale);
        var left = SvgNumber.Format(Math.Max(clip.X, ink.X - margin) - part.Origin.X, decimals);
        var top = SvgNumber.Format(Math.Max(clip.Y, ink.Y - margin) - part.Origin.Y, decimals);
        var right = SvgNumber.Format(Math.Min(clip.Right, ink.Right + margin) - part.Origin.X, decimals);
        var bottom = SvgNumber.Format(Math.Min(clip.Bottom, ink.Bottom + margin) - part.Origin.Y, decimals);
        return $"M{left} {top}L{right} {top}L{right} {bottom}L{left} {bottom}Z";
    }

    /// <summary>Lists a picture after all the pictures inside it, each of them once.</summary>
    private void AddWithChildren(Picture picture, List<Picture> order)
    {
        // Running out of stack would end the process. This throws an exception first.
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (!_pictures.TryAdd(picture, new Part()))
        {
            return;
        }

        // Go backward, because the caller reverses the list. Each picture then comes before the pictures inside it.
        for (var i = picture.Commands.Length - 1; i >= 0; i--)
        {
            if (picture.Commands[i] is PictureCommand.Nested nested)
            {
                AddWithChildren(nested.Picture, order);
            }
        }

        order.Add(picture);
    }

    private void AddSymbol(PictureCommand.Symbols symbols, double scale)
    {
        if (!_symbols.TryGetValue(symbols.Symbol, out var part))
        {
            Symbols.Add(symbols.Symbol);
            part = new Part { Id = $"symbol{Symbols.Count}" };
            _symbols.Add(symbols.Symbol, part);
        }

        part.Scale = Math.Max(part.Scale, scale);
        part.IsOutlined |= symbols.Outline is not null;
    }

    /// <summary>What the file needs to know about a picture or a symbol.</summary>
    private sealed class Part
    {
        private PointD _origin;
        private double _distance;
        private double _stretch = 1;

        internal double Scale { get; set; }

        /// <summary>Gets or sets a point of the picture that shows on the page, or lies nearest to it.</summary>
        internal PointD Focus { get; set; }

        /// <summary>Gets where the file measures the picture from. It is final once every copy is placed.</summary>
        internal PointD Origin
        {
            get
            {
                // Near the largest double, the sums that a new origin needs could overflow. The old one is safe.
                var largest = Math.Max(Math.Abs(_origin.X), Math.Abs(_origin.Y)) * _stretch;
                return largest < 1e290 ? _origin : default;
            }
        }

        /// <summary>Gets the most transforms that apply to the picture.</summary>
        internal int Depth { get; private set; }

        internal int Uses { get; private set; }

        internal bool IsOutlined { get; set; }

        internal string? Id { get; set; }

        internal void Place(PictureCommand.Nested nested, Part parent)
        {
            var transform = nested.Transform;
            var stretch = SvgNumber.Stretch(transform);
            _stretch = Math.Max(_stretch, stretch);
            Scale = Math.Max(Scale, parent.Scale * stretch);
            Depth = Math.Max(Depth, parent.Depth + 1);
            Uses++;

            // Copies of a picture share one origin. The copy that shows furthest from the old origin needs it most.
            var focus = SvgOrigin.FindFocus(nested, parent.Focus);
            var scaleX = parent.Scale * double.Hypot(transform.M11, transform.M12);
            var scaleY = parent.Scale * double.Hypot(transform.M21, transform.M22);
            var distance = Math.Max(Math.Abs(focus.X) * scaleX, Math.Abs(focus.Y) * scaleY);
            if (Uses == 1 || distance > _distance)
            {
                _distance = distance;
                Focus = focus;
                _origin = new(SvgOrigin.Choose(focus.X, scaleX), SvgOrigin.Choose(focus.Y, scaleY));
            }
        }
    }
}
