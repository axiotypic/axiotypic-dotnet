// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning.GaussianProcesses;

/// <summary>Small dense calculations for references. They share no code with the library.</summary>
internal static class DenseSystem
{
    public static Tensor<double> Rows(int columns, params double[] values) =>
        Tensor.Create(values, [values.Length / columns, columns]);

    public static double Dot(double[] left, double[] right) => left.Zip(right, (a, b) => a * b).Sum();

    public static double[][] Matrix(int rows, int columns, Func<int, int, double> value) =>
        [.. Enumerable.Range(0, rows).Select(i => Enumerable.Range(0, columns).Select(j => value(i, j)).ToArray())];

    public static double[] Solve(double[][] matrix, double[] right) => Eliminate(matrix, right).Solution;

    /// <summary>Solves by Gaussian elimination with row exchanges. The determinant is the product of the pivots.</summary>
    public static (double[] Solution, double LogDeterminant) Eliminate(double[][] matrix, double[] right)
    {
        var a = matrix.Select((row, i) => (double[])[.. row, right[i]]).ToArray();
        var n = right.Length;
        var logDeterminant = 0.0;
        for (var k = 0; k < n; k++)
        {
            var pivot = Enumerable.Range(k, n - k).MaxBy(i => Math.Abs(a[i][k]));
            (a[k], a[pivot]) = (a[pivot], a[k]);
            logDeterminant += Math.Log(Math.Abs(a[k][k]));
            for (var i = k + 1; i < n; i++)
            {
                var factor = a[i][k] / a[k][k];
                for (var j = k; j <= n; j++)
                {
                    a[i][j] -= factor * a[k][j];
                }
            }
        }

        var solution = new double[n];
        for (var i = n - 1; i >= 0; i--)
        {
            solution[i] = (a[i][n] - Enumerable.Range(i + 1, n - i - 1).Sum(j => a[i][j] * solution[j])) / a[i][i];
        }

        return (solution, logDeterminant);
    }
}
