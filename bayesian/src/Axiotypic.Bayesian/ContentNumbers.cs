// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Content;

namespace Axiotypic.Bayesian;

/// <summary>Numbers in the cells of a table whose digits do not follow <see cref="ContentOptions.MaxDigits"/>.</summary>
internal static class ContentNumbers
{
    /// <summary>What a cell shows for a number that is not available.</summary>
    public const string Unavailable = "-";

    /// <summary>The note below a table that has such a cell.</summary>
    public const string UnavailableNote = "- means unavailable.";

    /// <summary>
    /// The number format of a report. Without this, a provider that has none would give that of the machine.
    /// </summary>
    public static NumberFormatInfo Format(ContentOptions options) =>
        options.FormatProvider.GetFormat(typeof(NumberFormatInfo)) as NumberFormatInfo ?? NumberFormatInfo.InvariantInfo;

    /// <summary>A number, or a dash for NaN.</summary>
    public static string Show(double value, string format, NumberFormatInfo numbers) =>
        double.IsNaN(value) ? Unavailable : value.ToString(format, numbers);

    /// <summary>The note, if a cell after the first column needs it. The first holds a name, which can be a dash.</summary>
    public static bool NeedNote(IEnumerable<string[]> rows) => rows.Any(row => row.AsSpan(1).Contains(Unavailable));
}
