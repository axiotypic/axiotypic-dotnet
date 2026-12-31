// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace Axiotypic.Typography.Internal.Fonts;

/// <summary>Reads glyph shapes from the 'glyf' table. It ignores hinting instructions.</summary>
internal sealed class OutlineReader
{
    private readonly FontTables _tables;
    private readonly ReadOnlyMemory<byte> _loca;
    private readonly ReadOnlyMemory<byte> _glyf;
    private readonly FontLimits _limits;
    private readonly int _glyphCount;
    private readonly int _advanceCount;
    private readonly bool _hasLongOffsets;
    private readonly int _unitsPerEm;

    // Zero if the font has no usable metrics for vertical text.
    private readonly int _verticalAdvanceCount;

    public OutlineReader(FontTables tables, FontLimits limits, int glyphCount, int advanceCount)
    {
        _tables = tables;
        _limits = limits;
        _glyphCount = glyphCount;
        _advanceCount = advanceCount;

        var head = tables.Read("head");
        int offsetFormat = head.UInt16(50);
        if (offsetFormat > 1)
        {
            throw head.Damaged($"gives {offsetFormat} as the format of 'loca'");
        }

        int glyphFormat = head.UInt16(52);
        if (glyphFormat != 0)
        {
            throw FontError.Unsupported($"The font has glyphs in format {glyphFormat}. Only format 0 is supported.");
        }

        _hasLongOffsets = offsetFormat == 1;
        _loca = tables.ReadMemory("loca");
        new FontSpan(_loca.Span, "loca").Require((glyphCount + 1L) * (_hasLongOffsets ? 4 : 2));
        _glyf = tables.ReadMemory("glyf");
        _unitsPerEm = head.UInt16(18);
        _verticalAdvanceCount = CountVerticalAdvances(tables, glyphCount);
    }

    /// <summary>Reads one glyph. Only a damaged or too complex glyph fails.</summary>
    public GlyphOutline Read(int glyph)
    {
        var points = new List<Point>();
        var ends = new List<int>();
        var components = 0;
        var metrics = Read(glyph, glyph, 0, points, ends, ref components);
        if (ends.Count == 0)
        {
            return GlyphOutline.Empty;
        }

        // The font can store a shape away from its left side bearing. Rasterizers move it there, and so does HarfBuzz.
        if (metrics.Left != 0)
        {
            Place(CollectionsMarshal.AsSpan(points), 1, 0, 0, 1, -metrics.Left, 0);
        }

        return Contours.ToOutline(CollectionsMarshal.AsSpan(points), CollectionsMarshal.AsSpan(ends));
    }

    /// <summary>Adds the points of a glyph. Returns the edges of the space that it takes.</summary>
    /// <param name="glyph">The glyph to read, which can be a component.</param>
    /// <param name="root">The glyph that the caller asked for. The limits apply to everything in it.</param>
    /// <param name="depth">The number of composites around the glyph.</param>
    /// <param name="points">The points of every contour so far.</param>
    /// <param name="ends">The last point of each contour so far.</param>
    /// <param name="components">The number of components so far.</param>
    private GlyphMetrics Read(int glyph, int root, int depth, List<Point> points, List<int> ends, ref int components)
    {
        var data = Find(glyph);
        if (data.Length == 0)
        {
            return GetMetrics(glyph, 0, 0);
        }

        // The header is the number of contours and the bounds. A negative number marks a composite.
        data.Require(10);
        int contours = data.Int16(0);
        var metrics = GetMetrics(glyph, data.Int16(2), data.Int16(8));
        if (contours < 0)
        {
            return ReadComposite(data, root, depth, points, ends, ref components) ?? metrics;
        }

        ReadSimple(data, root, contours, points, ends);
        return metrics;
    }

    private void ReadSimple(FontSpan data, int root, int contours, List<Point> points, List<int> ends)
    {
        if (contours == 0)
        {
            return;
        }

        var before = points.Count;
        // Each contour needs at least one point. Check before growing the list of ends.
        if (before + contours > _limits.Points)
        {
            throw TooComplex(root, "points", _limits.Points);
        }

        var last = -1;
        for (var i = 0; i < contours; i++)
        {
            int end = data.UInt16(10 + (2 * i));
            if (end <= last)
            {
                throw data.Damaged("has contours out of order");
            }

            ends.Add(before + end);
            last = end;
        }

        var count = last + 1;
        if (before + count > _limits.Points)
        {
            throw TooComplex(root, "points", _limits.Points);
        }

        // The hinting instructions follow, after their length.
        var at = 10 + (2 * contours);
        at += 2 + data.UInt16(at);

        Span<PointFlags> flags = count <= 256 ? stackalloc PointFlags[count] : new PointFlags[count];
        for (var i = 0; i < count;)
        {
            var flag = (PointFlags)data.Byte(at++);
            var run = flag.HasFlag(PointFlags.Repeat) ? 1 + data.Byte(at++) : 1;
            if (run > count - i)
            {
                throw data.Damaged("has more flags than points");
            }

            flags.Slice(i, run).Fill(flag);
            i += run;
        }

        // The font stores all x coordinates, then all y coordinates. Fill the points in the same two passes.
        CollectionsMarshal.SetCount(points, before + count);
        var added = CollectionsMarshal.AsSpan(points)[before..];
        var x = 0;
        var y = 0;
        for (var i = 0; i < count; i++)
        {
            x += Distance(data, flags[i], PointFlags.XIsByte, PointFlags.XIsSameOrPositive, ref at);
            added[i] = new Point(x, 0, flags[i].HasFlag(PointFlags.IsOnCurve));
        }

        for (var i = 0; i < count; i++)
        {
            y += Distance(data, flags[i], PointFlags.YIsByte, PointFlags.YIsSameOrPositive, ref at);
            added[i] = added[i] with { Y = y };
        }
    }

    // Each coordinate is the distance from the one before, in a byte with its sign in the flag, in two bytes, or absent.
    private static int Distance(FontSpan data, PointFlags flags, PointFlags isByte, PointFlags isSameOrPositive, ref int at)
    {
        var isSet = flags.HasFlag(isSameOrPositive);
        if (flags.HasFlag(isByte))
        {
            int distance = data.Byte(at++);
            return isSet ? distance : -distance;
        }

        if (isSet)
        {
            return 0;
        }

        var delta = data.Int16(at);
        at += 2;
        return delta;
    }

    /// <summary>
    /// Adds the points of every component. Returns the edges of the space that it takes if a component sets them.
    /// </summary>
    private GlyphMetrics? ReadComposite(
        FontSpan data, int root, int depth, List<Point> points, List<int> ends, ref int components)
    {
        // The limit also stops a glyph that contains itself.
        if (depth == _limits.Depth)
        {
            throw TooComplex(root, "levels of components", _limits.Depth);
        }

        var before = points.Count;
        GlyphMetrics? metrics = null;
        var at = 10;
        ComponentFlags flags;
        do
        {
            if (++components > _limits.Components)
            {
                throw TooComplex(root, "components", _limits.Components);
            }

            flags = (ComponentFlags)data.UInt16(at);
            int child = data.UInt16(at + 2);
            if (child >= _glyphCount)
            {
                throw data.Damaged($"uses glyph {child}, which does not exist");
            }

            at += 4;
            var isOffset = flags.HasFlag(ComponentFlags.ArgumentsAreOffset);
            var (a, b) = ReadArguments(data, flags, isOffset, ref at);
            var (xx, xy, yx, yy) = ReadTransform(data, flags, ref at);

            var start = points.Count;
            var childMetrics = Read(child, root, depth + 1, points, ends, ref components);
            if (flags.HasFlag(ComponentFlags.UseMetrics))
            {
                metrics = childMetrics;
            }

            var added = CollectionsMarshal.AsSpan(points)[start..];
            if (!isOffset)
            {
                // Move the component so that one of its points meets a point that is already in this composite. The phantom
                // points of the component follow its own points. They only align it, so the outline never holds them.
                var phantom = b - added.Length;
                if (before + a >= start || phantom >= GlyphMetrics.PointCount)
                {
                    throw data.Damaged("matches a point that does not exist");
                }

                var target = points[before + a];
                var anchor = Place(phantom < 0 ? added[b] : childMetrics.GetPoint(phantom), xx, xy, yx, yy, 0, 0);
                Place(added, xx, xy, yx, yy, target.X - anchor.X, target.Y - anchor.Y);
            }
            else if (flags.HasFlag(ComponentFlags.OffsetIsScaled) && !flags.HasFlag(ComponentFlags.OffsetIsNotScaled))
            {
                // Engines disagree here. Follow HarfBuzz, which transforms the offset with the component. FreeType
                // scales it by the lengths of the transformed axes.
                Place(added, xx, xy, yx, yy, (a * xx) + (b * yx), (a * xy) + (b * yy));
            }
            else
            {
                Place(added, xx, xy, yx, yy, a, b);
            }
        }
        while (flags.HasFlag(ComponentFlags.HasMore));

        return metrics;
    }

    private static (int A, int B) ReadArguments(FontSpan data, ComponentFlags flags, bool isSigned, ref int at)
    {
        var start = at;
        if (flags.HasFlag(ComponentFlags.ArgumentsAreWords))
        {
            at += 4;
            return isSigned
                ? (data.Int16(start), data.Int16(start + 2))
                : (data.UInt16(start), data.UInt16(start + 2));
        }

        at += 2;
        return isSigned
            ? ((sbyte)data.Byte(start), (sbyte)data.Byte(start + 1))
            : (data.Byte(start), data.Byte(start + 1));
    }

    private static (double XX, double XY, double YX, double YY) ReadTransform(
        FontSpan data, ComponentFlags flags, ref int at)
    {
        var start = at;
        switch (flags & (ComponentFlags.HasScale | ComponentFlags.HasTwoScales | ComponentFlags.HasMatrix))
        {
            case 0:
                return (1, 0, 0, 1);
            case ComponentFlags.HasScale:
                at += 2;
                var scale = data.Fraction(start);
                return (scale, 0, 0, scale);
            case ComponentFlags.HasTwoScales:
                at += 4;
                return (data.Fraction(start), 0, 0, data.Fraction(start + 2));
            case ComponentFlags.HasMatrix:
                at += 8;
                return (
                    data.Fraction(start),
                    data.Fraction(start + 2),
                    data.Fraction(start + 4),
                    data.Fraction(start + 6));
            default:
                throw data.Damaged("has conflicting transform flags");
        }
    }

    private static void Place(Span<Point> points, double xx, double xy, double yx, double yy, double dx, double dy)
    {
        for (var i = 0; i < points.Length; i++)
        {
            points[i] = Place(points[i], xx, xy, yx, yy, dx, dy);
        }
    }

    private static Point Place(Point point, double xx, double xy, double yx, double yy, double dx, double dy)
    {
        var (x, y, isOnCurve) = point;
        return new Point((x * xx) + (y * yx) + dx, (x * xy) + (y * yy) + dy, isOnCurve);
    }

    private FontSpan Find(int glyph)
    {
        var loca = new FontSpan(_loca.Span, "loca");
        var start = _hasLongOffsets ? loca.UInt32(4 * glyph) : 2u * loca.UInt16(2 * glyph);
        var end = _hasLongOffsets ? loca.UInt32((4 * glyph) + 4) : 2u * loca.UInt16((2 * glyph) + 2);
        var glyf = _glyf.Span;
        return start <= end && end <= glyf.Length
            ? new FontSpan(glyf[(int)start..(int)end], "glyf", glyph)
            : throw FontError.Damaged($"Glyph {glyph} is outside table 'glyf'.");
    }

    private GlyphMetrics GetMetrics(int glyph, int xMin, int yMax)
    {
        // Without vertical metrics, follow HarfBuzz: the glyph starts at its top and takes the em size.
        var (advance, bearing) = ReadMetrics("hmtx", _advanceCount, glyph);
        var (verticalAdvance, topBearing) =
            _verticalAdvanceCount == 0 ? (_unitsPerEm, 0) : ReadMetrics("vmtx", _verticalAdvanceCount, glyph);
        var left = xMin - bearing;
        var top = yMax + topBearing;
        return new GlyphMetrics(left, left + advance, top, top - verticalAdvance);
    }

    private (int Advance, int Bearing) ReadMetrics(string tag, int advanceCount, int glyph)
    {
        // The glyphs that share the last advance have only a side bearing, of two bytes.
        var table = _tables.Read(tag);
        var at = glyph < advanceCount ? (4 * glyph) + 2 : (4 * advanceCount) + (2 * (glyph - advanceCount));
        return (table.UInt16(4 * Math.Min(glyph, advanceCount - 1)), table.Int16(at));
    }

    // Only two phantom points need the vertical metrics, so damage to them does not make the font unreadable.
    private static int CountVerticalAdvances(FontTables tables, int glyphCount)
    {
        if (tables.Find("vhea") is not { Length: >= 36 } || tables.Find("vmtx") is not { } metrics)
        {
            return 0;
        }

        int count = tables.Read("vhea").UInt16(34);
        return count <= glyphCount && metrics.Length >= (4 * count) + (2 * (glyphCount - count)) ? count : 0;
    }

    private static TypographyException TooComplex(int glyph, string what, int limit)
    {
        return FontError.TooLarge($"Glyph {glyph} has more than {limit} {what}.");
    }

    [Flags]
    private enum PointFlags : byte
    {
        IsOnCurve = 0x01,
        XIsByte = 0x02,
        YIsByte = 0x04,
        Repeat = 0x08,
        XIsSameOrPositive = 0x10,
        YIsSameOrPositive = 0x20,
    }

    [Flags]
    private enum ComponentFlags : ushort
    {
        ArgumentsAreWords = 0x0001,
        ArgumentsAreOffset = 0x0002,
        HasScale = 0x0008,
        HasMore = 0x0020,
        HasTwoScales = 0x0040,
        HasMatrix = 0x0080,
        UseMetrics = 0x0200,
        OffsetIsScaled = 0x0800,
        OffsetIsNotScaled = 0x1000,
    }
}
