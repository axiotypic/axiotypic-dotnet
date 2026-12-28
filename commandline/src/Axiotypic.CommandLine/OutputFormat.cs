// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.CommandLine;

/// <summary>How a command writes its result.</summary>
public sealed class OutputFormat
{
    private readonly string _name;

    private OutputFormat(string name) => _name = name;

    /// <summary>Lines for a person to read.</summary>
    public static OutputFormat Text { get; } = new("text");

    /// <summary>Rows in columns that line up, for a person to read.</summary>
    public static OutputFormat Table { get; } = new("table");

    /// <summary>Markdown with descriptions in place of images.</summary>
    public static OutputFormat Markdown { get; } = new("markdown");

    /// <summary>A complete HTML page with embedded images.</summary>
    public static OutputFormat Html { get; } = new("html");

    /// <summary>One JSON document, for another program to read.</summary>
    public static OutputFormat Json { get; } = new("json");

    internal static IReadOnlyList<OutputFormat> All { get; } = [Text, Table, Markdown, Html, Json];

    /// <summary>The value that a user gives for this format.</summary>
    public override string ToString() => _name;
}
