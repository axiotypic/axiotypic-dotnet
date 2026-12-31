// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Integration;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

// Newton's method and Fisher scoring with any link and variance law, in the orthonormal basis of the canonical models. It
// differs from them in four ways. The curvature of the deviance is not the expected information, and a step uses it if it is
// positive. A predictor can have no possible mean, so every accepted step stays inside the range of the link. A predictor can
// have a unit, so a small step is one that is small for its row. A variance law can lack a deviance, so the steps then follow
// the integral of the score, which is the quasi-likelihood of Wedderburn (1974), https://doi.org/10.1093/biomet/61.3.439.
internal sealed partial class CountSolver
{
    // Where the curvature is not positive, scoring steps can shrink slowly.
    internal const int GeneralIterations = 200;

    // After slow steps, the error that is left can be much larger than the last step. Go on until a step is this part of the
    // tolerance.
    private const double LastSteps = 1e-3;

    // Enough to rank two steps. The final step does not depend on this integral.
    private static readonly GaussLegendreRule s_rule = GaussLegendreRule.Create(16);

    /// <summary>Fits rows with any link and variance law.</summary>
    /// <param name="spec">The design, response and offsets. This does not use its link.</param>
    /// <param name="rows">The same responses with the link and the variance law.</param>
    /// <param name="options">The iteration limit, the tolerance and an optional check of the columns.</param>
    /// <param name="cancellation">Stops the fit between rows and solver steps.</param>
    /// <param name="weights">The weight of each row.</param>
    /// <returns>The solution or a failure, or a default result if no coefficients were found that give every row a possible
    /// mean.</returns>
    internal static FitResult<CountSolution> FitGeneral(RegressionSpec spec, GlmRows rows, CountFitOptions options,
        FitCancellation cancellation, RowWeights weights)
    {
        cancellation.Check();
        if (spec.Design.ColumnCount > spec.Response.Count || (options.RankTolerance is { } rankTolerance
            && DesignRank.FindWithRoots(spec.Design, rankTolerance, weights.FrequencyRoots).Rank < spec.Design.ColumnCount))
        {
            return new RankDeficient();
        }

        return new CountSolver(spec, cancellation, weights, fitCounts: true, rows)
            .RunGeneral(rows, weights, options.MaxIterations, options.Tolerance);
    }

    private FitResult<CountSolution> RunGeneral(GlmRows rows, RowWeights weights, int maxIterations, double tolerance)
    {
        if (FactorDesign() is not { } design)
        {
            return new NotConverged(0);
        }

        if (design.Rank < _p)
        {
            return new RankDeficient();
        }

        Rotate(design);
        for (var i = 0; i < _n; i++)
        {
            _cancellation.CheckRow(i);
            for (var j = 0; j < _p; j++)
            {
                _columns[j * _n + i] = _design[i * _p + j];
            }
        }

        if (FindStart(rows, weights) is not { } beta)
        {
            return default;
        }

        var next = new double[_p];
        var direction = new double[_p];
        var sizes = new double[_n];
        var errors = new double[_n];
        var current = new double[_n];
        var deviance = EvaluateGeneral(rows, weights, beta, update: true);
        var previous = double.PositiveInfinity;
        for (var iteration = 1; iteration <= maxIterations; iteration++)
        {
            _cancellation.Check();
            _eta.CopyTo(current, 0);
            var rounding = GetSizes(rows, beta, sizes, errors);
            if (!CurvatureStep(rows, weights, sizes, direction) && !NewtonStep(direction))
            {
                return new NotConverged(iteration);
            }

            Predict(direction, _change);
            var largest = 0.0;
            for (var i = 0; i < _n; i++)
            {
                _cancellation.CheckRow(i);
                var change = Math.Abs(_change[i]);
                if (!(change <= errors[i]))
                {
                    largest = Math.Max(largest, change / sizes[i]);
                }
            }

            if (!double.IsFinite(largest))
            {
                return new NotConverged(iteration);
            }

            if (largest > 0 && SeparatesGeneral(rows, direction))
            {
                return new Separated(iteration);
            }

            // Rounding can only decide between two steps if the step is small. See Run.
            var allowance = 1e-13 * deviance + (largest <= 1 ? rounding : 0);
            var step = 1.0;
            while (true)
            {
                _cancellation.Start(FitTrial.Count);
                for (var j = 0; j < _p; j++)
                {
                    next[j] = Math.FusedMultiplyAdd(step, direction[j], beta[j]);
                }

                var candidate = EvaluateGeneral(rows, weights, next, update: false);
                if (!rows.HasUnitDeviance && double.IsFinite(candidate) && largest > tolerance)
                {
                    candidate = IntegrateChange(rows, weights, current, step);
                }

                if (double.IsFinite(candidate) && (largest <= tolerance || candidate <= deviance + allowance))
                {
                    break;
                }

                step *= 0.5;
                if (step < 1e-12)
                {
                    return new NotConverged(iteration);
                }
            }

            (beta, next) = (next, beta);
            deviance = EvaluateGeneral(rows, weights, beta, update: true);
            // Steps that no longer shrink have reached rounding error.
            if (step == 1 && largest <= tolerance && (largest <= LastSteps * tolerance || largest >= previous))
            {
                return Finish(beta, iteration, deviance);
            }

            previous = step == 1 ? largest : double.PositiveInfinity;
        }

        return new NotConverged(maxIterations);
    }

    // As Evaluate, for any link and variance law. The result is infinite if a row has no possible mean, and zero for a law
    // without a deviance.
    private double EvaluateGeneral(GlmRows rows, RowWeights weights, ReadOnlySpan<double> beta, bool update)
    {
        _cancellation.Check();
        var deviance = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        if (update)
        {
            Array.Clear(_tailScore);
        }

        Predict(beta, _eta);
        for (var i = 0; i < _n; i++)
        {
            _cancellation.CheckRow(i);
            var row = rows.Evaluate(i, _eta[i] + _spec.OffsetAt(i));
            if (!double.IsFinite(row.Deviance))
            {
                return double.PositiveInfinity;
            }

            row = row.Multiply(weights.Values[i]);
            deviance.Add(row.Deviance);
            if (update)
            {
                SetRow(i, row);
            }
        }

        return deviance.GetSum();
    }

    // The same rows of the least-squares problem as in Evaluate.
    private void SetRow(int i, CountRow row)
    {
        _rows[i] = row;
        var x = Row(i);
        var tailRow = row.RootWeight < 1e-10 && Math.Abs(row.Score) > row.RootWeight;
        _working[i] = tailRow || row.RootWeight == 0 ? 0 : row.Score / row.RootWeight;
        PinnedPrimitives.Multiply(x, row.RootWeight, _weighted.AsSpan(i * _p, _p));
        if (tailRow)
        {
            PinnedPrimitives.MultiplyAdd(x, row.Score, _tailScore, _tailScore);
        }
    }

    // A Newton step with the actual curvature of the deviance, which converges much faster than scoring if the responses are far
    // from their means. Returns false if the curvature is not positive, so that only a scoring step is sure to go down. The
    // differences only have to give a good direction, because the score decides where the steps end.
    private bool CurvatureStep(GlmRows rows, RowWeights weights, ReadOnlySpan<double> sizes, Span<double> direction)
    {
        var curvature = new double[_p * _p];
        direction.Clear();
        for (var i = 0; i < _n; i++)
        {
            _cancellation.CheckRow(i);
            var x = Row(i);
            var predictor = _eta[i] + _spec.OffsetAt(i);
            var change = rows.GetRoom(predictor, 1e-5 * sizes[i]);
            var above = rows.Evaluate(i, predictor + change);
            var below = rows.Evaluate(i, predictor - change);
            var weight = weights.Values[i] * (below.Score - above.Score) / (2 * change);
            if (!double.IsFinite(above.Deviance) || !double.IsFinite(below.Deviance) || !double.IsFinite(weight))
            {
                return false;
            }

            PinnedPrimitives.MultiplyAdd(x, _rows[i].Score, direction, direction);
            for (var j = 0; j < _p; j++)
            {
                var line = curvature.AsSpan(j * _p, j + 1);
                PinnedPrimitives.MultiplyAdd(x[..(j + 1)], weight * x[j], line, line);
            }
        }

        if (!TensorPrimitives.IsFiniteAll<double>(curvature) || !CholeskyFactorization.TryCreate(
            new ReadOnlyTensorSpan<double>(curvature, [_p, _p]), Triangle.Lower, out var factor))
        {
            return false;
        }

        factor.Solve(direction, direction);
        return TensorPrimitives.IsFiniteAll<double>(direction);
    }

    // Writes the size with which each change of a predictor is compared, and returns how much rounding in the predictors can
    // change the deviance. A log or a normal quantile has no unit, so its size is one. A mean has a unit. There the size is
    // the larger of the predictor and the standard deviation of the response, on the scale of the predictor. A change no larger
    // than the error, which is the rounding of the sum for its row, says nothing.
    private double GetSizes(GlmRows rows, ReadOnlySpan<double> beta, Span<double> sizes, Span<double> errors)
    {
        if (rows.HasUnitFreePredictor)
        {
            sizes.Fill(1);
            return CountRow.GetDevianceRounding(_rows);
        }

        var squares = 0.0;
        foreach (var residual in _working)
        {
            squares += residual * residual;
        }

        var deviation = Math.Sqrt(squares / _n);
        var rounding = 0.0;
        for (var i = 0; i < _n; i++)
        {
            var x = Row(i);
            var terms = Math.Abs(_spec.OffsetAt(i));
            for (var j = 0; j < _p; j++)
            {
                terms += Math.Abs(x[j] * beta[j]);
            }

            errors[i] = 32 * DoubleConstants.MachineEpsilon * terms;
            var root = _rows[i].RootWeight;
            var size = Math.Max(Math.Abs(_eta[i] + _spec.OffsetAt(i)), root > 0 ? deviation / root : 0);
            sizes[i] = Math.Max(Math.Max(size, errors[i]), double.Epsilon);
            rounding += 2 * errors[i] * Math.Abs(_rows[i].Score);
        }

        return rounding;
    }

    // The change of the quasi-deviance along the step, which is minus twice the integral of the score.
    private double IntegrateChange(GlmRows rows, RowWeights weights, ReadOnlySpan<double> current, double step)
    {
        var sum = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        for (var i = 0; i < _n; i++)
        {
            _cancellation.CheckRow(i);
            var length = step * _change[i];
            for (var k = 0; k < s_rule.Nodes.Length; k++)
            {
                var position = 0.5 + 0.5 * s_rule.Nodes[k];
                var row = rows.Evaluate(i, current[i] + position * length + _spec.OffsetAt(i));
                if (!double.IsFinite(row.Deviance))
                {
                    return double.PositiveInfinity;
                }

                sum.Add(-weights.Values[i] * s_rule.Weights[k] * row.Score * length);
            }
        }

        return sum.GetSum();
    }

    // As Separates. The deviance of a row falls without end only at a limit that its mean never reaches.
    private bool SeparatesGeneral(GlmRows rows, ReadOnlySpan<double> direction)
    {
        if (!rows.HasUnitFreePredictor)
        {
            return false;
        }

        var tolerance = 32 * _p * DoubleConstants.MachineEpsilon * Math.Abs(TensorPrimitives.MaxMagnitude(direction));
        for (var i = 0; i < _n; i++)
        {
            _cancellation.CheckRow(i);
            var slack = tolerance * Math.Abs(TensorPrimitives.MaxMagnitude(Row(i)));
            var (falling, rising) = rows.GetEndlessDirections(i);
            var opposes = (!falling && _change[i] < -slack) || (!rising && _change[i] > slack);
            if (opposes && Math.Abs(_change[i]) > slack + StorageError(i, direction))
            {
                return false;
            }
        }

        return true;
    }

    // The best of three starts with a possible mean in every row, or any such start, or null if there is none. The first
    // is close if the model fits well. The others are safer if a few responses are far smaller than the rest.
    private double[]? FindStart(GlmRows rows, RowWeights weights)
    {
        double[]? best = null;
        var lowest = double.PositiveInfinity;
        var means = rows.GetStartingMeans(weights.Values, blend: false);
        var common = 0.0;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            if (attempt == 1)
            {
                means = rows.GetStartingMeans(weights.Values, blend: true);
            }
            else if (attempt == 2)
            {
                common = GetCommonMean(means, weights.Values);
                Array.Fill(means, common);
            }

            if (ProjectGeneral(rows, weights, means) is not { } beta)
            {
                continue;
            }

            var deviance = EvaluateGeneral(rows, weights, beta, update: false);
            if (deviance < lowest)
            {
                (best, lowest) = (beta, deviance);
            }

            if (best is not null && !rows.HasUnitDeviance)
            {
                break;
            }
        }

        return best ?? FindPossible(rows, weights);
    }

    private static double GetCommonMean(double[] means, double[] weights)
    {
        var (sum, total) = (0.0, 0.0);
        for (var i = 0; i < means.Length; i++)
        {
            total += weights[i];
            sum += weights[i] * (means[i] - means[0]);
        }

        return means[0] + sum / total;
    }

    // The coefficients whose predictors are closest to those of the given means, with the weights of a scoring step there.
    private double[]? ProjectGeneral(GlmRows rows, RowWeights weights, double[] means)
    {
        for (var i = 0; i < _n; i++)
        {
            _cancellation.CheckRow(i);
            var predictor = rows.GetPredictor(means[i]);
            var root = rows.Evaluate(i, predictor).RootWeight * weights.Roots[i];
            if (!double.IsFinite(predictor) || !(root > 0))
            {
                return null;
            }

            PinnedPrimitives.Multiply(Row(i), root, _weighted.AsSpan(i * _p, _p));
            _working[i] = root * (predictor - _spec.OffsetAt(i));
        }

        if (!TensorPrimitives.IsFiniteAll<double>(_working) || TryFactor(_weighted) is not { } svd || svd.Rank < _p)
        {
            return null;
        }

        var beta = new double[_p];
        svd.Solve(_working, beta);
        return TensorPrimitives.IsFiniteAll<double>(beta) ? beta : null;
    }

    // Finds coefficients for which each predictor is inside its range, or returns null. This minimizes the number t that must be
    // added to every distance z from a limit to make all of them positive. The barrier function μt - Σ log(z + t) keeps z + t
    // positive, and its minimum is within m/μ of the smallest t for m distances. See sections 11.3 and 11.4 of Boyd and
    // Vandenberghe (2004), Convex Optimization, https://doi.org/10.1017/CBO9780511804441.
    private double[]? FindPossible(GlmRows rows, RowWeights weights)
    {
        var (lowest, highest) = rows.PredictorRange;
        var sides = (double.IsFinite(lowest) ? 1 : 0) + (double.IsFinite(highest) ? 1 : 0);
        if (sides == 0)
        {
            return null;
        }

        // Row k is the derivative of one distance by the coefficients and t. The last one keeps t above -limit.
        var count = checked(sides * _n + 1);
        var width = _p + 1;
        var matrix = new double[checked(count * width)];
        var slopes = new double[matrix.Length];
        var constants = new double[count];
        var k = 0;
        for (var i = 0; i < _n; i++)
        {
            foreach (var (limit, sign) in (ReadOnlySpan<(double, int)>)[(lowest, 1), (highest, -1)])
            {
                if (double.IsFinite(limit))
                {
                    PinnedPrimitives.Multiply(Row(i), sign, slopes.AsSpan(k * width, _p));
                    slopes[k * width + _p] = 1;
                    constants[k++] = sign * (_spec.OffsetAt(i) - limit);
                }
            }
        }

        slopes[k * width + _p] = 1;
        var size = Math.Abs(TensorPrimitives.MaxMagnitude<double>(constants));
        size = size > 0 ? size : 1;
        constants[k] = size;
        var point = new double[width];
        point[_p] = Math.Max(0, -TensorPrimitives.Min<double>(constants)) + size;
        var pressure = 1 / point[_p];
        var ones = new double[count];
        Array.Fill(ones, 1);
        var step = new double[width];
        while (count / pressure > 1e-13 * size)
        {
            _cancellation.Check();
            var isPossible = true;
            for (var row = 0; row < count; row++)
            {
                var slope = slopes.AsSpan(row * width, width);
                var distance = PinnedPrimitives.Dot<double>(slope, point) + constants[row];
                isPossible &= row == k || distance > point[_p];
                PinnedPrimitives.Divide(slope, distance, matrix.AsSpan(row * width, width));
            }

            if (isPossible)
            {
                var beta = point[.._p];
                if (double.IsFinite(EvaluateGeneral(rows, weights, beta, update: false)))
                {
                    return beta;
                }
            }

            // With A the derivatives over the distances, solve AᵀA d = Aᵀ1 - μ e for the last unit vector e.
            var svd = SvdFactorization.Create(new ReadOnlyTensorSpan<double>(matrix, [count, width]));
            if (svd.Rank < width)
            {
                return null;
            }

            svd.Solve(ones, step);
            var vt = svd.CopyVT();
            for (var j = 0; j < width; j++)
            {
                var vector = vt.AsSpan(j * width, width);
                var value = svd.SingularValues[j];
                PinnedPrimitives.MultiplyAdd(vector, -pressure * vector[_p] / value / value, step, step);
            }

            // The Newton decrement is the length of A d. This damped step always stays where the barrier is finite.
            var decrement = 0.0;
            for (var row = 0; row < count; row++)
            {
                decrement = double.Hypot(decrement, PinnedPrimitives.Dot<double>(matrix.AsSpan(row * width, width), step));
            }

            var length = decrement > 0.25 ? 1 / (1 + decrement) : 1;
            PinnedPrimitives.MultiplyAdd(step, length, point, point);
            if (!TensorPrimitives.IsFiniteAll<double>(point))
            {
                return null;
            }

            if (decrement <= 0.25)
            {
                pressure *= 4;
            }
        }

        return null;
    }
}
