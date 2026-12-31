// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Benchmarking.Suite;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Numerics.SciPyComparison;

/// <summary>Fits a line in several predictors by least squares, with 20 rows for each column.</summary>
internal sealed class LeastSquaresCase : Case
{
    internal override string Name => "least-squares";

    internal override string Unit => "columns";

    internal override int[] Sizes => [5, 100];

    internal override double Tolerance => 1e-10;

    internal override Dictionary<string, double[]> Inputs(int size)
    {
        var rng = new Pcg64Dxsm(1793);
        var design = new double[20 * size * size];
        var response = new double[20 * size];
        for (var row = 0; row < response.Length; row++)
        {
            response[row] = rng.NextDouble();
            for (var column = 0; column < size; column++)
            {
                var value = column == 0 ? 1 : (2 * rng.NextDouble()) - 1;
                design[(row * size) + column] = value;
                response[row] += value / (1 + column);
            }
        }

        return new() { ["design"] = design, ["response"] = response };
    }

    internal override Calculation Prepare(int size, Dictionary<string, double[]> inputs, int threads)
    {
        var (design, response) = (inputs["design"], inputs["response"]);
        return Calculation.Of(
            () => LeastSquares.Solve(new ReadOnlyTensorSpan<double>(design, [response.Length, size]), response),
            fit => fit.Coefficients.ToArray());
    }
}
