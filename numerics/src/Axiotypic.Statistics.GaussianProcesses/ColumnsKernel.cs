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
        : base(kernel is ColumnsKernel ? kernel.Depth : kernel.Depth + 1, kernel.Work)
    {
        FeatureNames = ImmutableCollectionsMarshal.AsImmutableArray(featureNames);
        // The outer selection still requires every column it names, including any the inner one skips.
        LeastColumns = columns.Max() + 1;
        if (kernel is ColumnsKernel inner)
        {
            _kernel = inner._kernel;
            _columns = Array.ConvertAll(inner._columns, index => columns[index]);
        }
        else
        {
            _kernel = kernel;
            _columns = columns;
        }
    }

    internal Kernel Inner => _kernel;

    internal ReadOnlySpan<int> Columns => _columns;

    public override IReadOnlyList<string> FeatureNames { get; }

    internal override int LeastColumns { get; }

    internal override bool CanBeNegative => _kernel.CanBeNegative;

    internal override bool CanTruncate => _kernel.CanTruncate;

    internal override double Maximum => _kernel.Maximum;

    private protected override int RowPower(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        using var pair = new SelectedPair(this, x, y, stackalloc double[2 * StackLimit]);
        return _kernel.AmplificationPower(pair.First, pair.Second);
    }

    internal override double MaximumCancelable => _kernel.MaximumCancelable;

    internal override bool TryGetVariance(out ExactProductSum variance) => _kernel.TryGetVariance(out variance);

    internal override double Cancelable(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        using var pair = new SelectedPair(this, x, y, stackalloc double[2 * StackLimit]);
        return _kernel.Cancelable(pair.First, pair.Second);
    }

    internal override bool Cancels(ReadOnlySpan<double> x, ReadOnlySpan<double> y, double scaledCovariance)
    {
        using var pair = new SelectedPair(this, x, y, stackalloc double[2 * StackLimit]);
        return _kernel.Cancels(pair.First, pair.Second, scaledCovariance);
    }

    internal override KernelInterval LeafValue(ReadOnlySpan<double> x, ReadOnlySpan<double> y, int bits, int precision)
    {
        using var pair = new SelectedPair(this, x, y, stackalloc double[2 * StackLimit]);
        return _kernel.LeafValue(pair.First, pair.Second, bits, precision);
    }

    internal override double Evaluate(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        using var pair = new SelectedPair(this, x, y, stackalloc double[2 * StackLimit]);
        return _kernel.Evaluate(pair.First, pair.Second);
    }

    internal override double EvaluateScaled(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        using var pair = new SelectedPair(this, x, y, stackalloc double[2 * StackLimit]);
        return _kernel.EvaluateScaled(pair.First, pair.Second);
    }

    internal override (double Significand, int Exponent) EvaluateWide(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        using var pair = new SelectedPair(this, x, y, stackalloc double[2 * StackLimit]);
        return _kernel.EvaluateWide(pair.First, pair.Second);
    }

    internal override bool IsZero(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        using var pair = new SelectedPair(this, x, y, stackalloc double[2 * StackLimit]);
        return _kernel.IsZero(pair.First, pair.Second);
    }

    internal override ExactProductSum ExactCovariance(ReadOnlySpan<double> x, ReadOnlySpan<double> y,
        int weightPower = 0)
    {
        using var pair = new SelectedPair(this, x, y, stackalloc double[2 * StackLimit]);
        return _kernel.ExactCovariance(pair.First, pair.Second, weightPower);
    }

    // Copies the columns of a block of rows, so that the kernel can use vectors.
    internal override bool TryFill(ReadOnlySpan<double> x, in MatrixLanes<double> y, Span<double> row)
    {
        var width = _columns.Length;
        // Cap a block at the size of a matrix copy, or a single row when a row alone exceeds it.
        var rows = Math.Min(row.Length, Math.Clamp(MatrixLanes<double>.MaxCopiedElements / width, 1, BlockRows));
        using var buffer = new PooledBuffer<double>(checked((rows + 1) * width));
        var selected = buffer.Values[..width];
        Select(x, selected);
        for (var start = 0; start < row.Length;)
        {
            var count = Math.Min(rows, row.Length - start);
            var block = buffer.Values.Slice(width, count * width);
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

            start += count;
        }

        return true;
    }

    // The common case stays on the stack. A wide selection in a sum would otherwise allocate for every pair.
    private readonly ref struct SelectedPair : IDisposable
    {
        private readonly double[]? _rented;

        internal SelectedPair(ColumnsKernel kernel, ReadOnlySpan<double> x, ReadOnlySpan<double> y, Span<double> stack)
        {
            var width = kernel._columns.Length;
            if (width > StackLimit)
            {
                _rented = ArrayPool<double>.Shared.Rent(checked(2 * width));
                stack = _rented;
            }

            var first = stack[..width];
            var second = stack.Slice(width, width);
            kernel.Select(x, first);
            kernel.Select(y, second);
            First = first;
            Second = second;
        }

        internal ReadOnlySpan<double> First { get; }
        internal ReadOnlySpan<double> Second { get; }

        public void Dispose()
        {
            if (_rented is not null)
            {
                ArrayPool<double>.Shared.Return(_rented);
            }
        }
    }

    private void Select(ReadOnlySpan<double> row, Span<double> selected)
    {
        for (var k = 0; k < _columns.Length; k++)
        {
            selected[k] = row[_columns[k]];
        }
    }
}
