// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Typography.Internal.Fonts;

/// <summary>The most that one font can ask for. A damaged font could otherwise use a lot of memory or time.</summary>
/// <param name="Bytes">The size of the file.</param>
/// <param name="Tables">The number of tables.</param>
/// <param name="Points">The number of points in one glyph, with all its components.</param>
/// <param name="Components">The number of components in one glyph, at every level.</param>
/// <param name="Depth">How deep components can nest.</param>
internal sealed record FontLimits(int Bytes, int Tables, int Points, int Components, int Depth)
{
    /// <summary>Well above what the test fonts need. DejaVu Sans nests components four deep.</summary>
    public static readonly FontLimits Default = new(32 * 1024 * 1024, 64, 20_000, 256, 8);

    public int InkSlots { get; init; } = 8192;
}
