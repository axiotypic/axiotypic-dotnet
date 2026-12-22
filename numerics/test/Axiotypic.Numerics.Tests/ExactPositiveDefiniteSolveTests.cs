// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

public sealed class ExactPositiveDefiniteSolveTests
{
    [Theory]
    [InlineData(-512)]
    [InlineData(512)]
    public void CommonDenominatorCanLieOutsideDoubleRange(int exponent)
    {
        // A = [[4, 2, 0], [2, 3, 1], [0, 1, 2]] has determinant 12.
        // Scaling A and the right-hand side by s multiplies det(A) by s³.
        var rows = new ExactProductSum[][]
        {
            [Entry(4), Entry(2), default, Entry(1)],
            [Entry(3), Entry(1), default],
            [Entry(2), Entry(1)],
        };

        var determinant = ExactPositiveDefiniteSolve.Solve(rows, TestContext.Current.CancellationToken);

        Assert.Equal((1.5, 3 + 3 * exponent), determinant.GetNormalizedSum());
        Assert.Equal(7.0 / 12, rows[0][^1].GetSum(determinant));
        Assert.Equal(-8.0 / 12, rows[1][^1].GetSum(determinant));
        Assert.Equal(10.0 / 12, rows[2][^1].GetSum(determinant));

        // A second right-hand side uses the same pivots and determinant.
        rows[0][^1] = Entry(2);
        rows[1][^1] = Entry(3);
        rows[2][^1] = Entry(1);
        var reused = ExactPositiveDefiniteSolve.SolveFactored(rows, TestContext.Current.CancellationToken);
        Assert.Equal(determinant.GetNormalizedSum(), reused.GetNormalizedSum());
        Assert.Equal(0, rows[0][^1].Sign);
        Assert.Equal(1, rows[1][^1].GetSum(reused));
        Assert.Equal(0, rows[2][^1].Sign);

        ExactProductSum Entry(int value) => ExactProductSum.FromFixedPoint(value, -exponent);
    }
}
