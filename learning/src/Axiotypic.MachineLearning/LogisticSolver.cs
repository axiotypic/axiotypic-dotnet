// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.Optimization;
using Axiotypic.Statistics;

namespace Axiotypic.MachineLearning;

// Minimizes F(b, w) = Σ aᵢ log(1 + exp(sᵢ ηᵢ)) + (λ/2) ‖w‖², where aᵢ is the weight of a row, ηᵢ = b + xᵢ·w its
// log odds, and sᵢ is −1 for a positive row and 1 for a negative one.
//
// The intercept has no penalty, so moving a column by a constant changes only the intercept. The solver therefore works
// with zᵢⱼ = (xᵢⱼ − cⱼ) kⱼ and slopes vⱼ = wⱼ / kⱼ. The center cⱼ is close to the mean. The factor kⱼ makes the second
// derivative of F with respect to vⱼ equal to 1 at v = 0, or less than 1 where many columns share a factor. Without it,
// columns on different scales would take L-BFGS far more iterations. The penalty on vⱼ is then ρⱼ = λ kⱼ², which is at
// most 1. LogisticDesign keeps the zᵢⱼ, and it forms no dense matrix from sparse features.
//
// The error bound comes from the gradient g of F with respect to w, at the intercept that is best for these slopes. Let d
// be w minus the exact slopes, and mark the exact fit with a star:
//
// 1. The gradient of the exact fit is zero, so g·d = Σ aᵢ (pᵢ − pᵢ*) (ηᵢ − ηᵢ*) + λ ‖d‖².
// 2. Each term is aᵢ times the divergence KL(pᵢ, pᵢ*) + KL(pᵢ*, pᵢ). By Pinsker's inequality, it is at least
//    4 aᵢ (pᵢ − pᵢ*)².
// 3. So 4 Σ aᵢ (pᵢ − pᵢ*)² ≤ ‖g‖ ‖d‖ − λ ‖d‖², which is at most ‖g‖² / (4λ) for any d.
//
// The weighted root mean square is therefore at most ‖g‖ / (4 √(λ Σ aᵢ)). In terms of the scaled slopes,
// ‖g‖² / λ = Σ gⱼ² / ρⱼ.
internal sealed class LogisticSolver
{
    // How many pairs of steps and gradients L-BFGS keeps.
    private const int HistorySize = 10;

    private readonly CancellationToken _cancellationToken;
    private readonly LogisticDesign _design;
    private readonly int _rows;
    private readonly int _columns;
    private readonly BinaryWeights _weights;

    // 1 for a negative row and −1 for a positive one.
    private readonly double[] _signs;
    private readonly double _interceptFactor;

    // The point that the loss is measured from, and the log odds of the wrong label that it gives each row.
    private readonly double[] _base;
    private readonly double[] _signedBase;
    private readonly double[] _step;
    private readonly double[] _moves;
    private readonly double[] _residuals;
    private readonly double[] _scratch;

    private LogisticSolver(LogisticDesign design, ReadOnlySpan<double> targets, BinaryWeights weights,
        CancellationToken cancellationToken)
    {
        _cancellationToken = cancellationToken;
        _design = design;
        (_rows, _columns) = (design.Rows, design.Columns);
        _weights = weights;
        _signs = new double[_rows];
        for (var i = 0; i < _rows; i++)
        {
            _signs[i] = 1 - 2 * targets[i];
        }

        _interceptFactor = 1 / weights.CurvatureRoot;
        _base = new double[_columns + 1];
        _step = new double[_columns + 1];
        _signedBase = new double[_rows];
        _moves = new double[_rows];
        _residuals = new double[_rows];
        _scratch = new double[_rows];
    }

    // The targets are 1 for each positive row and 0 for each negative one.
    internal static LogisticClassificationModel Fit(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets,
        ReadOnlySpan<double> weights, LogisticClassifier settings, CancellationToken cancellationToken)
    {
        var counts = new BinaryWeights(targets, weights);
        var penaltyRoot = Math.ScaleB(Math.Sqrt(settings.Penalty), -counts.Exponent / 2);
        var design = new DenseLogisticDesign(features, penaltyRoot, counts.CurvatureRoot, cancellationToken, counts.Values);
        return new LogisticSolver(design, targets, counts, cancellationToken).Solve(settings);
    }

    internal static LogisticClassificationModel Fit(SparseMatrix<double> features, ReadOnlySpan<double> targets,
        LogisticClassifier settings, CancellationToken cancellationToken)
    {
        var counts = new BinaryWeights(targets, []);
        var design = new SparseLogisticDesign(features, Math.Sqrt(settings.Penalty), counts.CurvatureRoot, cancellationToken);
        return new LogisticSolver(design, targets, counts, cancellationToken).Solve(settings);
    }

    private LogisticClassificationModel Solve(LogisticClassifier settings)
    {
        // The last element is the intercept divided by its factor.
        var point = new double[_columns + 1];
        point[^1] = _weights.InitialLogOdds / _interceptFactor;

        var gradientTolerance = GradientTolerance(settings.Tolerance);
        var iterations = 0;
        var bound = SolveIntercept(point);
        while (!(bound <= settings.Tolerance))
        {
            if (!double.IsFinite(gradientTolerance))
            {
                // Weights that differ by hundreds of orders of magnitude can leave a column with no scale.
                throw new InvalidOperationException(
                    "The logistic fit cannot scale a feature. Put the features and the weights on closer scales, or try a larger " +
                    "penalty.");
            }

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
                // A factor that many columns share can be far too small for some of them. Go on from here without sharing.
                if (iterations < settings.MaxIterations && _design.SeparateFactors(point.AsSpan(0, _columns)))
                {
                    gradientTolerance = GradientTolerance(settings.Tolerance);
                    bound = SolveIntercept(point);
                    continue;
                }

                throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                    $"The logistic fit did not reach its tolerance of {settings.Tolerance:G3}. The error bound was {bound:G3} at iteration {iterations}. Put the features on one scale, or try a larger penalty, tolerance or iteration limit."));
            }

            gradientTolerance /= 4;
        }

        var slopes = new double[_columns];
        for (var j = 0; j < _columns; j++)
        {
            // The factor of a column can overflow if the penalty and the values are tiny. A slope of zero stays zero.
            slopes[j] = point[j] == 0 ? 0 : point[j] * _design.Factors[j];
        }

        if (!TensorPrimitives.IsFiniteAll<double>(slopes))
        {
            throw new InvalidOperationException(
                "A slope of the logistic fit is too large for a double. Put the features on one scale, or try a larger " +
                "penalty.");
        }

        return new LogisticClassificationModel(point[^1] * _interceptFactor, _design.Centers, slopes, settings.LabelRule,
            settings.Penalty, iterations, bound);
    }

    // L-BFGS stops when no element of the gradient is larger than this. The bound is then within the tolerance.
    private double GradientTolerance(double tolerance) =>
        4 * tolerance * Math.Sqrt(_weights.Total) / PinnedPrimitives.Norm<double>(_design.BoundFactors);

    // How much the loss is above that of the base point, and its gradient there. Once the steps are small, the difference
    // of two losses would only be rounding error, and the line search would fail. This keeps the digits of a small one.
    private double Evaluate(ReadOnlySpan<double> point, Span<double> gradient)
    {
        _cancellationToken.ThrowIfCancellationRequested();
        PinnedPrimitives.Subtract(point, _base, _step);
        _design.Multiply(_step.AsSpan(0, _columns), _moves);
        PinnedPrimitives.Add(_moves, _step[^1] * _interceptFactor, _moves);
        PinnedPrimitives.MultiplyAdd(_moves, _signs, _signedBase, _scratch);
        PinnedPrimitives.Multiply(_moves, _signs, _moves);

        // After a step that is far too long, the change is not a finite number, and the line search tries a shorter one.
        var change = LogisticLoss.Change(_signedBase, _moves, _weights.Values);
        for (var j = 0; j < _columns; j++)
        {
            change += _design.Penalties[j] * _step[j] * (_base[j] + _step[j] / 2);
        }

        WriteResiduals(_scratch);
        if (_weights.Values.Length != 0)
        {
            PinnedPrimitives.Multiply(_residuals, _weights.Values, _residuals);
        }

        gradient[^1] = _interceptFactor * PinnedPrimitives.Sum<double>(_residuals);
        WriteSlopeGradient(point[..^1], gradient[..^1]);
        return change;
    }

    // The residual of a negative row is its probability. That of a positive row is minus one minus its probability. Both
    // follow from the log odds of the wrong label, which keeps the digits of a small residual.
    private void WriteResiduals(ReadOnlySpan<double> signedLogOdds)
    {
        ExponentialKernels.Sigmoid(signedLogOdds, _residuals);
        PinnedPrimitives.Multiply(_residuals, _signs, _residuals);
    }

    // Moves the intercept to its best value for these slopes, and makes the result the base point. Returns the error bound.
    private double SolveIntercept(Span<double> point)
    {
        var slopes = point[..^1];
        _design.Multiply(slopes, _moves);

        // The weighted probabilities must sum to the weight of the positive rows. If every row had the smallest or the
        // largest of these log odds, one of these two intercepts would do that, so the solution is between them.
        var shared = _weights.InitialLogOdds;
        var lower = shared - TensorPrimitives.Max<double>(_moves);
        var upper = shared - TensorPrimitives.Min<double>(_moves);
        var intercept = Math.Clamp(point[^1] * _interceptFactor, lower, upper);
        while (true)
        {
            PinnedPrimitives.Add(_moves, intercept, _signedBase);
            PinnedPrimitives.Multiply(_signedBase, _signs, _signedBase);
            WriteResiduals(_signedBase);
            var curvature = WeightResidualsAndGetCurvature();
            var excess = Stats.SumChecked<double>(_residuals, SummationCompensation.KahanBabushkaNeumaier);
            if (excess > 0)
            {
                upper = intercept;
            }
            else
            {
                lower = intercept;
            }

            // Halve the bracket where Newton's method would leave it.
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
            var term = _step[j] == 0 ? 0 : _step[j] * _design.BoundFactors[j];
            sum += term * term;
        }

        return Math.Sqrt(sum / _weights.Total) / 4;
    }

    // Σ aᵢ pᵢ (1 − pᵢ). Apply each weight once, including in the squared term.
    private double WeightResidualsAndGetCurvature()
    {
        if (_weights.Values.Length == 0)
        {
            return PinnedPrimitives.SumOfMagnitudes<double>(_residuals) - PinnedPrimitives.SumOfSquares<double>(_residuals);
        }

        var curvature = 0.0;
        for (var i = 0; i < _rows; i++)
        {
            var magnitude = Math.Abs(_residuals[i]);
            _residuals[i] *= _weights.Values[i];
            curvature += Math.Abs(_residuals[i]) * (1 - magnitude);
        }

        return curvature;
    }

    // Zᵀr + ρv.
    private void WriteSlopeGradient(ReadOnlySpan<double> slopes, Span<double> gradient)
    {
        _design.MultiplyTransposed(_residuals, gradient);
        PinnedPrimitives.MultiplyAdd(slopes, _design.Penalties, gradient, gradient);
    }
}
