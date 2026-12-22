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
internal sealed record PageMark(
    PathCommand[] Commands,
    PointD[] Points,
    FillRule Rule,
    Rgba32? Fill,
    Pen? Outline,
    PointD[][] Clips)
{
    /// <summary>Lists the marks of a picture straight from its recorded steps, in paint order.</summary>
    internal static List<PageMark> Replay(Picture picture)
    {
        var marks = new List<PageMark>();
        Replay(picture, Affine2D.Identity, [], marks);
        return marks;
    }

    private static void Replay(Picture picture, Affine2D place, PointD[][] clips, List<PageMark> marks)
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
                        var move = Affine2D.Translation(position.X, position.Y);
                        Add(symbols.Symbol, move.Then(place), symbols.FillColor, symbols.Outline);
                    }

                    break;
                case PictureCommand.Nested nested:
                    var inner = nested.Transform.Then(place);
                    Replay(
                        nested.Picture,
                        inner,
                        nested.Clip is { } clip ? [.. clips, Corners(clip, inner)] : clips,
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
                clips));
        }
    }

    private static PointD[] Corners(RectD area, Affine2D place)
    {
        PointD[] corners =
        [
            new(area.X, area.Y),
            new(area.Right, area.Y),
            new(area.Right, area.Bottom),
            new(area.X, area.Bottom),
        ];
        return Array.ConvertAll(corners, place.Transform);
    }
}
