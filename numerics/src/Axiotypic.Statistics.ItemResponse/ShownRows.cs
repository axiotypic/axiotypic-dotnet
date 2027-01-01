// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Chooses which rows of a long table to show.</summary>
internal static class ShownRows
{
    /// <summary>Keeps the first and the last rows, up to the limit of the options.</summary>
    public static (int[] Rows, OmittedRows? Omitted) Choose(int count, ContentOptions options)
    {
        var shown = Math.Min(count, options.MaxRows ?? count);
        var last = shown / 2;
        var first = shown - last;
        int[] rows = [.. Enumerable.Range(0, first), .. Enumerable.Range(count - last, last)];
        return (rows, shown < count ? new OmittedRows(first, count - shown) : null);
    }

    /// <summary>Says how many small p-values chance alone gives in a search of this many.</summary>
    public static RichText DescribeChance(ContentOptions options, int tested, string plural) => options.Text(
        $"{tested} {plural} have a p-value. If the model is right for all of them, about {0.05 * tested:0.#} fall below 0.05 by chance.");
}
