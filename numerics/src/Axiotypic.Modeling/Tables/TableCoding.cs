// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Modeling.Tables;

/// <summary>Resolved coding for one table axis.</summary>
public sealed class TableCoding
{
    internal TableCoding(TableAxis axis, Coding coding)
    {
        Axis = axis;
        Kind = coding.Kind;
        if (Kind == CodingKind.Treatment)
            ReferenceIndex = coding.Reference is null ? 0 : axis.IndexOfKey(coding.Reference);
    }

    /// <summary>Gets the axis with its original ordered keys.</summary>
    public TableAxis Axis { get; }

    /// <summary>Gets treatment or sum coding.</summary>
    public CodingKind Kind { get; }

    /// <summary>Gets the position of the treatment reference, or null for sum coding.</summary>
    public int? ReferenceIndex { get; }

    internal int LevelIndex(int column) => column >= ReferenceIndex ? column + 1 : column;

    internal int Value(int observed, int selected) =>
        observed == selected ? 1 : Kind == CodingKind.Sum && observed == Axis.LevelCount - 1 ? -1 : 0;
}
