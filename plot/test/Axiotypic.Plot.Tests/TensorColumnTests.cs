// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics.Tensors;

namespace Axiotypic.Plot.Tests;

public class TensorColumnTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void StridedAndContiguousTensorsGiveTheSameTable()
    {
        // The rows of the matrix are the pairs (0, 10), (1, -7) and (10, 22). The -1 values are padding.
        double[] storage = [0, 10, -1, 1, -7, -1, 10, 22, -1];
        var matrix = new ReadOnlyTensorSpan<double>(storage, [3, 2], [3, 1]);
        var strided = Figure.Single(Plots.Points(
            Column.FromTensor(matrix.Slice([NRange.All, new NRange(0, 1)]).Squeeze()),
            Column.FromTensor(new ReadOnlyTensorSpan<double>(storage.AsSpan(1), [3], [3]))));
        var contiguous = Figure.Single(Plots.Points(
            Column.FromTensor(new ReadOnlyTensorSpan<double>([0, 1, 10])),
            Column.FromTensor(new ReadOnlyTensorSpan<double>([10, -7, 22]))));
        var arrays = Figure.Single(Plots.Points([0.0, 1, 10], [10.0, -7, 22]));

        Assert.Equal(TableEmitter.Write(arrays.Prepare(Token)), TableEmitter.Write(strided.Prepare(Token)));
        Assert.Equal(TableEmitter.Write(arrays.Prepare(Token)), TableEmitter.Write(contiguous.Prepare(Token)));
        Assert.Equal(arrays, strided);
    }

    [Fact]
    public void EveryLayoutKeepsTheOrderOfTheTensor()
    {
        int[] storage = [0, 1, 2, 3, 4, 5, 6, 7];

        Assert.Equal([0, 2, 4, 6], Column.FromTensor(new ReadOnlyTensorSpan<int>(storage, [4], [2])).Values);
        Assert.Equal([3, 6], Column.FromTensor(new ReadOnlyTensorSpan<int>(storage.AsSpan(3), [2], [3])).Values);
        Assert.Equal([5, 5, 5], Column.FromTensor(new ReadOnlyTensorSpan<int>(storage.AsSpan(5, 1), [3], [0])).Values);
        Assert.Equal([7], Column.FromTensor(new ReadOnlyTensorSpan<int>(storage.AsSpan(7))).Values);

        // .NET has no view that runs backward. It rejects a stride below zero, and Reverse makes a copy.
        Assert.Throws<ArgumentOutOfRangeException>(() => new ReadOnlyTensorSpan<int>(storage, [4], [-2]).Rank);
        var reversed = Tensor.Reverse(new ReadOnlyTensorSpan<int>(storage, [4], [2]));
        Assert.Equal([6, 4, 2, 0], Column.FromTensor(reversed.AsReadOnlyTensorSpan()).Values);
    }

    [Fact]
    public void AMissingValueKeepsItsPlaceInAStridedTensor()
    {
        double[] storage = [1, 0, double.NaN, 0, 3, 0];

        var column = Column.FromTensor(new ReadOnlyTensorSpan<double>(storage, [3], [2]));

        Assert.Equal([true, false, true], Enumerable.Range(0, 3).Select(column.IsValid));
    }

    [Fact]
    public void ChangingTheStorageAfterwardsHasNoEffect()
    {
        double[] storage = [1, 2, 3, 4];
        var dense = Column.FromTensor(new ReadOnlyTensorSpan<double>(storage));
        var strided = Column.FromTensor(new ReadOnlyTensorSpan<double>(storage, [2], [2]));

        storage.AsSpan().Fill(9);

        Assert.Equal([1, 2, 3, 4], dense.Values);
        Assert.Equal([1, 3], strided.Values);
    }

    [Fact]
    public void AnEmptyTensorGivesAnEmptyColumn()
    {
        Assert.Empty(Column.FromTensor(ReadOnlyTensorSpan<double>.Empty).Values);
        Assert.Empty(Column.FromTensor(new ReadOnlyTensorSpan<double>([])).Values);
        Assert.Empty(Column.FromTensor(new ReadOnlyTensorSpan<string>(["a", "b"], [0], [0])).Values);
    }

    [Fact]
    public void ATensorNeedsOneDimensionAndALengthThatFits()
    {
        double[] storage = [1, 2, 3, 4];

        var error = Assert.Throws<ArgumentException>(
            "values", () => Column.FromTensor(new ReadOnlyTensorSpan<double>(storage, [2, 2])));
        Assert.StartsWith("The tensor has 2 dimensions. A column needs one.", error.Message, StringComparison.Ordinal);

        // An extra dimension counts even when it adds no values. So does one with no values.
        Assert.Throws<ArgumentException>("values", () => Column.FromTensor(new ReadOnlyTensorSpan<double>(storage, [4, 1])));
        Assert.Throws<ArgumentException>("values", () => Column.FromTensor(new ReadOnlyTensorSpan<double>(storage, [0, 2])));

        // A stride of zero repeats one value, so this takes no memory until something copies it.
        Assert.Throws<ArgumentException>(
            "values", () => Column.FromTensor(new ReadOnlyTensorSpan<double>(storage, [(nint)Array.MaxLength + 1], [0])));
    }
}
