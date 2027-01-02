// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.CommandLine;

/// <summary>How a command writes its result.</summary>
public sealed class OutputFormat
{
    private readonly string _name;

    private OutputFormat(string name) => _name = name;

    /// <summary>Lines for a person to read.</summary>
    public static OutputFormat Text { get; } = new("text");

    /// <summary>Markdown with descriptions in place of images.</summary>
    public static OutputFormat Markdown { get; } = new("markdown");

    /// <summary>A complete HTML page with embedded images.</summary>
    public static OutputFormat Html { get; } = new("html");

    /// <summary>One JSON document, for another program to read.</summary>
    public static OutputFormat Json { get; } = new("json");

    // Every list that a writer can support. Writers share them, so none can be changed, even through a cast.
    internal static IReadOnlyList<OutputFormat> All { get; } = [Text, Markdown, Html, Json];

    internal static IReadOnlyList<OutputFormat> ContentOnly { get; } = [Text, Markdown, Html];

    internal static IReadOnlyList<OutputFormat> JsonOnly { get; } = [Json];

    /// <summary>Finds a format by its name, for example one from a configuration file.</summary>
    /// <param name="name">
    /// The name that <see cref="ToString"/> gives: <c>text</c>, <c>markdown</c>, <c>html</c> or <c>json</c>. As in the option
    /// of <see cref="ResultWriter{T}"/>, it must be in lowercase, with no space around it.
    /// </param>
    /// <param name="format">
    /// The format, which is the same instance as the property of this class, or <see langword="null"/> if no format has the
    /// name.
    /// </param>
    /// <returns>
    /// Whether a format has the name. A writer may not support it, so check <see cref="ResultWriter{T}.Supports"/> too.
    /// </returns>
    public static bool TryParse([NotNullWhen(true)] string? name, [NotNullWhen(true)] out OutputFormat? format)
    {
        format = All.FirstOrDefault(known => known._name == name);
        return format is not null;
    }

    /// <summary>The value that a user gives for this format.</summary>
    public override string ToString() => _name;
}
