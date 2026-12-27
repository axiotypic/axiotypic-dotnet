// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Optimization;

namespace Axiotypic.Learning;

// Minimizes F(b, w) = Σ log(1 + exp(sᵢ ηᵢ)) + (λ/2) ‖w‖², where ηᵢ = b + xᵢ·w are the log odds of a row, and sᵢ is −1
// for a positive row and 1 for a negative one.
//
// The intercept has no penalty, so moving a column by a constant changes only the intercept. The solver therefore works
// with zᵢⱼ = (xᵢⱼ − cⱼ) kⱼ and slopes vⱼ = wⱼ / kⱼ. The center cⱼ is close to the mean. The factor kⱼ makes the second
// derivative of F with respect to vⱼ equal to 1 at v = 0. Without it, columns on different scales would take L-BFGS far
// more iterations. The penalty on vⱼ is then ρⱼ = λ kⱼ², which is at most 1.
//
// The error bound comes from the gradient g of F with respect to w, at the intercept that is best for these slopes. Let d
// be w minus the exact slopes, and mark the exact fit with a star:
//
// 1. The gradient of the exact fit is zero, so g·d = Σ (pᵢ − pᵢ*) (ηᵢ − ηᵢ*) + λ ‖d‖².
// 2. Each term of the sum is the divergence KL(pᵢ, pᵢ*) + KL(pᵢ*, pᵢ). By Pinsker's inequality, it is at least
//    4 (pᵢ − pᵢ*)².
// 3. So 4 Σ (pᵢ − pᵢ*)² ≤ ‖g‖ ‖d‖ − λ ‖d‖², which is at most ‖g‖² / (4λ) for any d.
//
// The root mean square of the n differences is therefore at most ‖g‖ / (4 √(λn)). In terms of the scaled slopes,
// ‖g‖² / λ = Σ gⱼ² / ρⱼ.
internal sealed class LogisticSolver
{
    // How many pairs of steps and gradients L-BFGS keeps.
    private const int HistorySize = 10;

    private readonly CancellationToken _cancellationToken;
    private readonly int _rows;
    private readonly int _columns;
    private readonly int _positiveRows;

    // 1 for a negative row and −1 for a positive one.
    private readonly double[] _signs;

    // zᵢⱼ, row by row.
    private readonly double[] _design;
    private readonly double[] _centers;
    private readonly double[] _factors;

    // ρⱼ and 1 / √ρⱼ.
    private readonly double[] _penalties;
    private readonly double[] _boundFactors;
    private readonly double _interceptFactor;

    // The point that the loss is measured from, and the log odds of the wrong label that it gives each row.
    private readonly double[] _base;
    private readonly double[] _signedBase;
    private readonly double[] _step;
    private readonly double[] _moves;
    private readonly double[] _residuals;
    private readonly double[] _scratch;

    private LogisticSolver(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets, double penalty,
        CancellationToken cancellationToken)
    {
        _cancellationToken = cancellationToken;
        (_rows, _columns) = (targets.Length, (int)features.Lengths[1]);
        _positiveRows = BinaryTargets.CountPositive(targets);
        _signs = new double[_rows];
        for (var i = 0; i < _rows; i++)
        {
            _signs[i] = 1 - 2 * targets[i];
        }

        // The sum of p (1 − p) over the rows at the start, where every row has the same probability. The product is exact,
        // so exchanging the labels changes nothing.
        var curvature = (double)_positiveRows * (_rows - _positiveRows) / _rows;
        _interceptFactor = 1 / Math.Sqrt(curvature);
        _design = new double[_rows * _columns];
        _centers = new double[_columns];
        _factors = new double[_columns];
        _penalties = new double[_columns];
        _boundFactors = new double[_columns];
        _base = new double[_columns + 1];
        _step = new double[_columns + 1];
        _signedBase = new double[_rows];
        _moves = new double[_rows];
        _residuals = new double[_rows];
        _scratch = new double[_rows];
        Scale(features, Math.Sqrt(penalty), Math.Sqrt(curvature));
    }

    internal static LogisticClassificationModel Fit(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets,
        LogisticClassifier settings, CancellationToken cancellationToken)
    {
        if (features.FlattenedLength > Array.MaxLength)
        {
            throw new ArgumentException("The features exceed the maximum array length.", nameof(features));
        }

        return new LogisticSolver(features, targets, settings.Penalty, cancellationToken).Solve(settings);
    }

    private void Scale(in ReadOnlyTensorSpan<double> features, double penaltyRoot, double curvatureRoot)
    {
        double[]? buffer = null;
        var smallest = new double[_columns];
        var largest = new double[_columns];
        Array.Fill(smallest, double.PositiveInfinity);
        Array.Fill(largest, double.NegativeInfinity);
        for (var i = 0; i < _rows; i++)
        {
            var row = DenseData.ReadRow(features, i, ref buffer);
            TensorPrimitives.Min(smallest, row, smallest);
            TensorPrimitives.Max(largest, row, largest);
        }

        // Multiply each column by a power of two that brings its largest magnitude close to 1. No sum or square can then
        // overflow, and the product is exact unless the value is negligible in its column.
        var units = new double[_columns];
        for (var j = 0; j < _columns; j++)
        {
            var magnitude = Math.Max(Math.Abs(smallest[j]), Math.Abs(largest[j]));
            units[j] = magnitude == 0 ? 1 : Math.ScaleB(1, Math.Clamp(-Math.ILogB(magnitude), -1023, 1023));
        }

        _cancellationToken.ThrowIfCancellationRequested();
        var sums = new double[_columns];
        for (var i = 0; i < _rows; i++)
        {
            TensorPrimitives.MultiplyAdd(DenseData.ReadRow(features, i, ref buffer), units, sums, sums);
        }

        // Any center gives the same fit, so rounding does no harm here.
        var shifts = sums;
        for (var j = 0; j < _columns; j++)
        {
            _centers[j] = sums[j] / _rows / units[j];
            shifts[j] = -_centers[j] * units[j];
        }

        _cancellationToken.ThrowIfCancellationRequested();
        var squares = new double[_columns];
        for (var i = 0; i < _rows; i++)
        {
            var row = _design.AsSpan(i * _columns, _columns);
            TensorPrimitives.MultiplyAdd(DenseData.ReadRow(features, i, ref buffer), units, shifts, row);
            TensorPrimitives.MultiplyAdd(row, row, squares, squares);
        }

        for (var j = 0; j < _columns; j++)
        {
            // With a factor of zero, the slope of a constant column stays zero. So does a slope whose penalty is too large
            // for a double. That takes features below about 1e-154, and the slope could not change a probability.
            var weight = penaltyRoot * units[j];
            _penalties[j] = 1;
            if (smallest[j] < largest[j] && double.IsFinite(weight))
            {
                var spread = curvatureRoot * Math.Sqrt(squares[j] / _rows);
                var size = double.Hypot(spread, weight);
                _factors[j] = 1 / size;
                _penalties[j] = weight / size * (weight / size);
                _boundFactors[j] = size / weight;
            }
        }

        for (var i = 0; i < _rows; i++)
        {
            var row = _design.AsSpan(i * _columns, _columns);
            TensorPrimitives.Multiply(row, _factors, row);
        }

        // From here on, the factors turn a scaled slope into one for the original column.
        TensorPrimitives.Multiply(_factors, units, _factors);
    }

    private LogisticClassificationModel Solve(LogisticClassifier settings)
    {
        // The last element is the intercept divided by its factor.
        var point = new double[_columns + 1];
        point[^1] = LogOdds.FromCounts(_positiveRows, _rows - _positiveRows) / _interceptFactor;

        // L-BFGS stops when no element of the gradient is larger than this. The bound is then within the tolerance.
        var gradientTolerance = 4 * settings.Tolerance * Math.Sqrt(_rows) / TensorPrimitives.Norm<double>(_boundFactors);
        var iterations = 0;
        var bound = SolveIntercept(point);
        while (!(bound <= settings.Tolerance))
        {
            var previous = bound;
            var converged = false;
            if (iterations < settings.MaxIterations)
            {
                var result = Lbfgs.Minimize(Evaluate, point, new LbfgsOptions
                {
                    HistorySize = HistorySize,
                    GradientTolerance = gradientTolerance,
                    MaxIterations = settings.MaxIterations - iterations,
                    MaxEvaluations = int.MaxValue,
                });
                iterations += result.Iterations;
                converged = result.Converged;
                result.Point.Span.CopyTo(point);
                bound = SolveIntercept(point);
            }

            if (bound <= settings.Tolerance)
            {
                break;
            }

            // Moving the intercept to its best value changes the gradient a little, so the bound can still be above the
            // tolerance. Ask for more and start again from here. If rounding stopped the search, that helps only for as
            // long as the bound keeps falling.
            if (!converged && !(bound < previous / 2 && iterations < settings.MaxIterations))
            {
                throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                    $"The logistic fit did not reach its tolerance of {settings.Tolerance:G3}. The error bound was {bound:G3} at iteration {iterations}. Put the features on one scale, or try a larger penalty, tolerance or iteration limit."));
            }

            gradientTolerance /= 4;
        }

        var slopes = new double[_columns];
        TensorPrimitives.Multiply(point.AsSpan(0, _columns), _factors, slopes);
        return new LogisticClassificationModel(point[^1] * _interceptFactor, _centers, slopes, settings.LabelRule,
            settings.Penalty, iterations, bound);
    }

    // How much the loss is above that of the base point, and its gradient there. Once the steps are small, the difference
    // of two losses would only be rounding error, and the line search would fail. This keeps the digits of a small one.
    private double Evaluate(ReadOnlySpan<double> point, Span<double> gradient)
    {
        _cancellationToken.ThrowIfCancellationRequested();
        TensorPrimitives.Subtract(point, _base, _step);
        MultiplyDesign(_step.AsSpan(0, _columns), _moves);
        TensorPrimitives.Add(_moves, _step[^1] * _interceptFactor, _moves);
        TensorPrimitives.MultiplyAdd(_moves, _signs, _signedBase, _scratch);
        TensorPrimitives.Multiply(_moves, _signs, _moves);

        // After a step that is far too long, the change is not a finite number, and the line search tries a shorter one.
        var change = LogisticLoss.Change(_signedBase, _moves);
        for (var j = 0; j < _columns; j++)
        {
            change += _penalties[j] * _step[j] * (_base[j] + _step[j] / 2);
        }

        WriteResiduals(_scratch);
        gradient[^1] = _interceptFactor * TensorPrimitives.Sum<double>(_residuals);
        WriteSlopeGradient(point[..^1], gradient[..^1]);
        return change;
    }

    // The residual of a negative row is its probability. That of a positive row is minus one minus its probability. Both
    // follow from the log odds of the wrong label, which keeps the digits of a small residual.
    private void WriteResiduals(ReadOnlySpan<double> signedLogOdds)
    {
        ExponentialKernels.Sigmoid(signedLogOdds, _residuals);
        TensorPrimitives.Multiply(_residuals, _signs, _residuals);
    }

    // Moves the intercept to its best value for these slopes, and makes the result the base point. Returns the error bound.
    private double SolveIntercept(Span<double> point)
    {
        var slopes = point[..^1];
        MultiplyDesign(slopes, _moves);

        // The probabilities must add up to the number of positive rows. If every row had the smallest or the largest of
        // these log odds, one of these two intercepts would do that, so the solution is between them.
        var shared = LogOdds.FromCounts(_positiveRows, _rows - _positiveRows);
        var lower = shared - TensorPrimitives.Max<double>(_moves);
        var upper = shared - TensorPrimitives.Min<double>(_moves);
        var intercept = Math.Clamp(point[^1] * _interceptFactor, lower, upper);
        while (true)
        {
            TensorPrimitives.Add(_moves, intercept, _signedBase);
            TensorPrimitives.Multiply(_signedBase, _signs, _signedBase);
            WriteResiduals(_signedBase);
            var excess = SpanPrimitives.SumChecked<double>(_residuals, SummationCompensation.KahanBabushkaNeumaier);
            if (excess > 0)
            {
                upper = intercept;
            }
            else
            {
                lower = intercept;
            }

            // The sum of p (1 − p). Halve the bracket where Newton's method would leave it.
            var curvature = TensorPrimitives.SumOfMagnitudes<double>(_residuals)
                - TensorPrimitives.SumOfSquares<double>(_residuals);
            var next = intercept - excess / curvature;
            if (Math.Abs(next - intercept) <= 2e-16 * Math.Max(1, Math.Abs(intercept)))
            {
                break;
            }

            if (!(next > lower && next < upper))
            {
                next = lower / 2 + upper / 2;
                if (!(next > lower && next < upper))
                {
                    break;
                }
            }

            intercept = next;
        }

        point[^1] = intercept / _interceptFactor;
        point.CopyTo(_base);
        WriteSlopeGradient(slopes, _step.AsSpan(0, _columns));
        var sum = 0.0;
        for (var j = 0; j < _columns; j++)
        {
            // If the penalty is zero on the scale of a column, the factor is infinite. A gradient of zero still counts as
            // zero, so the bound is zero wherever L-BFGS cannot go on.
            var term = _step[j] == 0 ? 0 : _step[j] * _boundFactors[j];
            sum += term * term;
        }

        return Math.Sqrt(sum / _rows) / 4;
    }

    private void MultiplyDesign(ReadOnlySpan<double> slopes, Span<double> destination) =>
        Matrix.MultiplyVector(new ReadOnlyTensorSpan<double>(_design, [_rows, _columns]), slopes, destination);

    // Zᵀr + ρv.
    private void WriteSlopeGradient(ReadOnlySpan<double> slopes, Span<double> gradient)
    {
        Matrix.MultiplyVector(new ReadOnlyTensorSpan<double>(_design, [_rows, _columns]), _residuals, gradient, 1, 0,
            transpose: true);
        TensorPrimitives.MultiplyAdd(slopes, _penalties, gradient, gradient);
    }
}
