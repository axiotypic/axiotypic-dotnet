// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

public partial class SequenceTests
{
    [Fact]
    public void Mean_Enumerable_Int32_Int32()
    {
        IEnumerable<int> sequence = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10];
        var mean = Sequence.Mean<int, int>(sequence);
        Assert.Equal(5, mean);
    }

    [Fact]
    public void Mean_Array_Int32_Double()
    {
        int[] sequence = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10];
        var mean = Sequence.Mean<int, double>(sequence);
        Assert.Equal(5.5, mean);
    }

    [Fact]
    public void Mean_List_Double()
    {
        var sequence = Enumerable.Range(1, 500).Select(i => i * 3.333).ToList();
        var mean = Sequence.Mean(sequence);
        Assert.Equal(834.91650000000016, mean, 20E-14);
    }
}
