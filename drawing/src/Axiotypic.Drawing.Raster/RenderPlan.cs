// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics;

namespace Axiotypic.Drawing.Raster;

/// <summary>Prepares geometry once, then replays it in paint order for each band.</summary>
internal sealed class RenderPlan
{
    private readonly WorkLimit _limit;
    private readonly List<Mark> _marks = [];
    private readonly CancellationToken _cancellationToken;
    private readonly int _rows;
    private readonly int _width;
    private readonly int _height;
    private readonly Vector4 _background;

    internal RenderPlan(Picture picture, ImageSize size, double scale, Rgba32 background, CancellationToken cancellationToken)
    {
        _limit = new(cancellationToken);
        _cancellationToken = cancellationToken;
        _width = size.Width;
        _height = size.Height;
        _background = Scanlines.Color(background);
        // At most 4 MiB of premultiplied colors. Keep narrow images in one band when possible.
        _rows = Math.Min(_height, 262_144 / _width);
        Record(picture, Affine2D.Scaling(scale), null, 0);
    }

    internal void Render(Span<byte> destination, int stride, Action<ReadOnlySpan<byte>>? writeRow = null)
    {
        var scanner = new Scanlines(_width, _limit, _cancellationToken);
        var buffer = ArrayPool<Vector4>.Shared.Rent(_width * _rows);
        try
        {
            for (var top = 0; top < _height; top += _rows)
            {
                _cancellationToken.ThrowIfCancellationRequested();
                var count = Math.Min(_rows, _height - top);
                var band = buffer.AsSpan(0, _width * count);
                band.Fill(_background);
                foreach (var mark in _marks)
                {
                    _limit.Step();
                    if (mark.Pen is { } pen) scanner.PaintParts(band, top, _height, mark.Tile!, mark.Path!, mark.Transform, pen, mark.Clip, mark.Color); else scanner.Paint(band, top, mark.Shape, mark.Offset, mark.Clip, mark.Color);
                }

                for (var row = 0; row < count; row++)
                {
                    _cancellationToken.ThrowIfCancellationRequested();
                    var pixels = destination.Slice(writeRow is null ? (top + row) * stride : 0, _width * 4);
                    ConvertRow(band.Slice(row * _width, _width), pixels);
                    writeRow?.Invoke(pixels);
                }
            }
        }
        finally
        {
            ArrayPool<Vector4>.Shared.Return(buffer);
        }
    }

    private static void ConvertRow(ReadOnlySpan<Vector4> colors, Span<byte> pixels)
    {
        for (var x = 0; x < colors.Length; x++)
        {
            var color = colors[x];
            var alpha = Quantize(color.W);
            var i = x * 4;
            if (alpha == 0)
            {
                pixels.Slice(i, 4).Clear();
                continue;
            }

            pixels[i] = Quantize(color.X / color.W);
            pixels[i + 1] = Quantize(color.Y / color.W);
            pixels[i + 2] = Quantize(color.Z / color.W);
            pixels[i + 3] = alpha;
        }

        static byte Quantize(float value)
        {
            return (byte)Math.Min(255, (value * 255) + 0.5f);
        }
    }

    private void Record(Picture picture, Affine2D transform, Clip? clip, int depth)
    {
        _cancellationToken.ThrowIfCancellationRequested();
        if (depth > 256)
        {
            throw new InvalidOperationException("Pictures are nested more than 256 levels deep.");
        }

        foreach (var command in picture.Commands)
        {
            _limit.Step();
            switch (command)
            {
                case PictureCommand.Fill fill:
                    Add(Shape.Create(fill.Path, transform, null, _limit), fill.Color, default, clip);
                    break;
                case PictureCommand.Stroke stroke when Flags.Parts && stroke.Path.Points.Length > 2000:
                    _marks.Add(new(null!, Scanlines.Color(stroke.Pen.Color), default, clip, stroke.Path, stroke.Pen, transform, new())); break;
                case PictureCommand.Stroke stroke:
                    Add(Shape.Create(stroke.Path, transform, stroke.Pen, _limit), stroke.Pen.Color, default, clip);
                    break;
                case PictureCommand.Symbols symbols:
                    var linear = new Affine2D(transform.M11, transform.M12, transform.M21, transform.M22, 0, 0);
                    var inside = symbols.FillColor is null ? null : Shape.Create(symbols.Symbol, linear, null, _limit);
                    var outside = symbols.Outline is null ? null : Shape.Create(symbols.Symbol, linear, symbols.Outline, _limit);
                    foreach (var position in symbols.Positions)
                    {
                        var offset = transform.Transform(position);
                        if (inside is not null)
                        {
                            Add(inside, symbols.FillColor!.Value, offset, clip);
                        }

                        if (outside is not null)
                        {
                            Add(outside, symbols.Outline!.Color, offset, clip);
                        }
                    }

                    break;
                case PictureCommand.Nested child:
                    var inner = child.Transform.Then(transform);
                    var window = clip;
                    if (child.Clip is { } area)
                    {
                        if (!inner.TryInvert(out var inverse))
                        {
                            throw new InvalidOperationException("The combined transform of a clip cannot be inverted.");
                        }

                        window = new(area, inverse, clip);
                    }

                    Record(child.Picture, inner, window, depth + 1);
                    break;
                default:
                    throw new InvalidOperationException("Unknown picture command.");
            }
        }
    }

    private void Add(Shape shape, Rgba32 color, PointD offset, Clip? clip)
    {
        _limit.Step();
        if (_marks.Count >= 1_000_000)
        {
            throw new InvalidOperationException("The picture contains more than one million marks.");
        }

        _marks.Add(new(shape, Scanlines.Color(color), offset, clip));
    }

    private readonly record struct Mark(Shape Shape, Vector4 Color, PointD Offset, Clip? Clip, Path2D? Path = null, Pen? Pen = null, Affine2D Transform = default, Scanlines.Tile? Tile = null);
}
