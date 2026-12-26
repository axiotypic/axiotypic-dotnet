// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Learning;

// Conjugate gradients for ridge regression, in the form for least squares of Hestenes and Stiefel
// (https://doi.org/10.6028/jres.049.044).
//
// The best intercept is ȳ − x̄ᵀw. With the centered features A = X − 1x̄ᵀ and targets t = y − ȳ, the slopes solve
// (AᵀA + λI)w = Aᵀt. A has few zeros, so nothing here forms it. A product with A is a product with X less a multiple of
// the means.
//
// Let s = Aᵀ(t − Aw) − λw, which is zero at the solution w*. Then w* − w = (AᵀA + λI)⁻¹s, and the loss at w exceeds the
// smallest loss by sᵀ(AᵀA + λI)⁻¹s ≤ ‖s‖²/λ. That excess is ‖A(w − w*)‖² + λ‖w − w*‖², so ‖A(w − w*)‖ ≤ ‖s‖/√λ. The
// predictions for the training rows differ by A(w − w*). Dividing by ‖t‖ gives the error bound.
internal sealed class SparseRidgeSolver
{
    private readonly SparseMatrix<double> _features;
    private readonly double _scale;
    private readonly double _penalty;
    private readonly double[] _means;
    private readonly double[] _inverseDiagonal;
    private readonly List<int> _constants = [];

    // Works with the features times a scale. The penalty is on the same scale.
    private SparseRidgeSolver(SparseMatrix<double> features, double scale, double penalty)
    {
        _features = features;
        _scale = scale;
        _penalty = penalty;
        var (rows, width) = (features.RowCount, features.ColumnCount);
        var first = new double[width];
        for (var k = 0; k < features.RowColumns(0).Length; k++)
        {
            first[features.RowColumns(0)[k]] = features.Values[k];
        }

        var matches = new int[width];
        var diagonal = new double[width];
        _means = new double[width];
        for (var k = 0; k < features.StoredCount; k++)
        {
            var (j, x) = (features.ColumnIndices[k], features.Values[k]);
            matches[j] += x == first[j] ? 1 : 0;
            _means[j] += x * scale;
            diagonal[j] += x * scale * (x * scale);
        }

        for (var j = 0; j < width; j++)
        {
            _means[j] /= rows;
            diagonal[j] = Math.Max(0, diagonal[j] - rows * _means[j] * _means[j]);
            if (matches[j] == rows && first[j] != 0)
            {
                _constants.Add(j);
            }
        }

        // Dividing by the diagonal of AᵀA + λI makes the number of iterations depend much less on the scales of the
        // columns. But n rows cannot determine more than n slopes. With more columns, different divisors for all of
        // them would separate the directions that only the penalty determines, and each would take iterations of its
        // own. So only the n largest columns get their own divisor, and the others share the next one.
        var shared = 0.0;
        if (width > rows)
        {
            var sorted = (double[])diagonal.Clone();
            Array.Sort(sorted);
            shared = sorted[width - rows - 1];
        }

        _inverseDiagonal = diagonal;
        for (var j = 0; j < width; j++)
        {
            _inverseDiagonal[j] = 1 / (Math.Max(diagonal[j], shared) + penalty);
        }
    }

    internal static SparseRidgeRegressionModel Fit(SparseMatrix<double> features, ReadOnlySpan<double> targets,
        SparseRidgeRegressor settings, CancellationToken cancellationToken)
    {
        // Scale the features by a power of two that puts the penalty between 1 and 4, and the targets by one that puts
        // the largest between 1 and 2. Neither rounds a normal number, and squares then overflow or underflow only if
        // the penalty is negligible.
        var featureExponent = Math.ILogB(settings.Penalty) >> 1;
        var largest = Math.Abs(TensorPrimitives.MaxMagnitude(targets));
        var targetExponent = largest == 0 ? 0 : Math.ILogB(largest);
        var solver = new SparseRidgeSolver(features, Math.ScaleB(1, -featureExponent),
            Math.ScaleB(settings.Penalty, -2 * featureExponent));

        var centered = new double[targets.Length];
        for (var i = 0; i < centered.Length; i++)
        {
            centered[i] = Math.ScaleB(targets[i], -targetExponent);
        }

        var (mean, remainder) = TrainingMean.Compute(centered);
        for (var i = 0; i < centered.Length; i++)
        {
            centered[i] = centered[i] - mean - remainder;
        }

        var slopes = new double[features.ColumnCount];
        var (iterations, bound) = solver.Solve(centered, slopes, settings, cancellationToken);
        var intercept = mean + (remainder - TensorPrimitives.Dot<double>(solver._means, slopes));
        intercept = Math.ScaleB(intercept, targetExponent);
        for (var j = 0; j < slopes.Length; j++)
        {
            slopes[j] = Math.ScaleB(slopes[j], targetExponent - featureExponent);
        }

        return double.IsFinite(intercept) && TensorPrimitives.IsFiniteAll<double>(slopes)
            ? new SparseRidgeRegressionModel(intercept, slopes, settings.Penalty, iterations, bound)
            : throw new OverflowException("A ridge coefficient is outside the finite double range.");
    }

    private (int Iterations, double ErrorBound) Solve(ReadOnlySpan<double> targets, Span<double> slopes,
        SparseRidgeRegressor settings, CancellationToken cancellationToken)
    {
        var unit = Math.Sqrt(_penalty * TensorPrimitives.SumOfSquares(targets));
        if (unit == 0)
        {
            return (0, 0);
        }

        var residual = new double[targets.Length];
        var image = new double[targets.Length];
        var gradient = new double[slopes.Length];
        var direction = new double[slopes.Length];
        var scaled = new double[slopes.Length];
        var iterations = 0;
        while (true)
        {
            // Each update of the residual below adds rounding error, so the bound can come out far too small. Accept a
            // solution only after computing the residual from the slopes. If the bound is then above the tolerance,
            // start again from the same slopes.
            Multiply(slopes, residual);
            TensorPrimitives.Subtract(targets, residual, residual);
            var bound = Gradient(residual, slopes, gradient) / unit;
            if (bound <= settings.Tolerance)
            {
                return (iterations, bound);
            }

            TensorPrimitives.Multiply(gradient, _inverseDiagonal, direction);
            var product = TensorPrimitives.Dot<double>(gradient, direction);
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (iterations == settings.MaxIterations || !double.IsFinite(bound))
                {
                    throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                        $"The ridge fit did not reach its tolerance of {settings.Tolerance:G3}. The error bound was {bound:G3} at iteration {iterations}. Try a larger penalty, tolerance or iteration limit."));
                }

                iterations++;
                Multiply(direction, image);

                // This step minimizes the loss along the direction. The usual formula has `product` as the numerator,
                // which is equal without rounding. But once rounding error dominates the gradient, that formula can
                // move the slopes far away from the solution.
                var step = TensorPrimitives.Dot<double>(gradient, direction) / (TensorPrimitives.SumOfSquares<double>(image)
                    + _penalty * TensorPrimitives.SumOfSquares<double>(direction));
                TensorPrimitives.MultiplyAdd(direction, step, slopes, slopes);
                TensorPrimitives.MultiplyAdd(image, -step, residual, residual);
                bound = Gradient(residual, slopes, gradient) / unit;
                if (bound <= settings.Tolerance)
                {
                    break;
                }

                TensorPrimitives.Multiply(gradient, _inverseDiagonal, scaled);
                var next = TensorPrimitives.Dot<double>(gradient, scaled);
                TensorPrimitives.MultiplyAdd(direction, next / product, scaled, direction);
                product = next;
            }
        }
    }

    // Writes Av.
    private void Multiply(ReadOnlySpan<double> vector, Span<double> destination)
    {
        Matrix.MultiplyVector(_features, vector, destination, _scale, 0);
        TensorPrimitives.Subtract(destination, TensorPrimitives.Dot(_means, vector), destination);
    }

    // Writes s = Aᵀr − λw and returns its norm.
    private double Gradient(ReadOnlySpan<double> residual, ReadOnlySpan<double> slopes, Span<double> destination)
    {
        Matrix.MultiplyVector(_features, residual, destination, _scale, 0, transpose: true);
        TensorPrimitives.MultiplyAdd(_means, -TensorPrimitives.Sum(residual), destination, destination);
        TensorPrimitives.MultiplyAdd(slopes, -_penalty, destination, destination);

        // Rounding would leave a small gradient for a constant column, and then a slope.
        foreach (var j in _constants)
        {
            destination[j] = 0;
        }

        return Math.Sqrt(TensorPrimitives.SumOfSquares<double>(destination));
    }
}
