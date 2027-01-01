// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.DataFrames.Import;

// Positions count from 1. The missing texts have no spaces at either end.
internal sealed record FixedWidthField(ColumnRef Column, int Start, int Width, ImmutableArray<string> Missing, bool MayOverlap)
{
    internal int End => Start + Width - 1;

    internal bool Overlaps(FixedWidthField other) => Start <= other.End && other.Start <= End;
}
