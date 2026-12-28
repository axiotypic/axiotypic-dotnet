// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;

namespace Axiotypic.CommandLine;

/// <summary>A column of a table. A tool makes a <see cref="TableColumn{TRow}"/>.</summary>
public abstract class TableColumn
{
    private protected TableColumn(string heading)
    {
        ArgumentNullException.ThrowIfNull(heading);
        Heading = DisplayText.Escape(heading);
    }

    /// <summary>The text above the column.</summary>
    public string Heading { get; }

    /// <summary>Where the heading and the values go. The default is <see cref="TableAlignment.Left"/>.</summary>
    public TableAlignment Alignment { get; init; }
}
