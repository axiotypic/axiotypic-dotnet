// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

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
            if (matches[j] == rows && first[j] != 0)
            {
                // The slope stays zero, so the mean is not needed. The sum behind it can overflow.
                _constants.Add(j);
                (_means[j], diagonal[j]) = (0, 0);
                continue;
            }

            _means[j] /= rows;
            diagonal[j] = Math.Max(0, diagonal[j] - rows * _means[j] * _means[j]);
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
        var size = PinnedPrimitives.Norm<double>(centered);
        if (size == 0)
        {
            // Every target is the same, so the features have nothing to explain.
            return new SparseRidgeRegressionModel(mean, targetExponent, slopes, 0, settings.Penalty, 0, 0);
        }

        var solver = new SparseRidgeSolver(features, Math.ScaleB(1, -featureExponent),
            Math.ScaleB(settings.Penalty, -2 * featureExponent));
        var (iterations, bound) = solver.Solve(centered, size, slopes, settings, cancellationToken);
        var intercept = mean + (remainder - PinnedPrimitives.Dot<double>(solver._means, slopes));
        return new SparseRidgeRegressionModel(intercept, targetExponent, slopes, targetExponent - featureExponent,
            settings.Penalty, iterations, bound);
    }

    private (int Iterations, double ErrorBound) Solve(ReadOnlySpan<double> targets, double size, Span<double> slopes,
        SparseRidgeRegressor settings, CancellationToken cancellationToken)
    {
        var unit = Math.Sqrt(_penalty) * size;
        var residual = new double[targets.Length];
        var image = new double[targets.Length];
        var gradient = new double[slopes.Length];
        var direction = new double[slopes.Length];
        var scaled = new double[slopes.Length];
        var iterations = 0;
        var product = 0.0;
        var bound = Evaluate(targets, slopes, residual, gradient) / unit;
        while (!(bound <= settings.Tolerance))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (iterations == settings.MaxIterations || !double.IsFinite(bound))
            {
                throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                    $"The ridge fit did not reach its tolerance of {settings.Tolerance:G3}. The error bound was {bound:G3} at iteration {iterations}. Try a larger penalty, tolerance or iteration limit."));
            }

            iterations++;
            PinnedPrimitives.Multiply(gradient, _inverseDiagonal, scaled);
            var next = PinnedPrimitives.Dot<double>(gradient, scaled);
            PinnedPrimitives.MultiplyAdd(direction, product == 0 ? 0 : next / product, scaled, direction);
            product = next;
            Multiply(direction, image);

            // This step minimizes the loss along the direction. The usual formula has `product` as the numerator,
            // which is equal without rounding. But once rounding error dominates the gradient, that formula can
            // move the slopes far away from the solution.
            var step = PinnedPrimitives.Dot<double>(gradient, direction) / (PinnedPrimitives.SumOfSquares<double>(image)
                + _penalty * PinnedPrimitives.SumOfSquares<double>(direction));
            PinnedPrimitives.MultiplyAdd(direction, step, slopes, slopes);
            PinnedPrimitives.MultiplyAdd(image, -step, residual, residual);
            bound = Gradient(residual, slopes, gradient) / unit;

            // Each update of the residual adds rounding error, so this bound can be far too small, or a little too
            // large. Near the tolerance and at the last iteration, compute the residual from the slopes, and accept
            // a solution only from that. Do so now and then too, because the bound can stall when the slopes are good
            // enough. Starting again from the new residual costs iterations, so do that only if this bound is already
            // within the tolerance.
            if (bound <= 10 * settings.Tolerance || iterations % 100 == 0 || iterations == settings.MaxIterations)
            {
                var actual = Evaluate(targets, slopes, image, scaled) / unit;
                if (actual <= settings.Tolerance || bound <= settings.Tolerance || iterations == settings.MaxIterations)
                {
                    (residual, image) = (image, residual);
                    (gradient, scaled) = (scaled, gradient);
                    (bound, product) = (actual, 0);
                }
            }
        }

        return (iterations, bound);
    }

    // Writes t − Aw and the gradient that it gives. Returns the norm of the gradient.
    private double Evaluate(ReadOnlySpan<double> targets, ReadOnlySpan<double> slopes, Span<double> residual,
        Span<double> gradient)
    {
        Multiply(slopes, residual);
        PinnedPrimitives.Subtract(targets, residual, residual);
        return Gradient(residual, slopes, gradient);
    }

    // Writes Av.
    private void Multiply(ReadOnlySpan<double> vector, Span<double> destination)
    {
        Matrix.MultiplyVector(_features, vector, destination, _scale, 0);
        PinnedPrimitives.Subtract(destination, PinnedPrimitives.Dot(_means, vector), destination);
    }

    // Writes s = Aᵀr − λw and returns its norm.
    private double Gradient(ReadOnlySpan<double> residual, ReadOnlySpan<double> slopes, Span<double> destination)
    {
        Matrix.MultiplyVector(_features, residual, destination, _scale, 0, transpose: true);
        PinnedPrimitives.MultiplyAdd(_means, -PinnedPrimitives.Sum(residual), destination, destination);
        PinnedPrimitives.MultiplyAdd(slopes, -_penalty, destination, destination);

        // Rounding would leave a small gradient for a constant column, and then a slope.
        foreach (var j in _constants)
        {
            destination[j] = 0;
        }

        return Math.Sqrt(PinnedPrimitives.SumOfSquares<double>(destination));
    }
}
