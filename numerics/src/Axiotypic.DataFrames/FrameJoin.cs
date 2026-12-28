// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>A joined frame and the source positions of its rows. The result owns all three.</summary>
public sealed class FrameJoin
{
    internal FrameJoin(ReadOnlyDataFrame frame, int[] left, int[] right) =>
        (Frame, LeftRows, RightRows) = (frame, Array.AsReadOnly(left), Array.AsReadOnly(right));

    /// <summary>Gets the copied columns in left order followed by the non-key right columns.</summary>
    public ReadOnlyDataFrame Frame { get; }

    /// <summary>Gets the zero-based left input position of each output row.</summary>
    public IReadOnlyList<int> LeftRows { get; }

    /// <summary>Gets the zero-based right input position of each output row, or -1 if unmatched.</summary>
    public IReadOnlyList<int> RightRows { get; }
}
