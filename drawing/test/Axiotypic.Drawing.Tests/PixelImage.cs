// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace Axiotypic.Drawing.Tests;

/// <summary>Draws a picture as pixels straight from its recorded steps, without the SVG writer.</summary>
/// <remarks>
/// It tests 64 points per pixel independently of the rasterizer's scanline algorithm.
/// Colors are mixed as sRGB numbers, as SVG viewers do by default.
/// </remarks>
internal sealed class PixelImage
{
    /// <summary>The number of points across a pixel, and down it.</summary>
    internal const int PointsAcross = 8;

    // Red, green, blue and alpha from 0 to 1. The colors are multiplied by the alpha.
    private readonly Vector4[] _pixels;

    private PixelImage(int width, int height, Rgba32 background)
    {
        Width = width;
        Height = height;
        _pixels = new Vector4[checked(width * height)];
        Array.Fill(_pixels, Multiplied(background));
    }

    internal int Width { get; }

    internal int Height { get; }

    /// <summary>Gets a pixel as red, green, blue and alpha from 0 to 1. The colors are multiplied by the alpha.</summary>
    internal Vector4 this[int x, int y] => _pixels[(y * Width) + x];

    /// <summary>Checks all four premultiplied channels against the reference pixel.</summary>
    internal void AssertPixel(int x, int y, Vector4 actual, double tolerance)
    {
        var expected = this[x, y];
        var error = Vector4.Abs(expected - actual);
        if (!(Math.Max(Math.Max(error.X, error.Y), Math.Max(error.Z, error.W)) <= tolerance))
        {
            Assert.Fail($"Expected {expected} at ({x}, {y}) within {tolerance}, found {actual}.");
        }
    }

    /// <summary>Draws a picture.</summary>
    /// <param name="picture">The picture.</param>
    /// <param name="scale">The number of pixels in one logical unit.</param>
    /// <param name="background">The color of the page. The default is transparent.</param>
    /// <exception cref="OverflowException">The page has more pixels than an array can hold.</exception>
    internal static PixelImage Render(Picture picture, double scale, Rgba32 background = default)
    {
        var width = checked((int)Math.Ceiling(picture.Size.Width * scale));
        var height = checked((int)Math.Ceiling(picture.Size.Height * scale));
        var image = new PixelImage(width, height, background);
        image.Replay(picture, Affine2D.CreateScale(scale), []);
        return image;
    }

    private static Vector4 Multiplied(Rgba32 color)
    {
        var alpha = color.A / 255f;
        return new(color.R / 255f * alpha, color.G / 255f * alpha, color.B / 255f * alpha, alpha);
    }

    private void Replay(Picture picture, Affine2D place, Clip[] clips)
    {
        // Running out of stack would end the test process. This throws an exception first.
        RuntimeHelpers.EnsureSufficientExecutionStack();
        foreach (var command in picture.Commands)
        {
            switch (command)
            {
                case PictureCommand.Fill fill:
                    Paint(PixelShape.OfFill(fill.Path, place), fill.Color, place, clips);
                    break;
                case PictureCommand.Stroke stroke:
                    Paint(PixelShape.OfStroke(stroke.Path, stroke.Pen, place), stroke.Pen.Color, place, clips);
                    break;
                case PictureCommand.Symbols symbols:
                    foreach (var position in symbols.Positions)
                    {
                        var moved = Affine2D.CreateTranslation(position.X, position.Y).Then(place);
                        if (symbols.FillColor is { } color)
                        {
                            Paint(PixelShape.OfFill(symbols.Symbol, moved), color, moved, clips);
                        }

                        if (symbols.Outline is { } pen)
                        {
                            Paint(PixelShape.OfStroke(symbols.Symbol, pen, moved), pen.Color, moved, clips);
                        }
                    }

                    break;
                case PictureCommand.Nested nested:
                    var inner = nested.Transform.Then(place);
                    Replay(
                        nested.Picture,
                        inner,
                        nested.Clip is { } area ? [.. clips, new(area, Inverse(inner))] : clips);
                    break;
                default:
                    throw new InvalidOperationException($"Unknown step {command}.");
            }
        }
    }

    private void Paint(PixelShape shape, Rgba32 color, Affine2D place, Clip[] clips)
    {
        if (shape.Bounds is not { } bounds)
        {
            return;
        }

        PointD[] corners =
        [
            place.Transform(new PointD(bounds.X, bounds.Y)),
            place.Transform(new PointD(bounds.Right, bounds.Y)),
            place.Transform(new PointD(bounds.Right, bounds.Bottom)),
            place.Transform(new PointD(bounds.X, bounds.Bottom)),
        ];
        var left = (int)Math.Clamp(Math.Floor(corners.Min(corner => corner.X)), 0, Width);
        var right = (int)Math.Clamp(Math.Ceiling(corners.Max(corner => corner.X)), 0, Width);
        var top = (int)Math.Clamp(Math.Floor(corners.Min(corner => corner.Y)), 0, Height);
        var bottom = (int)Math.Clamp(Math.Ceiling(corners.Max(corner => corner.Y)), 0, Height);

        var source = Multiplied(color);
        var toShape = Inverse(place);
        for (var y = top; y < bottom; y++)
        {
            for (var x = left; x < right; x++)
            {
                var covered = 0;
                for (var i = 0; i < PointsAcross * PointsAcross; i++)
                {
                    var point = new PointD(
                        x + (((i % PointsAcross) + 0.5) / PointsAcross),
                        y + (((i / PointsAcross) + 0.5) / PointsAcross));
                    if (IsVisible(point, clips) && shape.Covers(toShape.Transform(point)))
                    {
                        covered++;
                    }
                }

                var paint = source * covered / (PointsAcross * PointsAcross);
                ref var pixel = ref _pixels[(y * Width) + x];
                pixel = paint + (pixel * (1 - paint.W));
            }
        }
    }

    private static bool IsVisible(PointD point, Clip[] clips)
    {
        foreach (var clip in clips)
        {
            if (!clip.Shows(point))
            {
                return false;
            }
        }

        return true;
    }

    private static Affine2D Inverse(Affine2D transform)
    {
        Assert.True(transform.TryInvert(out var inverse));
        return inverse;
    }

    /// <summary>A rectangle that hides everything outside it.</summary>
    /// <param name="Area">The rectangle, in the coordinates of a nested picture.</param>
    /// <param name="FromPage">The transform from pixels to those coordinates.</param>
    private sealed record Clip(RectD Area, Affine2D FromPage)
    {
        internal bool Shows(PointD pixel)
        {
            var point = FromPage.Transform(pixel);
            return point.X >= Area.X && point.X < Area.Right && point.Y >= Area.Y && point.Y < Area.Bottom;
        }
    }
}
