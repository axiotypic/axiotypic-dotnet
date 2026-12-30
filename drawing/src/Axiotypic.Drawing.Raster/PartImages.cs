// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Drawing.Raster;

/// <summary>Copies a picture with an image in the place of each selected part.</summary>
/// <remarks>
/// Every mark is painted over the ones before it, and no other way of mixing colors exists. Painting several marks on a
/// transparent image and then the image on the page therefore gives the same colors, apart from rounding. This holds only
/// while no other mark comes between them, so an image stands for one unbroken run of steps.
/// </remarks>
internal sealed class PartImages
{
    private readonly Picture _root;
    private readonly double _scale;
    private readonly CancellationToken _cancellationToken;

    // Pictures do not compare by value, so each object counts as itself.
    private readonly HashSet<Picture> _seen = [];
    private readonly List<Picture> _order = [];
    private readonly Dictionary<Picture, bool[]> _selected = [];
    private readonly Dictionary<Picture, View> _views = [];

    internal PartImages(Picture root, IReadOnlySet<string> names, double scale, CancellationToken cancellationToken)
    {
        _root = root;
        _scale = scale;
        _cancellationToken = cancellationToken;
        AddWithChildren(root, 0);
        Select(names);
    }

    internal Picture Replace()
    {
        if (_selected.Count == 0)
        {
            return _root;
        }

        // Every picture now comes after all the pictures inside it. Going backward finds where a picture shows before
        // looking at those.
        _views.Add(_root, new(new(0, 0, _root.Size.Width, _root.Size.Height), Affine2D.Identity, 1));
        for (var i = _order.Count - 1; i >= 0; i--)
        {
            PlaceChildren(_order[i]);
        }

        var copies = new Dictionary<Picture, Picture>();
        foreach (var picture in _order)
        {
            // A picture without a view is only inside selected parts.
            if (_views.TryGetValue(picture, out var view))
            {
                copies.Add(picture, Copy(picture, view, copies));
            }
        }

        return copies[_root];
    }

    /// <summary>Lists each picture once, after the pictures inside it.</summary>
    private void AddWithChildren(Picture picture, int depth)
    {
        // The rasterizer has the same limit. Without one, deep nesting could use up the stack.
        if (depth > 256)
        {
            throw new InvalidOperationException("Pictures are nested more than 256 levels deep.");
        }

        if (!_seen.Add(picture))
        {
            return;
        }

        foreach (var command in picture.Commands)
        {
            if (command is PictureCommand.Nested nested)
            {
                AddWithChildren(nested.Picture, depth + 1);
            }
        }

        _order.Add(picture);
    }

    private void Select(IReadOnlySet<string> parts)
    {
        var missing = new HashSet<string>(parts, StringComparer.Ordinal);
        foreach (var picture in _order)
        {
            foreach (var part in picture.Parts)
            {
                if (!parts.Contains(part.Name))
                {
                    continue;
                }

                missing.Remove(part.Name);
                if (part.Count > 0)
                {
                    if (!_selected.TryGetValue(picture, out var steps))
                    {
                        steps = new bool[picture.Commands.Length];
                        _selected.Add(picture, steps);
                    }

                    steps.AsSpan(part.Start, part.Count).Fill(true);
                }
            }
        }

        if (missing.Count > 0)
        {
            throw new ArgumentException($"The picture has no part named '{missing.First()}'.", nameof(parts));
        }
    }

    private void PlaceChildren(Picture picture)
    {
        if (!_views.TryGetValue(picture, out var view))
        {
            return;
        }

        var selected = _selected.GetValueOrDefault(picture);
        for (var i = 0; i < picture.Commands.Length; i++)
        {
            if (picture.Commands[i] is not PictureCommand.Nested nested || selected?[i] == true)
            {
                continue;
            }

            // The builder accepts only transforms that have an inverse.
            _ = nested.Transform.TryInvert(out var inverse);
            RectD? visible = view.Visible is { } window ? Ink.Transform(window, inverse) : null;
            if (visible is { } area && nested.Clip is { } clip)
            {
                visible = Ink.Intersect(area, clip);
            }

            // Copies of a picture share its images, which need to hold what any copy shows at the size of the largest.
            var stretch = view.Stretch * SvgNumber.Stretch(nested.Transform);
            _views[nested.Picture] = _views.TryGetValue(nested.Picture, out var other)
                ? other with { Visible = Ink.Union(other.Visible, visible), Stretch = Math.Max(other.Stretch, stretch) }
                : new(visible, nested.Transform.Then(view.Place), stretch);
        }
    }

    private Picture Copy(Picture picture, View view, Dictionary<Picture, Picture> copies)
    {
        var selected = _selected.GetValueOrDefault(picture);
        var commands = new List<PictureCommand>(picture.Commands.Length);
        var isChanged = false;
        for (var i = 0; i < picture.Commands.Length; i++)
        {
            if (selected?[i] == true)
            {
                var end = i + 1;
                while (end < selected.Length && selected[end])
                {
                    end++;
                }

                if (Draw(picture, view, i, end, _scale) is { } image)
                {
                    commands.Add(image);
                }

                isChanged = true;
                i = end - 1;
            }
            else if (picture.Commands[i] is PictureCommand.Nested nested && copies[nested.Picture] is var copy
                && copy != nested.Picture)
            {
                commands.Add(nested with { Picture = copy });
                isChanged = true;
            }
            else
            {
                commands.Add(picture.Commands[i]);
            }
        }

        return isChanged ? new(picture.Size, picture.InkBounds, [.. commands], []) : picture;
    }

    /// <summary>Draws a run of steps as an image, or returns nothing if none of it shows.</summary>
    private PictureCommand.Image? Draw(Picture picture, View view, int start, int end, double scale)
    {
        _cancellationToken.ThrowIfCancellationRequested();
        RectD? marks = null;
        foreach (var part in picture.Parts)
        {
            // The selected parts inside the run cover all of it.
            if (part.Start >= start && part.Start + part.Count <= end)
            {
                marks = Ink.Union(marks, part.Ink);
            }
        }

        if (marks is not { } ink || view.Visible is not { } visible || Ink.Intersect(ink, visible) is not { } area)
        {
            return null;
        }

        // Put the edges of the image between pixels of the page. Otherwise a viewer that shows the page at this scale
        // would blend neighboring pixels.
        var density = scale * view.Stretch;
        var (shiftX, shiftY) = view.IsOnlyMovedAndEnlarged
            ? (view.Place.OffsetX * scale, view.Place.OffsetY * scale)
            : (0, 0);
        var left = Math.Floor((area.X * density) + shiftX);
        var top = Math.Floor((area.Y * density) + shiftY);
        var width = Math.Ceiling((area.Right * density) + shiftX) - left;
        var height = Math.Ceiling((area.Bottom * density) + shiftY) - top;
        if (!ImageSize.IsAllowed(width, height))
        {
            throw new ArgumentOutOfRangeException(
                nameof(scale), scale, $"An image would have {width} by {height} pixels, which is empty or too large.");
        }

        var run = new Picture(picture.Size, ink, picture.Commands[start..end], []);
        var page = new PictureBuilder(new(width, height));
        page.DrawPicture(run, new(density, 0, 0, density, shiftX - left, shiftY - top));
        using var png = new MemoryStream();
        PngWriter.Write(page.Build(), png, cancellationToken: _cancellationToken);
        return new(
            new(png.GetBuffer(), 0, (int)png.Length),
            new((left - shiftX) / density, (top - shiftY) / density, width / density, height / density));
    }

    /// <summary>Where a picture shows.</summary>
    /// <param name="Visible">The part of it that shows on the page, in its own coordinates, or no value for none.</param>
    /// <param name="Place">The transform to the page of the first copy.</param>
    /// <param name="Stretch">The most that any copy is enlarged.</param>
    private readonly record struct View(RectD? Visible, Affine2D Place, double Stretch)
    {
        internal bool IsOnlyMovedAndEnlarged => Place is { M12: 0, M21: 0, M11: > 0 } && Place.M11 == Place.M22;
    }
}
