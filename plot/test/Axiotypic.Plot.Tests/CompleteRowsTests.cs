// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Plot.Tests;

public class CompleteRowsTests
{
    private static readonly int[] _placeholders = [10, 20, 0, 40];

    [Fact]
    public void AMissingValueStoredAsZeroStaysMissingWhenAnotherRowIsLeftOut()
    {
        // Row 1 has no position. Row 2 has one, but its value is missing and the caller stored a zero in its place.
        var kept = Keep([new(0, 1), new(2, 2)]);

        Assert.Equal([10, 0, 40], kept.Values.Values);
        Assert.Equal([true, false, true], Enumerable.Range(0, 3).Select(kept.Values.IsValid));
    }

    private static PreparedColumn<int> Keep(ImmutableArray<RowRun> runs)
    {
        var values = Column.Copy(_placeholders, [true, true, false, true]);
        return new CompleteRows(runs, _placeholders.Length).Keep("color", values, default);
    }
}
