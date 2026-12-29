// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Testing;

namespace Axiotypic.Statistics.Regression;

public sealed class DenseMixedSystemTests
{
    [Fact]
    public void TheHalfLogDeterminantDoesNotCopyTheFactor()
    {
        // The determinant of I + vv' is 1 + v'v.
        const int Order = 20;
        double[] v = [.. Enumerable.Range(0, Order).Select(i => Math.Sin(3 * i + 1))];
        var matrix = new double[Order * Order];
        for (var i = 0; i < Order; i++)
        {
            for (var j = 0; j < Order; j++)
            {
                matrix[i * Order + j] = v[i] * v[j] + (i == j ? 1 : 0);
            }
        }

        var factor = CholeskyFactorization.Create<double>(new ReadOnlyTensorSpan<double>(matrix, [Order, Order]));
        var system = new DenseMixedSystem(factor);
        Assert.Equal(0.5 * Math.Log(1 + v.Sum(x => x * x)), system.HalfLogDeterminant, 1e-14);

        var start = AllocationCounter.Start();
        _ = system.HalfLogDeterminant;
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - start);
    }
}
