// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace StudyDesigner.Core.Pages;

/// <summary>A table of results.</summary>
/// <param name="Title">What the table shows.</param>
/// <param name="Subtitle">How to read a cell.</param>
/// <param name="Headings">The heading of each column.</param>
/// <param name="Rows">The cells of each row, with one for each heading.</param>
public sealed record ResultTable(
    string Title, string Subtitle, ImmutableArray<string> Headings, ImmutableArray<ImmutableArray<string>> Rows)
{
    /// <summary>Whether the charts of the page show the same numbers. A page can then leave the table closed.</summary>
    public bool RepeatsCharts { get; init; }
}
