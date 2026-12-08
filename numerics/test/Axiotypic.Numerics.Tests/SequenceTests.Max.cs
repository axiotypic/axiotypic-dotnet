// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

public partial class SequenceTests
{
    [Fact]
    public void Max_Array_Int32()
    {
        var sequence = Enumerable.Range(1, 500).Union(Enumerable.Range(0, 100)).ToArray();
        var max = Sequence.Max(sequence);
        Assert.Equal(500, max);
    }

    [Fact]
    public void Max_Enumerable_Int32()
    {
        var sequence = Enumerable.Range(1, 500).Union(Enumerable.Range(0, 100));
        var max = Sequence.Max(sequence);
        Assert.Equal(500, max);
    }

    [Fact]
    public void Max_Array_Double()
    {
        var sequence = Enumerable.Range(1, 500).Union(Enumerable.Range(0, 100))
            .Select(i => i / 3.33)
            .ToArray();
        var max = Sequence.MaxFloatingPoint(sequence);
        Assert.Equal(150.15015015015015, max);
    }

    [Fact]
    public void Max_Array_Decimal()
    {
        var sequence = Enumerable.Range(1, 500).Union(Enumerable.Range(0, 100))
            .Select(i => i / 3.33m)
            .ToArray();
        var max = Sequence.Max(sequence);
        Assert.Equal(150.15015015015015015015015015m, max);
    }

    [Fact]
    public void MaxFloatingPoint_EmptyArrayAndIteratorNaN_ReturnNaN()
    {
        Assert.True(double.IsNaN(Array.Empty<double>().MaxFloatingPoint()));
        IEnumerable<double> leadingNaN = new List<double> { double.NaN, 1.0, 2.0 }.Where(_ => true);
        Assert.True(double.IsNaN(leadingNaN.MaxFloatingPoint()));
        Assert.True(double.IsNaN(Sequence.Max(new List<double> { 1.0, double.NaN }.Where(_ => true))));
    }
}
