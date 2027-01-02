// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace StudyDesigner.Core.Kinds;

/// <summary>What the programs that the page shows have in common.</summary>
internal static class CodeText
{
    /// <summary>
    /// The end of a program that looks for a size. There can be none because the search stopped or because none exists.
    /// </summary>
    public const string DescribeSize = """

        static string Describe(PlannedSize needed) => needed.Status switch
        {
            PlannedSizeStatus.Found => $"{needed.Size}",
            PlannedSizeStatus.LargestSizeTooSmall => $"over {needed.LargestSize:N0}",
            _ => "none",
        };

        """;

    /// <summary>Writes a number as C# reads it.</summary>
    public static string Write(double value) => value.ToString("0.###############", CultureInfo.InvariantCulture);
}
