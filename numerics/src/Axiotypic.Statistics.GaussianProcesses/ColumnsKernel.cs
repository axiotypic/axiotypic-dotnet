// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics.Tensors;
using System.Runtime.InteropServices;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.GaussianProcesses;

// Applies a kernel to some of the feature columns, in the order given.
internal sealed class ColumnsKernel : Kernel
{
    // Rows of this many elements or fewer are copied to the stack.
    private const int StackLimit = 16;
    private const int BlockRows = 256;

    private readonly Kernel _kernel;
    private readonly int[] _columns;

    // The columns are distinct, not negative and as many as the kernel needs.
    internal ColumnsKernel(Kernel kernel, int[] columns, string[] featureNames)
    {
        _kernel = kernel;
        _columns = columns;
        FeatureNames = ImmutableCollectionsMarshal.AsImmutableArray(featureNames);
        LeastColumns = columns.Max() + 1;
    }

    public override IReadOnlyList<string> FeatureNames { get; }

    internal override int LeastColumns { get; }

    internal override bool CanBeNegative => _kernel.CanBeNegative;

    internal override double Maximum => _kernel.Maximum;

    internal override double MaximumCancelable => _kernel.MaximumCancelable;

    internal override bool TryGetVariance(out ExactProductSum variance) => _kernel.TryGetVariance(out variance);

    internal override double Cancelable(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        var pair = Pair(stackalloc double[2 * StackLimit]);
        Select(x, y, pair);
        return _kernel.Cancelable(pair[.._columns.Length], pair[_columns.Length..]);
    }

    internal override bool Cancels(ReadOnlySpan<double> x, ReadOnlySpan<double> y, double scaledCovariance)
    {
        var pair = Pair(stackalloc double[2 * StackLimit]);
        Select(x, y, pair);
        return _kernel.Cancels(pair[.._columns.Length], pair[_columns.Length..], scaledCovariance);
    }

    internal override double Evaluate(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        var pair = Pair(stackalloc double[2 * StackLimit]);
        Select(x, y, pair);
        return _kernel.Evaluate(pair[.._columns.Length], pair[_columns.Length..]);
    }

    internal override double EvaluateScaled(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        var pair = Pair(stackalloc double[2 * StackLimit]);
        Select(x, y, pair);
        return _kernel.EvaluateScaled(pair[.._columns.Length], pair[_columns.Length..]);
    }

    internal override (double Significand, int Exponent) EvaluateWide(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        var pair = Pair(stackalloc double[2 * StackLimit]);
        Select(x, y, pair);
        return _kernel.EvaluateWide(pair[.._columns.Length], pair[_columns.Length..]);
    }

    internal override bool IsZero(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        var pair = Pair(stackalloc double[2 * StackLimit]);
        Select(x, y, pair);
        return _kernel.IsZero(pair[.._columns.Length], pair[_columns.Length..]);
    }

    internal override ExactProductSum ExactCovariance(ReadOnlySpan<double> x, ReadOnlySpan<double> y,
        int weightPower = 0)
    {
        var pair = Pair(stackalloc double[2 * StackLimit]);
        Select(x, y, pair);
        return _kernel.ExactCovariance(pair[.._columns.Length], pair[_columns.Length..], weightPower);
    }

    // Copies the columns of a block of rows, so that the kernel can use vectors.
    internal override bool TryFill(ReadOnlySpan<double> x, in MatrixLanes<double> y, Span<double> row)
    {
        var width = _columns.Length;
        var rented = ArrayPool<double>.Shared.Rent(checked((Math.Min(BlockRows, row.Length) + 1) * width));
        try
        {
            var selected = rented.AsSpan(0, width);
            Select(x, selected);
            for (var start = 0; start < row.Length; start += BlockRows)
            {
                var count = Math.Min(BlockRows, row.Length - start);
                var block = rented.AsSpan(width, count * width);
                for (var j = 0; j < count; j++)
                {
                    Select(y.Get(start + j), block.Slice(j * width, width));
                }

                using var lanes = new MatrixLanes<double>(
                    new ReadOnlyTensorSpan<double>(block, [count, width]), reread: true);
                if (!_kernel.TryFill(selected, lanes, row.Slice(start, count)))
                {
                    return false;
                }
            }

            return true;
        }
        finally
        {
            ArrayPool<double>.Shared.Return(rented);
        }
    }

    private Span<double> Pair(Span<double> stack) =>
        _columns.Length <= StackLimit ? stack[..(2 * _columns.Length)] : new double[2 * _columns.Length];

    private void Select(ReadOnlySpan<double> x, ReadOnlySpan<double> y, Span<double> pair)
    {
        Select(x, pair);
        Select(y, pair[_columns.Length..]);
    }

    private void Select(ReadOnlySpan<double> row, Span<double> selected)
    {
        for (var k = 0; k < _columns.Length; k++)
        {
            selected[k] = row[_columns[k]];
        }
    }
}
