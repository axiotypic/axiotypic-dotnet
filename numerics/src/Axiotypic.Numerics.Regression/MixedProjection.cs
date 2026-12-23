// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Numerics.Regression;

internal sealed partial class MixedDesign
{
    // Use the distinct entries of the covariance itself as linear parameters.
    // Each derivative H repeats the same symmetric pattern for all observed levels.
    internal (int Row, int Column)[][] CovarianceComponents()
    {
        var components = new (int Row, int Column)[ParameterCount][];
        var start = 0;
        var t = 0;
        for (var block = 0; block < _activeLevels.Count; block++)
        {
            var width = _spec.Varying[block].Design.ColumnCount;
            var groups = _activeLevels[block].Length;
            while (t < ParameterCount && _entries[t].Block == _spec.Varying[block])
            {
                var entry = _entries[t];
                var diagonal = entry.Row == entry.Column;
                var pattern = new (int, int)[diagonal ? groups : 2 * groups];
                for (var g = 0; g < groups; g++)
                {
                    var offset = start + g * width;
                    pattern[g] = (offset + entry.Row, offset + entry.Column);
                    if (!diagonal)
                    {
                        pattern[groups + g] = (offset + entry.Column, offset + entry.Row);
                    }
                }

                components[t++] = pattern;
            }

            start += groups * width;
        }

        return components;
    }

    // Freeze the fitted factor L and use Z L as the group design. Varying
    // L S L' about S = I spans the same linear covariance components for
    // an interior fit, including diagonal blocks. This avoids near-collinear
    // directions for unstructured slopes with a large predictor offset.
    //
    // With K = I + L'Z'Z L and H the group coordinates of the orthonormal projected
    // population columns, the projected group cross-product is I - K^-1 - H H'. The
    // transposed GLS coefficients for these columns are H F' for the root F of the
    // population covariance.
    internal (double[] A, double[] B) ProjectGroups(double sigma)
    {
        var factor = Factor();
        var p = _spec.Design.ColumnCount;
        var population = new PopulationColumns(_spec.Design, Dimension);
        population.Project(this, factor);
        var root = population.InverseRoot();
        var a = new double[checked(Dimension * Dimension)];
        var b = new double[checked(Dimension * p)];
        var column = new double[Dimension];
        for (var j = 0; j < Dimension; j++)
        {
            Array.Clear(column);
            column[j] = 1;
            factor.Solve(column, column);
            for (var k = 0; k < p; k++)
            {
                var projected = population.Projected(k);
                TensorPrimitives.MultiplyAdd(projected[..Dimension], projected[j], column, column);
                for (var i = 0; i <= k; i++)
                {
                    b[j * p + i] += sigma * projected[j] * root[i * p + k];
                }
            }

            for (var k = 0; k <= j; k++)
            {
                var value = j == k ? 1 - column[k] : -column[k];
                a[j * Dimension + k] = a[k * Dimension + j] = value;
            }
        }

        return (a, b);
    }
}
