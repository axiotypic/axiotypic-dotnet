// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>A column requirement, independent of a frame and its column order. Use <see cref="Col.Named{T}"/> to make one.</summary>
public abstract class ColumnRef : IFrameField
{
    internal ColumnRef(string name, Type itemType) => (Name, ItemType) = (name, itemType);

    /// <inheritdoc/>
    public string Name { get; }

    /// <inheritdoc/>
    public Type ItemType { get; }

    // Import rules wrap the reference to the column that an operation sees after the read.
    internal virtual ColumnRef Destination => this;

    internal abstract bool Accepts(IReadOnlySeries series);
}
