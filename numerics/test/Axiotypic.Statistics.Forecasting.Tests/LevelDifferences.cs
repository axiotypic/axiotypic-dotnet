// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Statistics.Forecasting;

// Independent batch calculation. The difference of successive readings contains
// all intervening changes and the difference of two measurement errors.
internal sealed record LevelDifferences(double Squares, double LogDeterminant, double ChangeScore,
    double NoiseScore, double Level, double Variance)
{
    internal static LevelDifferences Solve(double[] history, double q, double r)
    {
        var rows = Enumerable.Range(0, history.Length).Where(i => !double.IsNaN(history[i])).ToArray();
        var n = rows.Length - 1;
        var covariance = new NumericMatrix<double>(n, n);
        var differences = new double[n];
        for (var i = 0; i < n; i++)
        {
            differences[i] = history[rows[i + 1]] - history[rows[i]];
            covariance[i, i] = (rows[i + 1] - rows[i]) * q + 2 * r;
            if (i > 0)
            {
                covariance[i - 1, i] = covariance[i, i - 1] = -r;
            }
        }

        var factor = CholeskyFactorization.Create<double>(covariance.AsTensorSpan());
        var solved = factor.Solve(differences);
        var squares = 0.0;
        var change = 0.0;
        var noise = 0.0;
        var lastDiagonal = 0.0;
        for (var i = 0; i < n; i++)
        {
            // For each parameter contract (u u' - V^-1)/2 with its covariance
            // derivative, where V u = differences. Only two diagonals contribute.
            var unit = new double[n];
            unit[i] = 1;
            var column = factor.Solve(unit);
            lastDiagonal = column[i];
            var diagonal = solved[i] * solved[i] - column[i];
            change += 0.5 * diagonal * (rows[i + 1] - rows[i]);
            noise += diagonal;
            if (i > 0)
            {
                noise -= solved[i] * solved[i - 1] - column[i - 1];
            }

            squares += solved[i] * differences[i];
        }

        var level = history[rows[^1]] - r * solved[n - 1];
        var variance = r - r * r * lastDiagonal + (history.Length - 1 - rows[^1]) * q;
        return new LevelDifferences(squares, factor.LogDeterminant(), change, noise, level, variance);
    }
}
