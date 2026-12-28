// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Numerics;

public sealed class RidgeConditionTests
{
    [Theory]
    [InlineData(-0.75, true)]
    [InlineData(0.75, false)]
    public void RefinementDependsOnGrowthDuringSubstitution(double multiplier, bool refine)
    {
        // The diagonals span only 20 bits in both designs. Above the diagonal
        // the negative entries amplify errors, while the positive ones cancel.
        const int count = 21;
        var data = new double[count * count];
        var roots = new double[count];
        for (var i = 0; i < count; i++)
        {
            var row = data.AsSpan(i * count, count);
            row[i] = Math.ScaleB(1.5, -i);
            row[(i + 1)..].Fill(multiplier * row[i]);
            roots[i] = Math.ScaleB(1, -40);
        }

        var design = new ReadOnlyTensorSpan<double>(data, [count, count]);
        var solver = LeastSquares.CreateRidge(design, includeIntercept: false, roots);
        Assert.Equal(refine, solver.NeedsRidgeRefinement());
    }
}
