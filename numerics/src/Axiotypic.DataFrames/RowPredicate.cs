// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>A rule that selects rows using a named, typed column. The rule holds no frame data.</summary>
public sealed class RowPredicate
{
    internal RowPredicate(Func<FrameColumnIndex, RowSelection> select) => Select = select;

    internal Func<FrameColumnIndex, RowSelection> Select { get; }
}
