// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;

namespace Axiotypic.Numerics;

// Columns of finite doubles for exact dot products between many pairs of them. Each value is split into its
// significand and exponent once, which otherwise takes about half the time of a product.
internal sealed class ExactColumns(int rows, int count) : IDisposable
{
    private readonly long[] _significands = ArrayPool<long>.Shared.Rent(checked(rows * count));
    private readonly short[] _exponents = ArrayPool<short>.Shared.Rent(checked(rows * count));

    // Set every column before a product reads it.
    internal void Set(int column, ReadOnlySpan<double> values) =>
        ExactDotProduct.Split(values, _significands.AsSpan(column * rows, rows), _exponents.AsSpan(column * rows, rows));

    internal ExactProductSum Dot(int left, int right, CancellationToken cancellationToken) =>
        ExactDotProduct.Compute(_significands.AsSpan(left * rows, rows), _exponents.AsSpan(left * rows, rows),
            _significands.AsSpan(right * rows, rows), _exponents.AsSpan(right * rows, rows), cancellationToken);

    public void Dispose()
    {
        ArrayPool<long>.Shared.Return(_significands);
        ArrayPool<short>.Shared.Return(_exponents);
    }
}
