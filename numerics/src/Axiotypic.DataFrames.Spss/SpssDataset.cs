// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Spss;

/// <summary>A frame, and the parts of the file that a frame cannot hold.</summary>
public sealed class SpssDataset
{
    private readonly Dictionary<string, SpssVariable> _byName;

    internal SpssDataset(ReadOnlyDataFrame frame, string? label, string? weightColumn, SpssVariable[] variables)
    {
        Frame = frame;
        Label = label;
        WeightColumn = weightColumn;
        // A read-only array wrapper would expose the variables through ICollection.SyncRoot.
        Variables = ImmutableCollectionsMarshal.AsImmutableArray(variables);
        _byName = variables.ToDictionary(variable => variable.Name, StringComparer.Ordinal);
    }

    /// <summary>Gets the values, with one column for each variable. If requested, a column of reasons follows each
    /// variable that declares missing codes.</summary>
    public ReadOnlyDataFrame Frame { get; }

    /// <summary>Gets the title of the file, or null if it has none. SPSS calls this the file label.</summary>
    public string? Label { get; }

    /// <summary>Gets the name of the column that weights the rows, or null if the file names none. The reader does not apply
    /// the weights.</summary>
    public string? WeightColumn { get; }

    /// <summary>Gets the variables in file order. A column of reasons is not a variable, so find a column by its name and
    /// not by its position here.</summary>
    public IReadOnlyList<SpssVariable> Variables { get; }

    /// <summary>Gets the variable with this exact, case-sensitive name.</summary>
    /// <exception cref="ArgumentException">There is no such variable.</exception>
    public SpssVariable Variable(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return _byName.TryGetValue(name, out var variable)
            ? variable
            : throw new ArgumentException($"The file has no variable '{MessageText.Describe(name)}'.", nameof(name));
    }

    /// <summary>Gets the variable with the name of this column. The type of the column does not matter.</summary>
    /// <exception cref="ArgumentException">There is no such variable.</exception>
    public SpssVariable Variable(ColumnRef column)
    {
        ArgumentNullException.ThrowIfNull(column);
        return _byName.TryGetValue(column.Name, out var variable)
            ? variable
            : throw new ArgumentException($"The file has no variable '{MessageText.Describe(column.Name)}'.", nameof(column));
    }
}
