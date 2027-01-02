// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Drawing;

/// <summary>An immutable drawing. Make one with a <see cref="PictureBuilder"/>.</summary>
/// <remarks>A picture can be a small symbol or a whole page. Threads can share one.</remarks>
public sealed class Picture
{
    internal Picture(
        SizeD size, RectD? inkBounds, ImmutableArray<PictureCommand> commands, ImmutableArray<PicturePart> parts,
        ImmutableArray<Picture> hidden, bool hasNames)
    {
        Size = size;
        InkBounds = inkBounds;
        Commands = commands;
        Parts = parts;
        Hidden = hidden;
        HasNames = hasNames;
    }

    /// <summary>Gets the size of the page. The page starts at the origin.</summary>
    /// <remarks>
    /// This is the size of the output when the picture is written on its own. It does not limit what the picture holds,
    /// and a picture placed inside another is not cut off at its page.
    /// </remarks>
    public SizeD Size { get; }

    /// <summary>Gets a rectangle around the recorded marks, or no value for an empty picture.</summary>
    /// <remarks>
    /// It can reach outside the page, and it can be larger than the ink. It allows for the longest cap and corner that
    /// each pen can draw. A rotated picture counts as the rectangle around its rotated bounds. Even a path whose
    /// contours cancel can have bounds. For a shape without its stroke, use <see cref="Path2D.Bounds"/>.
    /// </remarks>
    public RectD? InkBounds { get; }

    /// <summary>Sends every mark to a sink in paint order, with those of the pictures inside this one.</summary>
    /// <remarks>
    /// The sink decides for each picture inside this one whether to look into it. A picture that is placed many times arrives
    /// as often, so a small picture can hold a very large number of marks. For untrusted input, limit how many the sink accepts.
    /// An exception from the sink ends the replay and reaches the caller. Replay makes no further calls, even to end
    /// a picture, part or line of text that has already begun.
    /// </remarks>
    /// <param name="sink">What receives the marks.</param>
    /// <exception cref="ArgumentNullException"><paramref name="sink"/> is null.</exception>
    public void Replay(PictureSink sink)
    {
        ArgumentNullException.ThrowIfNull(sink);

        PictureReplay.Run(this, sink);
    }

    /// <summary>Gets the steps in paint order.</summary>
    internal ImmutableArray<PictureCommand> Commands { get; }

    /// <summary>Gets the named parts in the order that they were drawn. Pictures inside this one keep their own.</summary>
    internal ImmutableArray<PicturePart> Parts { get; }

    /// <summary>Gets the pictures with names that were placed here but show nothing, so no step stands for them.</summary>
    /// <remarks>A name in them is a known name. It is not a mistake to ask for a part that happens to be empty.</remarks>
    internal ImmutableArray<Picture> Hidden { get; }

    /// <summary>Gets whether this picture or any picture inside it has a named part.</summary>
    internal bool HasNames { get; }
}
