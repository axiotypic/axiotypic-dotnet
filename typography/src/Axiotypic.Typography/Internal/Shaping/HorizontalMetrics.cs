// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Typography.Internal.Shaping;

/// <summary>
/// The advance width of each glyph in a face, in font units.
/// </summary>
internal sealed class HorizontalMetrics
{
    private readonly ushort[] _advanceWidths;

    /// <summary>
    /// Copies the advance widths, which are in glyph order.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="advanceWidths"/> is empty.</exception>
    public HorizontalMetrics(ReadOnlySpan<ushort> advanceWidths)
    {
        if (advanceWidths.IsEmpty)
        {
            throw new ArgumentException("A face has at least one advance width.", nameof(advanceWidths));
        }

        _advanceWidths = advanceWidths.ToArray();
    }

    /// <summary>
    /// Gets the advance width of a glyph. As in the 'hmtx' table, a glyph past the end has the last width.
    /// </summary>
    public int GetAdvanceWidth(uint glyphId)
    {
        return _advanceWidths[Math.Min(glyphId, (uint)_advanceWidths.Length - 1)];
    }
}
