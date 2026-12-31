// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Drawing;

namespace Axiotypic.Plot;

/// <summary>The 257 colors of a color scale, from the lowest number to the highest.</summary>
/// <remarks>
/// <para>
/// Seventeen stops are 16 levels apart, and the levels between two stops mix them. The mix uses whole numbers only, so every
/// machine gives the same bytes. The middle of the range is the ninth stop itself.
/// </para>
/// <para>
/// The stops come from <c>plot/eng/ColorStops.cs</c>. The notes in <c>plot/eng/Color-scales.md</c> give the limits that they meet.
/// </para>
/// </remarks>
internal sealed class ColorLevels
{
    /// <summary>The number of the last level. The first is zero.</summary>
    public const int Last = 256;

    /// <summary>The level of the neutral color, or halfway up a scale from low to high.</summary>
    public const int Middle = Last / 2;

    private const int Step = 16;

    // Higher numbers stand out more from the page in both themes, so they are darker on a light page and lighter on a dark one. To
    // make them darker on both, put the stops of the dark theme in the opposite order.
    private static readonly ColorLevels _lowToHighLight = new(
        0xaf8d44, 0xa2874a, 0x96814f, 0x8a7b53, 0x7e7556, 0x726f59, 0x66695b, 0x5a635c, 0x4f5d5e,
        0x43565f, 0x37505f, 0x2b4a60, 0x1d4360, 0x0d3c60, 0x00365d, 0x002f55, 0x00294c);

    private static readonly ColorLevels _lowToHighDark = new(
        0x3073b2, 0x417ab0, 0x5082ae, 0x5e89ac, 0x6d90a9, 0x7a97a6, 0x889ea3, 0x96a49f, 0xa4ab9c,
        0xb2b197, 0xbfb892, 0xcdbe8d, 0xdbc587, 0xe9cb80, 0xf7d178, 0xffd985, 0xffe2a6);

    private static readonly ColorLevels _aroundMiddleLight = new(
        0x003a69, 0x01457a, 0x004f8c, 0x015a9d, 0x1966a8, 0x3f71a4, 0x5c7c9e, 0x778798, 0x919191,
        0x968175, 0x9b7059, 0x9d5f3a, 0x9e4c10, 0x914100, 0x803900, 0x703100, 0x602900);

    private static readonly ColorLevels _aroundMiddleDark = new(
        0xbeddff, 0xa4d0ff, 0x89c3ff, 0x6cb5ff, 0x6fa7e1, 0x7099c4, 0x718ba7, 0x717d8b, 0x6f6f6f,
        0x8a796f, 0xa5816e, 0xc08a6c, 0xdb9269, 0xf69a65, 0xffaa7a, 0xffbe9a, 0xffd0b7);

    private readonly ImmutableArray<Rgba32> _colors;

    private ColorLevels(params ReadOnlySpan<int> stops)
    {
        var colors = ImmutableArray.CreateBuilder<Rgba32>(Last + 1);
        for (var level = 0; level < Last; level++)
        {
            var (stop, past) = (level / Step, level % Step);
            var (from, to) = (stops[stop], stops[stop + 1]);
            colors.Add(new(Mix(from, to, 16, past), Mix(from, to, 8, past), Mix(from, to, 0, past), 255));
        }

        var end = stops[^1];
        colors.Add(new(Mix(end, end, 16, 0), Mix(end, end, 8, 0), Mix(end, end, 0, 0), 255));
        _colors = colors.MoveToImmutable();

        // Half a step added first rounds a tie up.
        static byte Mix(int from, int to, int shift, int past) =>
            (byte)(((((from >> shift) & 255) * (Step - past)) + (((to >> shift) & 255) * past) + (Step / 2)) / Step);
    }

    /// <summary>Gets the color of a level.</summary>
    public Rgba32 this[int level] => _colors[level];

    /// <summary>Gets the colors for a scale with a middle value, or else for one from low to high.</summary>
    public static ColorLevels Get(bool hasMiddle, PlotTheme theme) => (hasMiddle, theme) switch
    {
        (false, PlotTheme.Light) => _lowToHighLight,
        (false, _) => _lowToHighDark,
        (true, PlotTheme.Light) => _aroundMiddleLight,
        (true, _) => _aroundMiddleDark,
    };
}
