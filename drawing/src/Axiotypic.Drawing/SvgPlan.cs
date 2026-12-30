// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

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
    private readonly Dictionary<PictureCommand.Nested, string> _clipIds = new(ReferenceEqualityComparer.Instance);
    private readonly string? _idPrefix;

    internal SvgPlan(Picture root, string? idPrefix)
    {
        _idPrefix = idPrefix;
        var order = OrderPictures(root);
        _pictures[root].Scale = 1;
        _pictures[root].Focus = new(root.Size.Width / 2, root.Size.Height / 2);

        // Every picture now comes after all the pictures that it is placed in, so its own part is final here.
        foreach (var picture in order)
        {
            var part = _pictures[picture];
            Depth = Math.Max(Depth, part.Depth);
            foreach (var command in picture.Commands)
            {
                switch (command)
                {
                    case PictureCommand.Symbols symbols:
                        AddSymbol(symbols, part.Scale);
                        break;
                    case PictureCommand.Nested nested:
                        HasText |= nested.Text is not null;
                        _pictures[nested.Picture].Place(nested, part);
                        break;
                    default:
                        break;
                }
            }
        }

        var ids = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var picture in order)
        {
            var part = _pictures[picture];
            if (part.Uses > 1)
            {
                Shared.Add(picture);
                part.Id = $"{idPrefix}picture{Shared.Count}";
            }

            foreach (var command in picture.Commands)
            {
                if (command is not PictureCommand.Nested { Clip: { } clip } nested)
                {
                    continue;
                }

                // Clips with the same path share a definition. Save the name so writing a copy need not format
                // its four edges again.
                var shape = ClipOf(nested.Picture, clip);
                if (!ids.TryGetValue(shape, out var id))
                {
                    id = $"{idPrefix}clip{Clips.Count + 1}";
                    ids.Add(shape, id);
                    Clips.Add((shape, id));
                }

                _clipIds[nested] = id;
            }
        }
    }

    /// <summary>Gets the most pictures nested inside one another, excluding the page itself.</summary>
    internal int Depth { get; }

    /// <summary>Gets whether any picture has labels to include in the description.</summary>
    internal bool HasText { get; }

    /// <summary>Gets the shapes that symbols repeat, in the order of their names.</summary>
    internal List<Path2D> Symbols { get; } = [];

    /// <summary>Gets the path data of each clip and the name that the file gives it.</summary>
    internal List<(string Shape, string Id)> Clips { get; } = [];

    /// <summary>Gets the pictures that are placed more than once.</summary>
    internal List<Picture> Shared { get; } = [];

    /// <summary>Lists the texts of a picture and the pictures inside it, in paint order.</summary>
    /// <remarks>A picture that is placed more than once counts only the first time.</remarks>
    internal static IEnumerable<string> TextsOf(Picture root)
    {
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
                    yield return nested.Text;
                }

                if (seen.Add(nested.Picture))
                {
                    open.Push((nested.Picture, 0));
                }
            }
        }
    }

    /// <summary>Gets an upper estimate of how much the picture is enlarged on the page.</summary>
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
        return nested.Clip is null ? null : _clipIds[nested];
    }

    /// <summary>
    /// Gets the value of the transform attribute of a nested picture, or <see langword="null"/> if it would change
    /// nothing.
    /// </summary>
    internal string? TransformOf(PictureCommand.Nested nested, Picture parent)
    {
        var (inner, outer) = (_pictures[nested.Picture], _pictures[parent]);
        if (nested.Transform == Affine2D.Identity && inner.Origin == outer.Origin)
        {
            return null;
        }

        var transform = SvgOrigin.Move(nested.Transform, inner.Origin, outer.Origin);
        var decimals = SvgNumber.TransformDecimals(
            transform, outer.Scale, nested.Picture.InkBounds!.Value, inner.Origin, Depth);
        var (a, b) = (Format(transform.M11), Format(transform.M12));
        var (c, d) = (Format(transform.M21), Format(transform.M22));
        var (x, y) = (Format(transform.OffsetX), Format(transform.OffsetY));

        // Compare the rounded text. A turn and its opposite can leave a factor one digit away from 1 on some platforms.
        if ((a, b, c, d) == ("1", "0", "0", "1"))
        {
            return x == "0" && y == "0" ? null : $"translate({x} {y})";
        }

        return $"matrix({a} {b} {c} {d} {x} {y})";

        string Format(double value)
        {
            return value switch
            {
                0 => "0",
                1 => "1",
                _ => SvgNumber.Format(value, decimals),
            };
        }
    }

    /// <summary>Gets the path data of the clip around a nested picture.</summary>
    /// <remarks>
    /// A huge number is the way to leave one side of a clip open, but viewers lose a clip with such an edge. Edges far
    /// outside the ink therefore move closer to it. They stay too far away to share a pixel with it.
    /// </remarks>
    private string ClipOf(Picture picture, RectD clip)
    {
        var part = _pictures[picture];
        var ink = picture.InkBounds!.Value;
        var margin = Math.Max(10_000 / part.Scale, 10 * Math.Max(ink.Width, ink.Height));
        var decimals = SvgNumber.PositionDecimals(part.Scale);
        var left = SvgNumber.Format(Math.Max(clip.X, ink.X - margin) - part.Origin.X, decimals);
        var top = SvgNumber.Format(Math.Max(clip.Y, ink.Y - margin) - part.Origin.Y, decimals);
        var right = SvgNumber.Format(Math.Min(clip.Right, ink.Right + margin) - part.Origin.X, decimals);
        var bottom = SvgNumber.Format(Math.Min(clip.Bottom, ink.Bottom + margin) - part.Origin.Y, decimals);
        return $"M{left} {top}L{right} {top}L{right} {bottom}L{left} {bottom}Z";
    }

    /// <summary>Lists each picture once, after all its parents, so every placement contributes to its scale.</summary>
    private List<Picture> OrderPictures(Picture root)
    {
        // Visit siblings backward so reversing the postorder keeps their paint order where dependencies allow.
        var order = new List<Picture>();
        var open = new Stack<(Picture Picture, int Next)>();
        _pictures.Add(root, new Part());
        open.Push((root, root.Commands.Length));
        while (open.TryPop(out var place))
        {
            var (picture, next) = place;
            while (next > 0)
            {
                next--;
                if (picture.Commands[next] is PictureCommand.Nested { Picture: var child }
                    && !_pictures.ContainsKey(child))
                {
                    open.Push((picture, next));
                    _pictures.Add(child, new Part());
                    picture = child;
                    next = child.Commands.Length;
                }
            }

            order.Add(picture);
        }

        order.Reverse();
        return order;
    }

    private void AddSymbol(PictureCommand.Symbols symbols, double scale)
    {
        if (!_symbols.TryGetValue(symbols.Symbol, out var part))
        {
            Symbols.Add(symbols.Symbol);
            part = new Part { Id = $"{_idPrefix}symbol{Symbols.Count}" };
            _symbols.Add(symbols.Symbol, part);
        }

        part.Scale = Math.Max(part.Scale, scale);
        part.IsOutlined |= symbols.Outline is not null;
    }

    /// <summary>What the file needs to know about a picture or a symbol.</summary>
    private sealed class Part
    {
        private PointD _origin;
        private double _distanceX;
        private double _distanceY;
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

            var focus = SvgOrigin.FindFocus(nested, parent.Focus);
            var scaleX = parent.Scale * double.Hypot(transform.M11, transform.M12);
            var scaleY = parent.Scale * double.Hypot(transform.M21, transform.M22);
            var distanceX = Math.Abs(focus.X) * scaleX;
            var distanceY = Math.Abs(focus.Y) * scaleY;

            // Pass one actual copy's focus to children. A rotation can mix the coordinates of that point.
            if (Uses == 1 || Math.Max(distanceX, distanceY) > Math.Max(_distanceX, _distanceY))
            {
                Focus = focus;
            }

            // Copies share an origin, but the copy that stretches X most can compress Y and vice versa.
            if (distanceX > _distanceX)
            {
                _distanceX = distanceX;
                _origin = new(SvgOrigin.Choose(focus.X, scaleX), _origin.Y);
            }

            if (distanceY > _distanceY)
            {
                _distanceY = distanceY;
                _origin = new(_origin.X, SvgOrigin.Choose(focus.Y, scaleY));
            }
        }
    }
}
