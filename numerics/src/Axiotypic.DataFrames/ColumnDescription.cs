// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>Column metadata at the time of inspection. The category set is shared with the series.</summary>
public sealed class ColumnDescription
{
    internal ColumnDescription(int index, IReadOnlySeries series)
    {
        Index = index;
        Name = series.Name;
        ItemType = series.ItemType;
        Length = series.Length;
        Categories = series.Categories;
        IsCategorical = series.IsCategorical;
        IsOrdinal = series.IsOrdinal;
    }

    /// <summary>Gets the zero-based position in the frame.</summary>
    public int Index { get; }

    /// <summary>Gets the name, or null for an unnamed series.</summary>
    public string? Name { get; }

    /// <summary>Gets the series element type.</summary>
    public Type ItemType { get; }

    /// <summary>Gets the number of rows.</summary>
    public int Length { get; }

    /// <summary>Gets the categories without copying them. A caller who knows the type can use <see cref="IReadOnlyCategorySet{T}"/>.</summary>
    public IReadOnlyCategorySet Categories { get; }

    /// <summary>Gets whether the column had categories.</summary>
    public bool IsCategorical { get; }

    /// <summary>Gets whether those categories had an order.</summary>
    public bool IsOrdinal { get; }
}
