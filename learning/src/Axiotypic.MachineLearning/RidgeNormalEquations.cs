// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

internal readonly struct RidgeNormalEquations
{
    private const int ResidualBits = 3200;

    // An exact factorization takes about as long as iterative refinement at 20 groups, and three times as long at 40.
    internal const int WideBlock = 32;

    // Allow two factors of double.MaxValue (shifted features, then scoring
    // constants) and four factors of the input width p < 2^16.
    private const int PredictionErrorBits = ResidualBits - 2 * 1024 - 4 * 16;

    private readonly RidgeStatistics _statistics;
    private readonly RidgeColumns _groups;
    private readonly CancellationToken _cancellationToken;

    internal RidgeNormalEquations(RidgeStatistics statistics, CancellationToken cancellationToken)
    {
        _statistics = statistics;
        _groups = statistics.Groups;
        _cancellationToken = cancellationToken;
    }

    // Even an error below half a subnormal can change how a midpoint rounds,
    // including the tie between MaxValue and overflow. Round both ends of
    // the interval, starting on the side that preserves the sign of zero.
    internal static bool TryRoundPrediction(ExactProductSum numerator, ExactProductSum denominator, out double result)
    {
        var error = denominator;
        error.Multiply(numerator.Sign < 0 ? -1 : 1, -PredictionErrorBits);
        numerator.Add(error);
        result = numerator.GetSum(denominator);
        error.Multiply(-2);
        numerator.Add(error);
        return result == numerator.GetSum(denominator);
    }

    // Return true only if the solution satisfies the equations exactly.
    internal bool Solve(ReadOnlySpan<int> block,
        (ExactProductSum Numerator, ExactProductSum Denominator)[] refined, bool requireExact)
    {
        var crosses = _statistics.Crosses;
        var regularization = _statistics.Regularization;
        // With total slope Qⱼ wⱼ, equation i is
        // Σ C(xᵢ,xⱼ) Qⱼ wⱼ + λ W rᵢ² wᵢ = C(xᵢ,y).
        if (block.Length == 1)
        {
            var group = block[0];
            refined[group] = (crosses[group], Diagonal(group, regularization));
            return true;
        }

        var zero = true;
        foreach (var group in block)
        {
            zero &= crosses[group].MagnitudeExponent == int.MinValue;
        }

        if (zero)
        {
            foreach (var group in block)
            {
                refined[group] = (default, ExactProductSum.FromFixedPoint(1, 0));
            }

            return true;
        }

        // Multiply each equation by Qᵢ to obtain a symmetric positive definite
        // system. Store only the upper triangle and the right-hand side.
        var rows = new ExactProductSum[block.Length][];
        for (var i = 0; i < block.Length; i++)
        {
            var group = block[i];
            var norm = _groups.GroupNormSquared(group);
            var row = rows[i] = new ExactProductSum[block.Length - i + 1];
            row[0] = Diagonal(group, regularization);
            row[0].Multiply(norm);
            for (var j = i + 1; j < block.Length; j++)
            {
                var cross = _statistics.Cross(group, block[j]);
                cross.Multiply(norm);
                cross.Multiply(_groups.GroupNormSquared(block[j]));
                row[j - i] = cross;
            }

            row[^1] = crosses[group];
            row[^1].Multiply(norm);
        }

        // The minors in an exact factorization grow with the block size.
        // For wider blocks try a scaled solve with an exact residual bound.
        if (!requireExact && block.Length >= WideBlock &&
            TryRefineWideBlock(block, rows, regularization, refined, out var exact))
        {
            return exact;
        }

        var determinant = ExactPositiveDefiniteSolve.Solve(rows, _cancellationToken);
        for (var i = 0; i < block.Length; i++)
        {
            refined[block[i]] = (rows[i][^1], determinant);
        }

        return true;
    }

    private ExactProductSum Diagonal(int group, ExactProductSum regularization)
    {
        var diagonal = _statistics.Cross(group, group);
        diagonal.Multiply(_groups.GroupNormSquared(group));
        regularization.Multiply(_groups.RepresentativeSquared(group));
        diagonal.Add(regularization);
        return diagonal;
    }

    private bool TryRefineWideBlock(ReadOnlySpan<int> block, ExactProductSum[][] rows, ExactProductSum regularization,
        (ExactProductSum Numerator, ExactProductSum Denominator)[] refined, out bool exact)
    {
        exact = false;
        var n = block.Length;
        var scales = new int[n];
        var residual = new ExactProductSum[n];
        var limit = int.MaxValue;
        for (var i = 0; i < n; i++)
        {
            scales[i] = rows[i][0].MagnitudeExponent >> 1;
            residual[i] = rows[i][^1];

            // A ≥ λW diag(Qᵢ rᵢ²). Since rᵢ² ≤ Qᵢ ≤ p rᵢ² for p input columns,
            // each total slope error is ≤ p maxᵢ |residualᵢ| / (λW rᵢ²).
            var reference = _groups.RepresentativeSquared(block[i]);
            limit = Math.Min(limit,
                regularization.MagnitudeExponent + reference.MagnitudeExponent - scales[i] - ResidualBits);
        }

        var matrix = new double[n * n];
        for (var i = 0; i < n; i++)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            for (var j = i; j < n; j++)
            {
                var entry = rows[i][j - i];
                entry.Multiply(1, -scales[i] - scales[j]);
                matrix[i * n + j] = matrix[j * n + i] = entry.GetSum();
            }
        }

        // The rounded system only supplies corrections. If rounding loses a
        // pivot or the corrections stall, the original exact rows are intact.
        if (!CholeskyFactorization.TryCreate<double>(new(matrix, [n, n]), out var factor))
        {
            return false;
        }

        try
        {
            var solution = new ExactProductSum[n];
            var step = new double[n];
            var previous = int.MaxValue;
            while (true)
            {
                _cancellationToken.ThrowIfCancellationRequested();
                var power = int.MinValue;
                for (var i = 0; i < n; i++)
                {
                    var exponent = residual[i].MagnitudeExponent;
                    if (exponent != int.MinValue)
                    {
                        power = Math.Max(power, exponent - scales[i]);
                    }
                }

                if (power < limit)
                {
                    exact = power == int.MinValue;
                    var one = ExactProductSum.FromFixedPoint(1, 0);
                    if (!exact && !CanRoundSlopes(block, solution, one))
                    {
                        // The model exposes the slopes immediately. A later
                        // prediction retry cannot fix an already rounded tie.
                        return false;
                    }

                    for (var i = 0; i < n; i++)
                    {
                        refined[block[i]] = (solution[i], one);
                    }

                    return true;
                }

                if (power >= previous)
                {
                    return false;
                }

                previous = power;
                for (var i = 0; i < n; i++)
                {
                    var value = residual[i];
                    value.Multiply(1, -scales[i] - power);
                    step[i] = value.GetSum();
                }

                factor.Solve(step, step);
                for (var i = 0; i < n; i++)
                {
                    _cancellationToken.ThrowIfCancellationRequested();
                    solution[i].AddProduct(step[i], 1, power - scales[i]);
                    for (var j = 0; j < n; j++)
                    {
                        var term = j < i ? rows[j][i - j] : rows[i][j - i];
                        term.Multiply(-step[j], power - scales[j]);
                        residual[i].Add(term);
                    }
                }
            }
        }
        catch (OverflowException)
        {
            return false;
        }
    }

    private bool CanRoundSlopes(ReadOnlySpan<int> block, ReadOnlySpan<ExactProductSum> solution, ExactProductSum one)
    {
        // Proportional columns share an equation but have different rounding boundaries.
        for (var j = 0; j < _groups.FeatureCount; j++)
        {
            var index = block.IndexOf(_groups.Group(j));
            if (index >= 0)
            {
                var numerator = solution[index];
                _groups.ExpandSlope(j, ref numerator);
                if (!TryRoundPrediction(numerator, one, out _))
                {
                    return false;
                }
            }
        }

        return true;
    }
}
