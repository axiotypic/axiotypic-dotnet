// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;

namespace Axiotypic.Drawing;

/// <summary>
/// Finds what an SVG file should define once and refer to, and how many decimals each part needs, before any of it is
/// written.
/// </summary>
internal sealed class SvgPlan
{
    // Neither type compares by value, so each object counts as itself.
    private readonly Dictionary<Picture, Part> _pictures = [];
    private readonly Dictionary<Path2D, Part> _symbols = [];
    private readonly Dictionary<(RectD Area, int Decimals), string> _clips = [];

    internal SvgPlan(Picture root)
    {
        var order = new List<Picture>();
        AddWithChildren(root, order);
        order.Reverse();
        _pictures[root].Scale = 1;

        // Every picture now comes after all the pictures that it is placed in, so its own scale is final here.
        foreach (var picture in order)
        {
            var scale = _pictures[picture].Scale;
            foreach (var command in picture.Commands)
            {
                switch (command)
                {
                    case PictureCommand.Symbols symbols:
                        AddSymbol(symbols.Symbol, scale);
                        break;
                    case PictureCommand.Nested nested:
                        _pictures[nested.Picture].Place(scale * SvgNumber.Stretch(nested.Transform));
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
                if (nested.Clip is { } clip)
                {
                    _ = _clips.TryAdd((clip, DecimalsOf(nested.Picture)), $"clip{_clips.Count + 1}");
                }
            }
        }
    }

    /// <summary>Gets the shapes that symbols repeat, in the order of their names.</summary>
    internal List<Path2D> Symbols { get; } = [];

    /// <summary>Gets the pictures that are placed more than once.</summary>
    internal List<Picture> Shared { get; } = [];

    /// <summary>Gets each clip and the name that the file gives it.</summary>
    internal IEnumerable<(RectD Area, int Decimals, string Id)> Clips
        => _clips.Select(clip => (clip.Key.Area, clip.Key.Decimals, clip.Value));

    /// <summary>Gets the most that a picture is enlarged on the page. It can be too high, but never too low.</summary>
    internal double ScaleOf(Picture picture)
    {
        return _pictures[picture].Scale;
    }

    internal int DecimalsOf(Picture picture)
    {
        return SvgNumber.PositionDecimals(_pictures[picture].Scale);
    }

    internal int DecimalsOf(Path2D symbol)
    {
        return SvgNumber.PositionDecimals(_symbols[symbol].Scale);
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

    internal string IdOf(RectD clip, Picture picture)
    {
        return _clips[(clip, DecimalsOf(picture))];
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

        // Go backward, because the caller reverses the list. Names then count from the outermost picture inward, and in
        // paint order within each.
        for (var i = picture.Commands.Length - 1; i >= 0; i--)
        {
            if (picture.Commands[i] is PictureCommand.Nested nested)
            {
                AddWithChildren(nested.Picture, order);
            }
        }

        order.Add(picture);
    }

    private void AddSymbol(Path2D symbol, double scale)
    {
        if (!_symbols.TryGetValue(symbol, out var part))
        {
            Symbols.Add(symbol);
            part = new Part { Id = $"symbol{Symbols.Count}" };
            _symbols.Add(symbol, part);
        }

        part.Place(scale);
    }

    private sealed class Part
    {
        internal double Scale { get; set; }

        internal int Uses { get; private set; }

        internal string? Id { get; set; }

        internal void Place(double scale)
        {
            Scale = Math.Max(Scale, scale);
            Uses++;
        }
    }
}
