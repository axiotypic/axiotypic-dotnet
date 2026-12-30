// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace Axiotypic.DataFrames;

/// <summary>A joined frame and the source positions of its rows. The result owns all three.</summary>
/// <remarks>Positions always refer to the original inputs. A right join follows right input order, then left
/// order within each match. At least one position in each pair refers to an input row. A missing position is -1
/// and cannot be used in a <see cref="RowSelection"/>.</remarks>
public sealed class FrameJoin
{
    // Array.AsReadOnly would expose the arrays through ICollection.SyncRoot.
    internal FrameJoin(ReadOnlyDataFrame frame, int[] left, int[] right) =>
        (Frame, LeftRows, RightRows) = (frame, ImmutableCollectionsMarshal.AsImmutableArray(left),
            ImmutableCollectionsMarshal.AsImmutableArray(right));

    /// <summary>Gets the copied columns in left order followed by the non-key right columns.</summary>
    public ReadOnlyDataFrame Frame { get; }

    /// <summary>Gets the zero-based left input position of each output row, or -1 for a right-only row.</summary>
    public IReadOnlyList<int> LeftRows { get; }

    /// <summary>Gets the zero-based right input position of each output row, or -1 for a left-only row.</summary>
    public IReadOnlyList<int> RightRows { get; }
}
