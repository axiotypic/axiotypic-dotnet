// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.InteropServices;
using Axiotypic.Numerics.LinearAlgebra;
using CommunityToolkit.HighPerformance;

namespace Axiotypic.Numerics;

public sealed class PartialOverlapTests
{
    [Fact]
    public void OverlapUsesTheFullByteRangeOfEachElement()
    {
        Span<int> data = stackalloc int[3];
        // SAFETY: The byte span covers exactly the same storage as the three integers.
        unsafe
        {
            var bytes = MemoryMarshal.AsBytes(data);
            var middle = data.Slice(1, 1);
            for (var start = 0; start <= bytes.Length - 2; start++)
            {
                var pair = bytes.Slice(start, 2);
                var expected = start is >= 3 and <= 7;
                Assert.Equal(expected, SpanViews.Overlaps<int, byte>(middle, pair));
                Assert.Equal(expected, SpanViews.Overlaps<byte, int>(pair, middle));
            }
        }
    }

    [Fact]
    public void EqualityMasksCannotOverwriteUnreadInput()
    {
        byte[] input = [1, 0, 1, 0];
        byte[] other = [1, 1, 1];
        Assert.Throws<NumericsArgumentException>("destination", () =>
            SpanPrimitives.Equals<byte>(input.AsSpan(0, 3), other, Mask(input)));
        Assert.Throws<NumericsArgumentException>("destination", () =>
            SpanPrimitives.Equals<byte>(other, input.AsSpan(0, 3), Mask(input)));
        Assert.Throws<NumericsArgumentException>("destination", () =>
            SpanPrimitives.Equals<byte>(input.AsSpan(0, 3), (byte)1, Mask(input)));
        Assert.Equal([1, 0, 1, 0], input);

        static Span<bool> Mask(byte[] bytes)
        {
            // SAFETY: Each byte is zero or one, and the view stays within the array.
            unsafe
            {
                return MemoryMarshal.Cast<byte, bool>(bytes.AsSpan(1));
            }
        }
    }

    [Fact]
    public void AByteOffsetIsNotAnInPlaceOperation()
    {
        double[] data = [1, 2, 3, 4];
        var curve = Interpolation.Linear([1, 3], [2, 6]);
        var filter = SavitzkyGolay.Create(3, 1);
        Assert.Throws<NumericsArgumentException>("destination", () =>
            curve.Evaluate(data.AsSpan(0, 3), ShiftByOneByte<double>(data)));
        Assert.Throws<NumericsArgumentException>("destination", () =>
            filter.Filter(data.AsSpan(0, 3), ShiftByOneByte<double>(data)));
        Assert.Throws<NumericsArgumentException>("destination", () =>
            MovingAverage.Simple(data, 2, ShiftByOneByte<double>(data)));
        Assert.Equal([1.0, 2, 3, 4], data);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void AdditionRejectsOverlappingBytesBeforeWriting(int stride)
    {
        NaInt<int>[] data = [1, 2, 3, 4];
        Assert.Throws<NumericsArgumentException>("destination", () =>
        {
            var input = data.AsReadOnlyTensorSpan([2], [stride]);
            var destination = new TensorSpan<NaInt<int>>(ShiftByOneByte<NaInt<int>>(data), [2], [stride]);
            NaNumberPrimitives.Add(input, input, destination);
        });
        Assert.Equal([1, 2, 3, 4], data);
    }

    [Fact]
    public void AddingToAStridedMatrixCannotOverwritePartOfTheLastRow()
    {
        int[] data = [1, 2, 3, 4, 5, 6];
        Assert.Throws<ArgumentException>("destination", () =>
        {
            var shifted = ShiftByOneByte<int>(data);
            var input = Span2D<int>.DangerousCreate(ref shifted[0], 2, 1, 1);
            var destination = Span2D<int>.DangerousCreate(ref data[3], 2, 1, 1);
            NumericMatrixPrimitives.Add(input, 1, destination);
        });
        Assert.Equal([1, 2, 3, 4, 5, 6], data);
    }

    private static Span<T> ShiftByOneByte<T>(Span<T> data) where T : unmanaged
    {
        // SAFETY: the cast keeps only complete elements inside the array. The tests use numeric types.
        unsafe
        {
            return MemoryMarshal.Cast<byte, T>(MemoryMarshal.AsBytes(data)[1..]);
        }
    }
}
