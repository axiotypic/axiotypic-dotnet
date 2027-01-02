// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.MachineLearning.Explainability;

namespace Axiotypic.MachineLearning.Trees;

// Lists every subset of the features, as the definition of a Shapley value does. The scores come from the public prediction
// call, so this shares no code with TreeShap.
internal static class SubsetValues
{
    internal static void Check(Func<Tensor<double>, double[]> score, Tensor<double> reference, Tensor<double> rows,
        ShapResult actual, double tolerance)
    {
        var (count, queries, width) = ((int)reference.Lengths[0], (int)rows.Lengths[0], (int)rows.Lengths[1]);
        Assert.Equal(ShapMethod.Tree, actual.Method);
        Assert.Equal(count, actual.ReferenceCount);
        Assert.Equal(width, actual.InputCount);
        Assert.Equal(score(rows), actual.Predictions.ToArray());
        for (var row = 0; row < queries; row++)
        {
            // Bit i of a subset says that input i comes from the query.
            var means = new double[1 << width];
            for (var subset = 0; subset < means.Length; subset++)
            {
                var mixed = new double[count * width];
                for (var i = 0; i < mixed.Length; i++)
                {
                    mixed[i] = (subset >> (i % width) & 1) != 0 ? rows[row, i % width] : reference[i / width, i % width];
                }

                means[subset] = score(Tensor.Create(mixed, [count, width])).Average();
            }

            Assert.Equal(means[0], actual.BaseValue, tolerance);
            var sum = actual.BaseValue;
            for (var i = 0; i < width; i++)
            {
                double expected = 0;
                for (var subset = 0; subset < means.Length; subset++)
                {
                    if ((subset >> i & 1) == 0)
                    {
                        expected += Weight(BitOperations.PopCount((uint)subset), width) * (means[subset | 1 << i] - means[subset]);
                    }
                }

                Assert.Equal(expected, actual.Values[row, i], tolerance);
                sum += actual.Values[row, i];
            }

            Assert.Equal(actual.Predictions[row], sum, tolerance);
        }
    }

    // The share of all orders in which exactly the given inputs come before another one.
    private static double Weight(int before, int width)
    {
        double choices = 1;
        for (var i = 1; i <= before; i++)
        {
            choices = choices * (width - i) / i;
        }

        return 1 / (width * choices);
    }
}
