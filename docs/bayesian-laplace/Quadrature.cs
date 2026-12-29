// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.LinearAlgebra;

namespace LogisticComparison;

internal sealed partial class Logistic
{
    // Independent check of mean predictions near the warning threshold. Only feasible
    // for the small regressions, since the number of grid points grows as order^6.
    internal static void CheckScreen()
    {
        Console.WriteLine(string.Join(',', "case", "data_seed", "shift_gap", "gap_order5", "gap_order7",
            "max_prediction_change"));
        string[] cases = ["control", "balanced", "moderate", "correlated"];
        int[] seeds = [3, 11, .. Enumerable.Range(15, 10)];
        var options = new ParallelOptions { MaxDegreeOfParallelism = 4 };
        foreach (var seed in seeds)
        {
            var lines = new string[cases.Length];
            Parallel.For(0, cases.Length, options, i =>
            {
                var model = new Logistic(TestRows, 6, cases[i], seed);
                var (fit, factor) = model.FitGaussian(verify: false);
                var mode = fit.Point.ToArray();
                var shift = model.ShiftGap(mode, factor, 0.1);
                var gaussian = model.Integrated(verify: false).Means;
                var coarse = model.IntegrateTarget(mode, factor, 5);
                var fine = model.IntegrateTarget(mode, factor, 7);
                var change = coarse.Zip(fine, (a, b) => Math.Abs(a - b)).Max();
                var gap = gaussian.Zip(fine, (a, b) => Math.Abs(a - b)).Average();
                var first = gaussian.Zip(coarse, (a, b) => Math.Abs(a - b)).Average();
                if (!double.IsFinite(change + gap + first + shift))
                {
                    throw new InvalidOperationException("Nonfinite quadrature result.");
                }

                lines[i] = $"{cases[i]},{seed},{shift:G9},{first:G9},{gap:G9},{change:G9}";
            });

            foreach (var line in lines)
            {
                Console.WriteLine(line);
            }
        }
    }

    private double[] IntegrateTarget(double[] mode, CholeskyFactorization factor, int order)
    {
        // Gauss-Hermite rule for a standard normal from its Jacobi matrix.
        var matrix = new double[order * order];
        for (var i = 1; i < order; i++)
        {
            matrix[i * order + i - 1] = matrix[(i - 1) * order + i] = Math.Sqrt(i);
        }

        var eigen = SymmetricEigenDecomposition.Create(new ReadOnlyTensorSpan<double>(matrix, [order, order]));
        var vectors = eigen.GetEigenvectors();
        var nodes = eigen.Eigenvalues;
        var weights = new double[order];
        var second = 0.0;
        for (var i = 0; i < order; i++)
        {
            weights[i] = vectors[0, i] * vectors[0, i];
            second += weights[i] * nodes[i] * nodes[i];
        }

        if (Math.Abs(weights.Sum() - 1) > 1e-12 || Math.Abs(Dot(weights, nodes)) > 1e-12
            || Math.Abs(second - 1) > 1e-12)
        {
            throw new InvalidOperationException("Incorrect standard normal quadrature.");
        }

        var rows = new double[TestRows];
        var point = new double[_columns];
        var gradient = new double[_columns];
        var workspace = new double[_target.WorkspaceLength];
        var peak = _target.Evaluate(mode, gradient, workspace);
        var mass = 0.0;
        var count = checked((int)Math.Pow(order, _columns));
        for (var index = 0; index < count; index++)
        {
            var digits = index;
            var weight = 1.0;
            for (var j = 0; j < _columns; j++)
            {
                var k = digits % order;
                digits /= order;
                weight *= weights[k];
                point[j] = nodes[k];
            }

            var radius = Dot(point, point);
            factor.SolveLower(point, point, transpose: true);
            for (var j = 0; j < _columns; j++)
            {
                point[j] += mode[j];
            }

            // Replace the Gaussian density with the full target at each grid point.
            weight *= Math.Exp(_target.Evaluate(point, gradient, workspace) - peak + 0.5 * radius);
            mass += weight;
            for (var row = 0; row < rows.Length; row++)
            {
                rows[row] += weight * Rate(point, row);
            }
        }

        for (var row = 0; row < rows.Length; row++)
        {
            rows[row] /= mass;
        }

        return rows;
    }
}
