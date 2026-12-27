// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.AutomaticDifferentiation;

/// <summary>An input or parameter. Its gradient occupies the same block in the corresponding gradient buffer.</summary>
public sealed class Slot : Variable
{
    internal Slot(object owner, int id, Operation kind, int rows, int columns, int offset)
        : base(owner, id, kind, rows, columns) => Offset = offset;

    /// <summary>Zero-based offset in the input or parameter buffer, in elements.</summary>
    public int Offset { get; }
}
