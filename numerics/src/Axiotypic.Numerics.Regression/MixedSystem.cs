// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Regression;

// Coordinates exposed to the optimizer and the model always follow the original block order.
internal abstract class MixedSystem
{
    internal abstract int Order { get; }
    internal abstract double HalfLogDeterminant { get; }
    internal abstract void Solve(ReadOnlySpan<double> right, Span<double> result);

    // Sets only the entries of the result at the given indices. The gradient and leverage kernels read no others.
    internal abstract void SolveRow(ReadOnlySpan<int> indices, ReadOnlySpan<double> row, Span<double> result);
}

internal sealed class DenseMixedSystem(CholeskyFactorization factor) : MixedSystem
{
    private double[]? _inverse;

    internal override int Order => factor.Order;

    internal override double HalfLogDeterminant
    {
        get
        {
            var lower = factor.CopyL();
            var value = 0.0;
            for (var j = 0; j < Order; j++)
            {
                value += Math.Log(lower[j * Order + j]);
            }

            return value;
        }
    }

    internal override void Solve(ReadOnlySpan<double> right, Span<double> result) => factor.Solve(right, result);

    internal override void SolveRow(ReadOnlySpan<int> indices, ReadOnlySpan<double> row, Span<double> result)
    {
        _inverse ??= Inverse();
        foreach (var index in indices)
        {
            var column = _inverse.AsSpan(index * Order, Order);
            var sum = 0.0;
            for (var k = 0; k < indices.Length; k++)
            {
                sum += column[indices[k]] * row[k];
            }

            result[index] = sum;
        }
    }

    // The callers solve for every observation, and there are usually many more of those than coordinates.
    private double[] Inverse()
    {
        var inverse = new double[Order * Order];
        for (var j = 0; j < Order; j++)
        {
            var column = inverse.AsSpan(j * Order, Order);
            column[j] = 1;
            Solve(column, column);
        }

        return inverse;
    }
}
