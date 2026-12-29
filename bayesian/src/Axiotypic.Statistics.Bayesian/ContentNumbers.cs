// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using Axiotypic.Content;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Numbers in the cells of a table whose digits do not follow <see cref="ContentOptions.MaxDigits"/>.</summary>
internal static class ContentNumbers
{
    /// <summary>The note below a table that has a number that is not available.</summary>
    public const string UnavailableNote = "- means unavailable.";

    /// <summary>What a cell shows for such a number. A name can be a dash too, but it is another object.</summary>
    private static readonly RichText s_unavailable = "-";

    /// <summary>A number, or a dash for NaN.</summary>
    /// <remarks>
    /// The options format the number, because a writer treats a direction mark in a string as text from somebody else. Some
    /// cultures, such as Hebrew, put one before a minus sign.
    /// </remarks>
    public static RichText Show(double value, string format, ContentOptions options) => double.IsNaN(value)
        ? s_unavailable
        : options.Format(FormattableStringFactory.Create("{0:" + format + "}", value));

    /// <summary>Whether a cell shows a number that is not available, so that the table needs the note.</summary>
    public static bool NeedNote(IEnumerable<RichText[]> rows) =>
        rows.Any(row => row.Any(cell => ReferenceEquals(cell, s_unavailable)));

    // Keep five decimals for comparison with the individual contributions in the workflow example.
    // Fall back to significant digits for very large scores and differences that would round to zero.
    public static RichText Score(double value, ContentOptions options) =>
        Show(value, Math.Abs(value) is 0 or (>= 1e-5 and < 1e10) ? "F5" : "G6", options);
}
