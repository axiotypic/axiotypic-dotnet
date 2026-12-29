// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling.Tables;

/// <summary>Immutable support in dense cell order. False denotes an impossible cell.</summary>
/// <remarks>
/// A false entry marks a structural zero, a combination that cannot occur. Its count must be zero.
/// Use true when an outcome could have occurred, even if the sample contains no such observation.
/// The mask has one entry per cell, in the same order as <see cref="CountTable.Counts"/>.
/// </remarks>
public sealed class CellMask
{
    private readonly bool[]? _allowed;

    internal CellMask(int length)
    {
        Length = length;
    }

    internal CellMask(bool[] allowed) : this(allowed.Length)
    {
        _allowed = allowed;
    }

    /// <summary>Copies the support indicators after checking the dense limit.</summary>
    public static CellMask Create(bool[] allowed, int maxCells = CountTable.DefaultMaxCells)
    {
        ArgumentNullException.ThrowIfNull(allowed);
        ArgumentOutOfRangeException.ThrowIfZero(allowed.Length, nameof(allowed));
        TableLayout.CheckSize(allowed.Length, maxCells);
        return new CellMask((bool[])allowed.Clone());
    }

    /// <summary>Gets the number of positions, including exclusions.</summary>
    public int Length { get; }

    /// <summary>Gets whether the cell belongs to the support, independently of the observed count.</summary>
    public bool this[int cell]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(cell);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(cell, Length);
            return _allowed is null || _allowed[cell];
        }
    }
}
