// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.ObjectModel;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public partial class SequenceTests
{
    [Fact]
    public void SumInteger_Array_Int32()
    {
        int[] v = [1, 2, 3, 4, 5];
        var sum = Sequence.SumChecked(v);
        Assert.Equal(15, sum);
    }

    [Fact]
    public void SumFloatingPoint_Array_Double()
    {
        double[] v = [1, 2, 3, 4, 5];
        var sum = Sequence.SumChecked(v);
        Assert.Equal(15.0, sum);
    }

    [Fact]
    public void SumFloatingPoint_Array_Double_with_NaN_returns_NaN()
    {
        double[] v = [1, 2, 3, 4, 5, double.NaN];
        var sum = Sequence.SumChecked(v);
        Assert.True(double.IsNaN(sum));
    }

    [Fact]
    public void SumInteger_Collection_Int32()
    {
        Collection<int> v = [1, 2, 3, 4, 5];
        var sum = Sequence.SumChecked(v);
        Assert.Equal(15, sum);
    }

    [Fact]
    public void SumFloatingPoint_Collection_Double()
    {
        Collection<double> v = [1, 2, 3, 4, 5];
        var sum = Sequence.SumChecked(v);
        Assert.Equal(15.0, sum);
    }

    [Fact]
    public void SumFloatingPoint_Enumerable_Double_with_NaN_returns_NaN()
    {
        var sum = Sequence.SumChecked(GetSequence());
        Assert.True(double.IsNaN(sum));

        static IEnumerable<double> GetSequence()
        {
            foreach (var i in Enumerable.Range(1, 5))
            {
                yield return i;
            }
            yield return double.NaN;
        }
    }

    [Fact]
    public void SumFloatingPoint_Array_Double_Many()
    {
        var v = Enumerable.Range(1, 5000).Union(Enumerable.Range(0, 100))
            .Select(i => i / 3.33)
            .ToArray();
        var sum = Sequence.SumChecked(v);
        Assert.Equal(3754504.5045045041, sum, 0.0000000005);
    }

    [Fact]
    public void SumFloatingPoint_Array_Double_Many_KahanBabushkaNeumaier()
    {
        var v = Enumerable.Range(1, 5000).Union(Enumerable.Range(0, 100))
            .Select(i => i / 3.33)
            .ToArray();
        var sum = Sequence.SumChecked(v, SummationCompensation.KahanBabushkaNeumaier);
        var expected = (double)(5000m * 5001m / 2m / 3.33m);
        Assert.Equal(expected, sum, 0.0000000005);
    }

    [Fact]
    public void SumInteger_Enumerable_Int32_OverflowThrows()
    {
        _ = Assert.Throws<OverflowException>(() => Sequence.SumChecked(GetSequence()));

        static IEnumerable<int> GetSequence()
        {
            yield return int.MaxValue;
            yield return 1;
        }
    }
}
