// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

public class GuardSequenceTests
{
    [Fact]
    public void SameLength_TwoSpans_SameLength_NoThrow()
    {
        GuardSequence.SameLength([1, 2, 3], [4, 5, 6]);
    }

    [Fact]
    public void SameLength_TwoSpans_DifferentLength_Throws()
    {
        _ = Assert.Throws<NumericsArgumentException>(
            () => GuardSequence.SameLength([1, 2, 3], [4, 5]));
    }

    [Fact]
    public void SameLength_ThreeSpans_SameLength_NoThrow()
    {
        GuardSequence.SameLength([1, 2, 3], [4, 5, 6], [7, 8, 9]);
    }

    [Fact]
    public void SameLength_ThreeSpans_FirstDifferent_Throws()
    {
        _ = Assert.Throws<NumericsArgumentException>(
            () => GuardSequence.SameLength([1, 2, 3], [4, 5], [7, 8, 9]));
    }

    [Fact]
    public void SameLength_ThreeSpans_LastDifferent_Throws()
    {
        _ = Assert.Throws<NumericsArgumentException>(
            () => GuardSequence.SameLength([1, 2, 3], [4, 5, 6], [7, 8]));
    }
}
