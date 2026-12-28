// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Content;

namespace Axiotypic.CommandLine;

/// <summary>Values in lines of text and in tables.</summary>
internal static class ResultValue
{
    /// <summary>
    /// A value in the current culture, as .NET writes it. The text keeps its direction marks if it comes from a number or a date.
    /// </summary>
    /// <remarks>Axiotypic.Content writes a date without a format in its own way, which would change the output of a tool.</remarks>
    public static TextRun Of(object? value, string? format) =>
        ValueText.MarkRun(
            value,
            (value is IFormattable formattable ? formattable.ToString(format, CultureInfo.CurrentCulture) : value?.ToString()) ?? "");
}
