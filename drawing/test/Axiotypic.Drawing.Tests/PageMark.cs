// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Drawing.Tests;

/// <summary>One shape as it appears on the page, after every transform around it.</summary>
/// <param name="Commands">The commands of its path.</param>
/// <param name="Points">The points of its path, in page coordinates.</param>
/// <param name="Rule">The fill rule of its path.</param>
/// <param name="Fill">The fill, or no value for none.</param>
/// <param name="Outline">The stroke, or <see langword="null"/> for none. Its lengths are not transformed.</param>
/// <param name="Clips">The corners of every clip around it, outermost first, in page coordinates.</param>
/// <param name="Windows">Those clips as they were recorded, or none if the mark comes from a file.</param>
/// <param name="Scale">The most that the transforms enlarge it, or 0 if the mark comes from a file.</param>
internal sealed record PageMark(
    PathCommand[] Commands,
    PointD[] Points,
    FillRule Rule,
    Rgba32? Fill,
    Pen? Outline,
    PointD[][] Clips,
    PageMark.Window[] Windows,
    double Scale)
{
    /// <summary>Lists the marks of a picture straight from its recorded steps, in paint order.</summary>
    internal static List<PageMark> Replay(Picture picture)
    {
        var marks = new List<PageMark>();
        Replay(picture, Affine2D.Identity, [], marks);
        return marks;
    }

    /// <summary>Finds whether every clip around the mark lets a point of the page show.</summary>
    internal bool Shows(PointD point)
    {
        return Array.TrueForAll(Windows, window => window.Holds(point));
    }

    private static void Replay(Picture picture, Affine2D place, Window[] windows, List<PageMark> marks)
    {
        foreach (var command in picture.Commands)
        {
            switch (command)
            {
                case PictureCommand.Fill fill:
                    Add(fill.Path, place, fill.Color, null);
                    break;
                case PictureCommand.Stroke stroke:
                    Add(stroke.Path, place, null, stroke.Pen);
                    break;
                case PictureCommand.Symbols symbols:
                    foreach (var position in symbols.Positions)
                    {
                        var move = Affine2D.CreateTranslation(position.X, position.Y);
                        Add(symbols.Symbol, move.Then(place), symbols.FillColor, symbols.Outline);
                    }

                    break;
                case PictureCommand.Nested nested:
                    var inner = nested.Transform.Then(place);
                    Replay(
                        nested.Picture,
                        inner,
                        nested.Clip is { } clip
                            ? [.. windows, new(clip, nested.Picture.InkBounds!.Value, inner)]
                            : windows,
                        marks);
                    break;
                default:
                    throw new InvalidOperationException($"Unknown step {command}.");
            }
        }

        void Add(Path2D path, Affine2D transform, Rgba32? fill, Pen? outline)
        {
            marks.Add(new(
                path.Commands.ToArray(),
                Array.ConvertAll(path.Points.ToArray(), transform.Transform),
                path.FillRule,
                fill,
                outline,
                Array.ConvertAll(windows, window => window.Corners),
                windows,
                SvgNumber.Stretch(transform)));
        }
    }

    /// <summary>A clip around a nested picture.</summary>
    /// <param name="Area">The clip, in the coordinates of that picture.</param>
    /// <param name="Ink">What the picture paints, in the same coordinates.</param>
    /// <param name="Place">The transform from that picture to the page.</param>
    internal sealed record Window(RectD Area, RectD Ink, Affine2D Place)
    {
        internal PointD[] Corners
        {
            get
            {
                PointD[] corners =
                [
                    new(Area.X, Area.Y),
                    new(Area.Right, Area.Y),
                    new(Area.Right, Area.Bottom),
                    new(Area.X, Area.Bottom),
                ];
                return Array.ConvertAll(corners, Place.Transform);
            }
        }

        internal bool Holds(PointD point)
        {
            var inside = ToPicture(point);
            return inside.X >= Area.X && inside.X <= Area.Right && inside.Y >= Area.Y && inside.Y <= Area.Bottom;
        }

        /// <summary>Moves a corner back to the ink if it lies outside. A clip cuts nothing there.</summary>
        internal PointD ToInk(PointD corner)
        {
            var inside = ToPicture(corner);
            return Place.Transform(new PointD(
                Math.Clamp(inside.X, Ink.X, Ink.Right),
                Math.Clamp(inside.Y, Ink.Y, Ink.Bottom)));
        }

        private PointD ToPicture(PointD point)
        {
            Assert.True(Place.TryInvert(out var inverse));
            return inverse.Transform(point);
        }
    }
}
