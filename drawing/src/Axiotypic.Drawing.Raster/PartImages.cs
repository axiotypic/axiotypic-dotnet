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
    // A picture with more different places than this gets one image that is good enough for all of them. Without a limit,
    // pictures that repeat each other could have a number of places that doubles at every level.
    internal const int MaximumPlaces = 4096;

    // Many pictures inside many copies would each reach that limit. Once all of them together had this many places, a
    // picture that gets another one has its own combined.
    internal const int MaximumPlacesInAll = 65_536;

    private readonly Picture _root;
    private readonly double _scale;
    private readonly CancellationToken _cancellationToken;

    // Pictures do not compare by value, so each object counts as itself. The heights are of pictures with names inside.
    private readonly Dictionary<Picture, int> _heights = [];
    private readonly List<Picture> _order = [];
    private readonly Dictionary<Picture, bool[]> _selected = [];
    private readonly Dictionary<Picture, RectD> _reach = [];
    private readonly Dictionary<Picture, Places> _places = [];

    private int _steps;
    private int _placeCount;
    private bool _isFull;

    internal PartImages(Picture root, IReadOnlySet<string> names, double scale, CancellationToken cancellationToken)
    {
        _root = root;
        _scale = scale;
        _cancellationToken = cancellationToken;
        AddWithChildren(root, 0);

        // A picture that was reached by a short way first can also be at the end of a longer one.
        CheckDepth(_heights[root]);
        Select(names);
    }

    /// <summary>Gets how many places are kept for all pictures together.</summary>
    internal int PlaceCount => _placeCount;

    internal Picture Replace()
    {
        if (_selected.Count == 0)
        {
            return _root;
        }

        FindPlaces();
        var copies = new Dictionary<Picture, Picture>();
        foreach (var picture in _order)
        {
            copies.Add(picture, Copy(picture, copies));
        }

        return copies[_root];
    }

    /// <summary>Finds where each picture with names shows.</summary>
    internal void FindPlaces()
    {
        _cancellationToken.ThrowIfCancellationRequested();

        // Every picture comes after all the pictures inside it. Going backward finds where a picture shows before looking
        // at those.
        if (Visible(new(0, 0, _root.Size.Width, _root.Size.Height), null, _root) is { } window)
        {
            AddPlace(_root, new(window, Affine2D.Identity, 1, 1, IsExact: true));
        }

        for (var i = _order.Count - 1; i >= 0; i--)
        {
            PlaceChildren(_order[i]);
        }
    }

    private void CheckCancellation()
    {
        if ((++_steps & 1023) == 0)
        {
            _cancellationToken.ThrowIfCancellationRequested();
        }
    }

    private static void CheckDepth(int depth)
    {
        // Finding the parts also goes down level by level, so it needs the same limit as the rasterizer.
        if (depth > RenderPlan.MaximumDepth)
        {
            throw new RasterizationException(
                RasterizationFailureReason.NestingTooDeep, RenderPlan.MaximumDepth, "A named part is inside more than 256 nested pictures.");
        }
    }

    /// <summary>Lists each picture with names once, after the pictures inside it. Finds how deep they are nested.</summary>
    private void AddWithChildren(Picture picture, int depth)
    {
        CheckDepth(depth);
        if (_heights.ContainsKey(picture))
        {
            return;
        }

        var height = 0;
        foreach (var child in Children(picture))
        {
            AddWithChildren(child.Picture, depth + 1);
            height = Math.Max(height, 1 + _heights[child.Picture]);
        }

        _heights.Add(picture, height);
        _order.Add(picture);
    }

    /// <summary>Lists the nested pictures that can hold a selected part. The others stay as they are.</summary>
    private IEnumerable<PictureCommand.Nested> Children(Picture picture)
    {
        if (picture.HasNames)
        {
            foreach (var command in picture.Commands)
            {
                CheckCancellation();
                if (command is PictureCommand.Nested { Picture.HasNames: true } nested)
                {
                    yield return nested;
                }
            }
        }
    }

    private void Select(IReadOnlySet<string> parts)
    {
        var missing = new HashSet<string>(parts, StringComparer.Ordinal);
        foreach (var picture in _order)
        {
            bool[]? steps = null;
            RectD? reach = null;
            foreach (var part in picture.Parts)
            {
                CheckCancellation();
                if (!parts.Contains(part.Name))
                {
                    continue;
                }

                missing.Remove(part.Name);
                if (part.Count > 0)
                {
                    // An enclosing part comes first. If the first step is already selected, the whole part is.
                    steps ??= new bool[picture.Commands.Length];
                    if (!steps[part.Start])
                    {
                        steps.AsSpan(part.Start, part.Count).Fill(true);
                        reach = Ink.Union(reach, part.Ink);
                    }
                }
            }

            if (steps is not null)
            {
                _selected.Add(picture, steps);
            }

            MeasureReach(picture, reach);
        }

        if (missing.Count == 0)
        {
            return;
        }

        RemoveHidden(missing);
        if (missing.Count > 0)
        {
            throw new ArgumentException($"The picture has no part named '{missing.First()}'.", nameof(parts));
        }
    }

    /// <summary>Removes the names of parts that a picture has but that show nothing.</summary>
    private void RemoveHidden(HashSet<string> names)
    {
        var seen = new HashSet<Picture>(_order);
        var open = new Stack<Picture>(_order.SelectMany(picture => picture.Hidden));
        while (names.Count > 0 && open.TryPop(out var picture))
        {
            CheckCancellation();
            if (seen.Add(picture))
            {
                names.ExceptWith(picture.Parts.Select(part => part.Name));
                foreach (var inside in picture.Hidden.Concat(Children(picture).Select(child => child.Picture)))
                {
                    open.Push(inside);
                }
            }
        }
    }

    /// <summary>Extends the bounds of the selected parts to include those in nested pictures, already measured.</summary>
    private void MeasureReach(Picture picture, RectD? reach)
    {
        foreach (var nested in Children(picture))
        {
            if (_reach.TryGetValue(nested.Picture, out var inside)
                && (nested.Clip is { } clip ? RectD.Intersect(inside, clip) : inside) is { } shown)
            {
                reach = Ink.Union(reach, Ink.Transform(shown, nested.Transform));
            }
        }

        if (reach is { } area)
        {
            _reach.Add(picture, area);
        }
    }

    private void PlaceChildren(Picture picture)
    {
        if (!_places.TryGetValue(picture, out var places))
        {
            return;
        }

        var selected = _selected.GetValueOrDefault(picture);
        for (var i = 0; i < picture.Commands.Length; i++)
        {
            if (picture.Commands[i] is not PictureCommand.Nested nested || !_reach.ContainsKey(nested.Picture)
                || selected?[i] == true)
            {
                continue;
            }

            // The builder accepts only transforms that have an inverse.
            _ = nested.Transform.TryInvert(out var inverse);
            foreach (var place in places.All)
            {
                CheckCancellation();

                // A copy that shows no selected mark needs no pixels, however large it is.
                if (Visible(Ink.Transform(place.Window, inverse), nested.Clip, nested.Picture) is { } window)
                {
                    AddPlace(nested.Picture, place.Then(nested.Transform, window));
                }
            }
        }
    }

    /// <summary>Finds the part of a window and a clip that can hold selected marks, or no value for none.</summary>
    private RectD? Visible(RectD window, RectD? clip, Picture picture)
    {
        return _reach.TryGetValue(picture, out var reach)
            && RectD.Intersect(window, reach) is { } area
            ? clip is { } edges ? RectD.Intersect(area, edges) : area
            : null;
    }

    private void AddPlace(Picture picture, Place place)
    {
        if (!_places.TryGetValue(picture, out var places))
        {
            places = new();
            _places.Add(picture, places);
        }

        var before = places.Count;
        places.Add(place, !_isFull);
        _placeCount += places.Count - before;

        // Combining places makes room again. Do not use it, or every later picture would fill it just to combine too.
        _isFull |= _placeCount >= MaximumPlacesInAll;
    }

    private Picture Copy(Picture picture, Dictionary<Picture, Picture> copies)
    {
        // A picture without a place shows none of its selected marks. They leave no image and no vectors behind.
        var places = _places.GetValueOrDefault(picture)?.All ?? [];
        var selected = _selected.GetValueOrDefault(picture);
        var commands = new List<PictureCommand>(picture.Commands.Length);
        var nextPart = 0;
        var isChanged = false;
        for (var i = 0; i < picture.Commands.Length; i++)
        {
            CheckCancellation();
            if (selected?[i] == true)
            {
                var end = i + 1;
                while (end < selected.Length && selected[end])
                {
                    end++;
                }

                if (places.Count != 0 && RunInk(i, end) is { } ink
                    && Draw(picture, places, i, end, ink, _scale) is { } image)
                {
                    commands.Add(image);
                }

                isChanged = true;
                i = end - 1;
            }
            else if (picture.Commands[i] is PictureCommand.Nested nested && copies.TryGetValue(nested.Picture, out var copy)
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

        return isChanged ? new(picture.Size, picture.InkBounds, [.. commands], [], [], false) : picture;

        // Parts come in order of their first step. Once we pass that step, the part cannot fit in any later run.
        RectD? RunInk(int start, int end)
        {
            RectD? marks = null;
            while (nextPart < picture.Parts.Length && picture.Parts[nextPart].Start < end)
            {
                CheckCancellation();
                var part = picture.Parts[nextPart++];
                if (part.Start >= start && part.Start + part.Count <= end)
                {
                    marks = Ink.Union(marks, part.Ink);
                }
            }

            return marks;
        }
    }

    /// <summary>Draws a run of steps as an image, or returns nothing if none of it shows.</summary>
    private PictureCommand.Image? Draw(
        Picture picture, IReadOnlyCollection<Place> places, int start, int end, RectD ink, double scale)
    {
        // Copies of a picture share the image, which has to hold what any copy shows at the size of the largest. Only the
        // copies that show some of this run count.
        RectD? shown = null;
        Place largest = default;
        var (across, down) = (0.0, 0.0);
        foreach (var place in places)
        {
            if (RectD.Intersect(ink, place.Window) is { } visible)
            {
                shown = Ink.Union(shown, visible);
                across = Math.Max(across, place.Across);
                down = Math.Max(down, place.Down);
                largest = place.Across * place.Down > largest.Across * largest.Down ? place : largest;
            }
        }

        if (shown is not { } area)
        {
            return null;
        }

        // Put the edges of the image between pixels of the page. Otherwise a viewer that shows the page at this scale
        // would blend neighboring pixels. Add a pixel on every side. An image that ended on the edge of a clip would be
        // smoothed there twice, once by its own edge and once by the clip, which leaves a pale line. Leave out as much of
        // this as it takes if only the wider image is too large.
        var (scaleX, scaleY) = (scale * across, scale * down);
        var (shiftX, shiftY) = Shift(largest.Transform, scale);
        var (left, width, top, height) = (0.0, 0.0, 0.0, 0.0);
        foreach (var (margin, unit) in new[] { (1, Step(scale)), (1, 1), (0, 1) })
        {
            (left, width) = Extent((area.X * scaleX) + shiftX, (area.Right * scaleX) + shiftX, margin, unit);
            (top, height) = Extent((area.Y * scaleY) + shiftY, (area.Bottom * scaleY) + shiftY, margin, unit);
            if (RasterSize.IsAllowed(width, height))
            {
                break;
            }
        }

        if (!RasterSize.IsAllowed(width, height))
        {
            var reason = places.Count > 1 || !largest.IsExact ? " Copies of a picture share it, and the largest sets its size." : "";
            throw new ArgumentOutOfRangeException(
                nameof(scale), scale, $"An image would have {width} by {height} pixels, which is too large.{reason}");
        }

        if (!double.IsFinite((Math.Abs(left - shiftX) + width) / scaleX)
            || !double.IsFinite((Math.Abs(top - shiftY) + height) / scaleY))
        {
            throw new ArgumentOutOfRangeException(nameof(scale), scale, "One pixel would be larger than any page.");
        }

        var run = new Picture(picture.Size, ink, picture.Commands[start..end], [], [], false);
        var toImage = new Affine2D(scaleX, 0, 0, scaleY, shiftX - left, shiftY - top);
        using var png = new MemoryStream();
        PngWriter.Write(run, png, new((int)width, (int)height), toImage, default, _cancellationToken);
        return new(
            new(png.GetBuffer(), 0, (int)png.Length),
            new((left - shiftX) / scaleX, (top - shiftY) / scaleY, width / scaleX, height / scaleY));
    }

    /// <summary>Finds a number of pixels such that edges at its multiples stay sharp at the usual sizes of a page.</summary>
    /// <remarks>
    /// Four units are a whole number of screen pixels when a page is shown at 100, 125, 150, 175 or 200 percent. This helps
    /// only if they are a whole number of image pixels too.
    /// </remarks>
    private static double Step(double scale)
    {
        return double.IsInteger(scale * 4) ? scale * 4 : 1;
    }

    /// <summary>Finds the first pixel and the number of pixels that hold a range with a margin, in steps of a unit.</summary>
    private static (double Start, double Length) Extent(double from, double to, double margin, double unit)
    {
        var start = Math.Floor((Math.Floor(from) - margin) / unit) * unit;
        return (start, (Math.Ceiling((Math.Ceiling(to) + margin) / unit) * unit) - start);
    }

    /// <summary>Finds how far the origin of a picture lies from a corner of a page pixel, along each axis of the picture.</summary>
    /// <remarks>Only a picture whose edges stay level or upright on the page can line up with the pixels.</remarks>
    private static (double X, double Y) Shift(Affine2D transform, double scale)
    {
        // A mirrored axis runs against the page, so the distance changes its sign.
        var (x, y) = transform switch
        {
            { M12: 0, M21: 0 } => (Math.Sign(transform.M11) * transform.OffsetX, Math.Sign(transform.M22) * transform.OffsetY),
            { M11: 0, M22: 0 } => (Math.Sign(transform.M12) * transform.OffsetY, Math.Sign(transform.M21) * transform.OffsetX),
            _ => (0, 0),
        };
        return (x * scale, y * scale);
    }

    /// <summary>The different places of one picture, or one that stands for all of them if there are too many.</summary>
    private sealed class Places
    {
        // A set keeps the order in which places were added as long as none is removed.
        private readonly HashSet<Place> _all = [];
        private Place? _combined;

        internal IReadOnlyCollection<Place> All => _combined is { } place ? [place] : _all;

        internal int Count => _combined is null ? _all.Count : 1;

        /// <summary>Adds a place, and combines them all if there is no room for one more.</summary>
        internal void Add(Place place, bool hasRoom)
        {
            if (_combined is { } combined)
            {
                _combined = Combine(combined, place);
            }
            else if (_all.Count == 0 || (hasRoom && _all.Count < MaximumPlaces))
            {
                _all.Add(place);
            }
            else if (!_all.Contains(place))
            {
                _combined = Combine(_all.Aggregate(Combine), place);
                _all.Clear();
                _all.TrimExcess();
            }
        }

        private static Place Combine(Place a, Place b)
        {
            return new(
                RectD.Union(a.Window, b.Window),
                b.Across * b.Down > a.Across * a.Down ? b.Transform : a.Transform,
                Math.Max(a.Across, b.Across),
                Math.Max(a.Down, b.Down),
                IsExact: false);
        }
    }

    /// <summary>A place where a picture shows.</summary>
    /// <param name="Window">The part that shows there and can hold selected marks, in its own coordinates.</param>
    /// <param name="Transform">The transform to the page.</param>
    /// <param name="Across">How much the transform lengthens a line across the picture.</param>
    /// <param name="Down">How much it lengthens a line down the picture.</param>
    /// <param name="IsExact">
    /// Whether the two lengths come from the transform. If not, this stands for many places, and they are upper bounds.
    /// </param>
    private readonly record struct Place(RectD Window, Affine2D Transform, double Across, double Down, bool IsExact)
    {
        /// <summary>Finds the place of a picture inside this one.</summary>
        internal Place Then(Affine2D nested, RectD window)
        {
            // Measure the combined transform where possible. An enlargement can cancel a reduction around it.
            var all = nested.Then(Transform);
            return IsExact
                ? new(window, all, double.Hypot(all.M11, all.M12), double.Hypot(all.M21, all.M22), true)
                : new(
                    window,
                    all,
                    (Math.Abs(nested.M11) * Across) + (Math.Abs(nested.M12) * Down),
                    (Math.Abs(nested.M21) * Across) + (Math.Abs(nested.M22) * Down),
                    false);
        }
    }
}
