// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

/// <summary>A table of a prepared figure, with the keys that find it. Get the entries from <see cref="PreparedFigure.Tables"/>.</summary>
public sealed class PreparedTableEntry
{
    private readonly Func<PreparedTable> _table;

    internal PreparedTableEntry(string? panelKey, string key, Func<PreparedTable> table)
    {
        PanelKey = panelKey;
        Key = key;
        _table = table;
    }

    /// <summary>Gets the key of the panel, such as <c>panel-1</c>. It is null for a surface, which has no panel key.</summary>
    public string? PanelKey { get; }

    /// <summary>Gets the key of the layer within its panel. The table of a surface has the key <c>surface</c>.</summary>
    /// <remarks>Layers of different panels can have the same key.</remarks>
    public string Key { get; }

    /// <summary>Gets the table. It is the same object that <see cref="PreparedFigure.GetTable(string, string)"/> returns for the two keys.</summary>
    /// <remarks>
    /// For a surface it is the one that <see cref="PreparedFigure.GetTable(string)"/> returns. That table can be far larger than
    /// the grid, so the first read makes it.
    /// </remarks>
    public PreparedTable Table => _table();
}
