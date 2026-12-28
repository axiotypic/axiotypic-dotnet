// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Data.Csv;

/// <summary>The observations for a single input column. Missing tokens do not contribute to its type.</summary>
public sealed class CsvColumnPreview
{
    internal CsvColumnPreview(string name) => Name = name;

    /// <summary>Gets the original header text.</summary>
    public string Name { get; }

    /// <summary>Gets the proposed scalar type, or null if there were no present values.</summary>
    public Type? SuggestedType { get; internal set; }

    /// <summary>Gets whether incompatible observations forced the suggestion to string.</summary>
    public bool HasConflicts { get; internal set; }

    /// <summary>Gets how many fields matched a declared missing token.</summary>
    public int MissingCount { get; internal set; }
}
