// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Axiotypic.Typography;

namespace Axiotypic.Drawing.Text;

/// <summary>Keeps one path for each glyph of a font, in font units with y pointing down.</summary>
/// <remarks>
/// The SVG writer recognizes a repeated shape by object identity. Sharing a path across sizes and pictures lets it
/// define the glyph once. The cache does not keep the font alive, and a picture can still use the path after the
/// garbage collector reclaims the font.
/// </remarks>
internal static class GlyphShapes
{
    private static readonly ConditionalWeakTable<FontFace, ConcurrentDictionary<int, Path2D>> s_shapes = [];

    /// <summary>Gets the path of a glyph. It is the same object each time, on any thread.</summary>
    internal static Path2D Of(FontFace face, int glyphId)
    {
        // A font needs a lock only to add a new glyph. One lock per font keeps the cache small on many-core machines.
        return s_shapes.GetValue(face, static _ => new(concurrencyLevel: 1, capacity: 31))
            .GetOrAdd(glyphId, ToPath, face);
    }

    private static Path2D ToPath(int glyphId, FontFace face)
    {
        var path = new PathBuilder();
        foreach (var segment in face.GetOutline(glyphId).Segments)
        {
            var end = new PointD(segment.X, -segment.Y);
            var control1 = new PointD(segment.Control1X, -segment.Control1Y);
            var control2 = new PointD(segment.Control2X, -segment.Control2Y);
            switch (segment.Kind)
            {
                case OutlineSegmentKind.Move:
                    path.MoveTo(end);
                    break;
                case OutlineSegmentKind.Line:
                    path.LineTo(end);
                    break;
                case OutlineSegmentKind.Quadratic:
                    path.QuadraticTo(control1, end);
                    break;
                case OutlineSegmentKind.Cubic:
                    path.CubicTo(control1, control2, end);
                    break;
                case OutlineSegmentKind.Close:
                    path.Close();
                    break;
                default:
                    throw new InvalidOperationException($"Unknown segment {segment.Kind}.");
            }
        }

        return path.Build();
    }
}
