// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;

namespace Axiotypic.Drawing;

/// <summary>Walks through a picture and the pictures inside it for a <see cref="PictureSink"/>.</summary>
internal static class PictureReplay
{
    internal static void Run(Picture root, PictureSink sink)
    {
        // An explicit stack keeps deep nesting from using up the stack of the thread. A flat picture needs neither stack.
        Stack<Place>? outer = null;
        Stack<int>? partEnds = null;
        var place = new Place(root, isText: false);
        while (true)
        {
            if (!place.Picture.Parts.IsEmpty)
            {
                ReplayParts(ref place, partEnds ??= new(), sink);
            }

            if (place.Step == place.Picture.Commands.Length)
            {
                if (outer is null || !outer.TryPop(out var parent))
                {
                    return;
                }

                if (place.IsText)
                {
                    sink.EndText();
                }
                else
                {
                    sink.EndPicture();
                }

                place = parent;
                continue;
            }

            switch (place.Picture.Commands[place.Step++])
            {
                case PictureCommand.Fill { Items.IsEmpty: true } fill:
                    sink.FillPath(fill.Path, fill.Color);
                    break;
                case PictureCommand.Fill fill:
                    sink.FillNumberedPath(fill.Path, fill.Items.AsSpan(), fill.Color);
                    break;
                case PictureCommand.Stroke stroke:
                    sink.DrawPath(stroke.Path, stroke.Pen);
                    break;
                case PictureCommand.Symbols { Items.IsEmpty: true } symbols:
                    sink.DrawSymbols(symbols.Symbol, symbols.Positions.AsSpan(), symbols.FillColor, symbols.Outline);
                    break;
                case PictureCommand.Symbols symbols:
                    sink.DrawNumberedSymbols(
                        symbols.Symbol, symbols.Positions.AsSpan(), symbols.Items.AsSpan(), symbols.FillColor, symbols.Outline);
                    break;
                case PictureCommand.Nested nested:
                    if (Begin(nested, sink))
                    {
                        (outer ??= new()).Push(place);
                        place = new(nested.Picture, nested.Text is not null);
                    }

                    break;
                case var other:
                    // Only the writer of SVG with bitmaps makes an image, in a copy that no caller sees.
                    throw new UnreachableException($"No replay for {other.GetType().Name}.");
            }
        }
    }

    private static bool Begin(PictureCommand.Nested nested, PictureSink sink)
    {
        // The builder places a text by its baseline alone.
        return nested.Text is { } text
            ? sink.BeginText(text, nested.Picture, new(nested.Transform.OffsetX, nested.Transform.OffsetY))
            : nested.Item is { } item
                ? sink.BeginNumberedPicture(nested.Picture, nested.Transform, nested.Clip, item)
                : sink.BeginPicture(nested.Picture, nested.Transform, nested.Clip);
    }

    /// <summary>Ends the parts that stop before the next step, and starts those that begin with it.</summary>
    private static void ReplayParts(ref Place place, Stack<int> ends, PictureSink sink)
    {
        var parts = place.Picture.Parts;
        while (true)
        {
            var starts = place.Part < parts.Length && parts[place.Part].Start == place.Step;

            // An empty part at the end of another can be inside it or after it. Only its depth tells which.
            var isInside = starts && parts[place.Part].Depth >= place.OpenParts;
            if (place.OpenParts > 0 && ends.Peek() == place.Step && !isInside)
            {
                _ = ends.Pop();
                place.OpenParts--;
                sink.EndPart();
            }
            else if (starts)
            {
                var part = parts[place.Part++];
                ends.Push(part.Start + part.Count);
                place.OpenParts++;
                sink.BeginPart(part.Name);
            }
            else
            {
                return;
            }
        }
    }

    private struct Place(Picture picture, bool isText)
    {
        public readonly Picture Picture = picture;
        public readonly bool IsText = isText;
        public int Step;
        public int Part;
        public int OpenParts;
    }
}
