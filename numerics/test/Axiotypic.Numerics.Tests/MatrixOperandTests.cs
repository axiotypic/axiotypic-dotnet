// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;
using CommunityToolkit.HighPerformance;

namespace Axiotypic.Numerics;

public sealed class MatrixOperandTests
{
    public static TheoryData<bool, bool> Layouts => new()
    {
        { false, false },
        { false, true },
        { true, false },
        { true, true },
    };

    [Theory]
    [MemberData(nameof(Layouts))]
    public void AddElementwiseTakesEveryPairOfWritableAndReadOnlyMatrices(bool paddedLeft, bool paddedRight)
    {
        var left = Build([1, 2, 3, 4], paddedLeft, out _);
        var right = Build([10, 20, 30, 40], paddedRight, out _);
        ReadOnlyNumericMatrix<int> readOnlyLeft = left;
        ReadOnlyNumericMatrix<int> readOnlyRight = right;

        NumericMatrix<int>[] sums =
        [
            left.AddElementwise(right), left.AddElementwise(readOnlyRight),
            readOnlyLeft.AddElementwise(right), readOnlyLeft.AddElementwise(readOnlyRight),
        ];

        AssertIndependentResults([11, 22, 33, 44], sums, left, right);
    }

    [Theory]
    [MemberData(nameof(Layouts))]
    public void MultiplyElementwiseTakesEveryPairOfWritableAndReadOnlyMatrices(bool paddedLeft, bool paddedRight)
    {
        var left = Build([1, 2, 3, 4], paddedLeft, out _);
        var right = Build([10, 20, 30, 40], paddedRight, out _);
        ReadOnlyNumericMatrix<int> readOnlyLeft = left;
        ReadOnlyNumericMatrix<int> readOnlyRight = right;

        NumericMatrix<int>[] products =
        [
            left.MultiplyElementwise(right), left.MultiplyElementwise(readOnlyRight),
            readOnlyLeft.MultiplyElementwise(right), readOnlyLeft.MultiplyElementwise(readOnlyRight),
        ];

        AssertIndependentResults([10, 40, 90, 160], products, left, right);
    }

    // A second Add on the matrix types would break the declarations with var, because the compiler could not choose
    // between the two. MatrixConsumerTests checks earlier versions of C#, which a second Add elsewhere would also break.
    [Fact]
    public void ExistingCallsToAddStillCompile()
    {
        var writable = new NumericMatrix<int>([1, 2, 3, 4], 2, 2);
        ReadOnlyNumericMatrix<int> readOnly = writable;
        var add = writable.Add;
        var addToReadOnly = readOnly.Add;
        Func<NumericMatrix<int>, NumericMatrix<int>> typed = writable.Add;

        Assert.Equal([2, 4, 6, 8], Entries(add(writable)));
        Assert.Equal([2, 4, 6, 8], Entries(addToReadOnly(writable)));
        Assert.Equal([2, 4, 6, 8], Entries(typed(writable)));
        Assert.Equal([2, 4, 6, 8], Entries(writable.Add(other: writable)));
        Assert.Equal([2, 4, 6, 8], Entries(new[] { writable }.Select(writable.Add).Single()));
        Assert.Equal(0, NumericMatrix<int>.Empty.Add(default).RowCount);
        Assert.Equal(0, ReadOnlyNumericMatrix<int>.Empty.Add(default).RowCount);
        Assert.Throws<ArgumentException>("other", () => writable.Add(default));
        Assert.Throws<ArgumentException>("other", () => readOnly.Add(default));
    }

    [Fact]
    public void ElementwiseMethodsTakeNamedDefaultAndMethodGroupCalls()
    {
        var writable = new NumericMatrix<int>([1, 2, 3, 4], 2, 2);
        ReadOnlyNumericMatrix<int> readOnly = writable;

        Assert.Equal([2, 4, 6, 8], Entries(writable.AddElementwise(other: readOnly)));
        Assert.Equal([2, 4, 6, 8], Entries(new[] { readOnly }.Select(writable.AddElementwise).Single()));
        Assert.Equal(0, NumericMatrix<int>.Empty.AddElementwise(default).RowCount);
        Assert.Equal([1, 4, 9, 16], Entries(writable.MultiplyElementwise(other: readOnly)));
        Assert.Equal(0, NumericMatrix<int>.Empty.MultiplyElementwise(default).RowCount);
    }

    [Fact]
    public void TheMatrixProductDiffersFromTheElementwiseProduct()
    {
        var a = new NumericMatrix<double>([1, 2, 3, 4], 2, 2);
        var product = new NumericMatrix<double>(2, 2);
        var elementwise = new NumericMatrix<double>(2, 2);

        Matrix.Multiply(a.AsReadOnlyTensorSpan(), a.AsReadOnlyTensorSpan(), product.AsTensorSpan());
        Matrix.MultiplyElementwise(a, a, elementwise);

        Assert.Equal([7.0, 10, 15, 22], Entries(product));
        Assert.Equal([1.0, 4, 9, 16], Entries(elementwise));
        Assert.Equal([1.0, 4, 9, 16], Entries(a.MultiplyElementwise(a)));
    }

    [Theory]
    [MemberData(nameof(Layouts))]
    public void MultiplyElementwiseWritesOnlyTheElementsOfTheDestination(bool paddedInput, bool paddedDestination)
    {
        var x = Build([1, 2, 3, 4], paddedInput, out _);
        ReadOnlyNumericMatrix<int> y = Build([5, 6, 7, 8], paddedInput, out _);
        var destination = Build([0, 0, 0, 0], paddedDestination, out var storage);

        Matrix.MultiplyElementwise(x, y, destination);

        int[] expected = paddedDestination ? [5, 12, 99, 21, 32, 99] : [5, 12, 21, 32];
        Assert.Equal(expected, storage);
        Assert.Equal([1, 2, 3, 4], Entries(x));
        Assert.Equal([5, 6, 7, 8], y.ToArray().Cast<int>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MultiplyElementwiseCanReplaceEitherInput(bool padded)
    {
        var x = Build([1, 2, 3, 4], padded, out _);
        var y = Build([5, 6, 7, 8], padded, out _);

        Matrix.MultiplyElementwise(x, y, x);
        Assert.Equal([5, 12, 21, 32], Entries(x));

        Matrix.MultiplyElementwise(x, y, y);
        Assert.Equal([25, 72, 147, 256], Entries(y));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void MultiplyElementwiseRejectsPartialOverlapBeforeItWrites(int padding)
    {
        int[] data = [1, 2, 3, 4, 5, 6, 7, 8];
        var original = data.ToArray();
        var source = new NumericMatrix<int>(new Memory2D<int>(data, 0, 2, 2, padding));
        var destination = new NumericMatrix<int>(new Memory2D<int>(data, 2 + padding, 2, 2, padding));
        var other = new NumericMatrix<int>([1, 2, 3, 4], 2, 2);

        Assert.Throws<ArgumentException>("destination", () => Matrix.MultiplyElementwise(source, other, destination));
        Assert.Throws<ArgumentException>("destination", () => Matrix.MultiplyElementwise(other, source, destination));
        Assert.Equal(original, data);
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 1)]
    [InlineData(4, 1)]
    public void AShapeThatDiffersIsRejectedBeforeAnyWrite(int rows, int columns)
    {
        var x = new NumericMatrix<int>([1, 2, 3, 4], 2, 2);
        ReadOnlyNumericMatrix<int> readOnly = x;
        var wrong = new ReadOnlyNumericMatrix<int>(rows, columns);
        var wrongDestination = Ones(rows, columns);
        var destination = Ones(2, 2);

        Assert.Throws<ArgumentException>("other", () => x.AddElementwise(wrong));
        Assert.Throws<ArgumentException>("other", () => readOnly.AddElementwise(wrong));
        Assert.Throws<ArgumentException>("other", () => x.MultiplyElementwise(wrong));
        Assert.Throws<ArgumentException>("other", () => readOnly.MultiplyElementwise(wrong));
        Assert.Throws<ArgumentException>("y", () => Matrix.MultiplyElementwise(x, wrong, destination));
        Assert.Throws<ArgumentException>("destination", () => Matrix.MultiplyElementwise(x, x, wrongDestination));
        Assert.All(Entries(destination), static value => Assert.Equal(1, value));
        Assert.All(Entries(wrongDestination), static value => Assert.Equal(1, value));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MultiplyElementwiseIntoADestinationAllocatesNothing(bool padded)
    {
        var x = Build([1, 2, 3, 4], padded, out _);
        ReadOnlyNumericMatrix<int> y = Build([5, 6, 7, 8], padded, out _);
        var destination = Build([0, 0, 0, 0], padded, out _);
        Matrix.MultiplyElementwise(x, y, destination);

        var before = AllocationCounter.Start();
        Matrix.MultiplyElementwise(x, y, destination);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
        Assert.Equal([5, 12, 21, 32], Entries(destination));
    }

    // Changes each result, and then an operand, to show that they share no storage.
    private static void AssertIndependentResults(int[] expected, NumericMatrix<int>[] results, NumericMatrix<int> left,
        NumericMatrix<int> right)
    {
        var operands = Entries(left).Concat(Entries(right)).ToArray();
        foreach (var result in results)
        {
            Assert.Equal(expected, Entries(result));
            result[0, 0] = -1;
        }

        Assert.Equal(operands, Entries(left).Concat(Entries(right)));
        left[1, 1] = right[1, 1] = -2;
        Assert.All(results, result => Assert.Equal(expected[3], result[1, 1]));
    }

    private static T[] Entries<T>(NumericMatrix<T> matrix) where T : struct, System.Numerics.INumber<T> =>
        [.. matrix.ToArray().Cast<T>()];

    private static NumericMatrix<int> Ones(int rows, int columns)
    {
        var data = new int[rows * columns];
        Array.Fill(data, 1);
        return new NumericMatrix<int>(data, rows, columns);
    }

    // A 2 by 2 matrix. With padding, a 99 follows each row and the rows are not contiguous.
    private static NumericMatrix<int> Build(int[] values, bool padded, out int[] storage)
    {
        storage = padded ? [values[0], values[1], 99, values[2], values[3], 99] : values;
        return new NumericMatrix<int>(new Memory2D<int>(storage, 0, 2, 2, padded ? 1 : 0));
    }
}
