// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Numerics.Optimization;

public static partial class LbfgsB
{
    private ref partial struct Search
    {
        private readonly SolverStatus LineSearch(ObjectiveGradient objective, LbfgsOptions options,
            ReadOnlySpan<double> point, double value, double norm, ref int evaluations,
            out double trialValue, out double trialNorm)
        {
            trialValue = trialNorm = double.NaN;
            var slope = TensorPrimitives.Dot<double>(_gradient, _direction);
            var divisor = 1.0;
            if (!double.IsNormal(slope))
            {
                // Preserve directional derivative comparisons when the dot product
                // overflows or underflows despite finite values and gradients.
                divisor = 0;
                for (var i = 0; i < point.Length; i++)
                {
                    if (_direction[i] != 0)
                    {
                        divisor = Math.Max(divisor, Math.Abs(_gradient[i]));
                    }
                }

                slope = divisor > 0 ? ScaledSlope(_gradient, divisor) : 0;
            }

            if (!(slope < 0 && double.IsFinite(slope)))
            {
                return SolverStatus.Stagnation;
            }

            var limit = StepLimit(point);
            var step = 1.0;
            var low = 0.0;
            var lowValue = value;
            var lowSlope = slope;
            var high = double.NaN;
            var highValue = double.NaN;
            var haveFiniteTrial = false;
            for (var i = 0; i < options.MaxLineSearchEvaluations; i++)
            {
                if (evaluations == options.MaxEvaluations)
                {
                    return SolverStatus.EvaluationLimit;
                }

                SetTrial(point, step);
                if (_trial.SequenceEqual(point))
                {
                    return SolverStatus.Stagnation;
                }

                var trialSlope = double.NaN;
                trialValue = trialNorm = double.NaN;
                if (double.IsFinite(Lbfgs.Norm(_trial)))
                {
                    _trialGradient.Fill(double.NaN);
                    trialValue = objective(_trial, _trialGradient);
                    evaluations++;
                    trialNorm = ProjectedNorm(_trial, _trialGradient);
                    trialSlope = ScaledSlope(_trialGradient, divisor);
                }

                var finite = double.IsFinite(trialValue) && double.IsFinite(trialSlope) && double.IsFinite(trialNorm);
                haveFiniteTrial |= finite;
                var sufficient = trialValue <= value + 1e-4 * slope * step * divisor;
                // At the last feasible step the derivative may still be negative.
                // Away from that endpoint require the strong Wolfe curvature test.
                if (finite && (Math.Abs(trialSlope) <= -0.9 * slope || (step == limit && trialSlope < 0)))
                {
                    var roundoff = Math.ScaleB(Math.Abs(value), -50);
                    if (sufficient || (-slope * step * divisor <= roundoff &&
                        Math.Abs(trialValue - value) <= roundoff && trialNorm <= 0.5 * norm))
                    {
                        return SolverStatus.Converged;
                    }
                }

                if (!finite || !sufficient || (low > 0 && trialValue >= lowValue))
                {
                    high = step;
                    highValue = trialValue;
                }
                else
                {
                    if (double.IsNaN(high) ? trialSlope >= 0 : trialSlope * (high - low) >= 0)
                    {
                        high = low;
                        highValue = lowValue;
                    }

                    low = step;
                    lowValue = trialValue;
                    lowSlope = trialSlope;
                }

                if (double.IsNaN(high))
                {
                    step = Math.Min(2 * step, Math.Min(limit, double.MaxValue));
                }
                else
                {
                    var width = high - low;
                    var linear = lowSlope * width * divisor;
                    var fraction = -0.5 * linear / (highValue - lowValue - linear);
                    step = low + width * (double.IsFinite(fraction) ? Math.Clamp(fraction, 0.1, 0.9) : 0.5);
                }

                if (step == low || step == high)
                {
                    return SolverStatus.Stagnation;
                }
            }

            if (evaluations == options.MaxEvaluations)
            {
                return SolverStatus.EvaluationLimit;
            }

            return haveFiniteTrial ? SolverStatus.LineSearchFailed : SolverStatus.NonFiniteValue;
        }

        private readonly double ScaledSlope(ReadOnlySpan<double> gradient, double divisor)
        {
            if (divisor == 1)
            {
                return TensorPrimitives.Dot<double>(gradient, _direction);
            }

            var slope = 0.0;
            for (var i = 0; i < gradient.Length; i++)
            {
                if (_direction[i] != 0)
                {
                    slope += gradient[i] / divisor * _direction[i];
                }
            }

            return slope;
        }

        private readonly double StepLimit(ReadOnlySpan<double> point)
        {
            var limit = double.PositiveInfinity;
            for (var i = 0; i < point.Length; i++)
            {
                var d = _direction[i];
                if (d != 0)
                {
                    limit = Math.Min(limit, StepToBound(point[i], d, d > 0 ? _upper[i] : _lower[i]));
                }
            }

            return limit;
        }

        private static double StepToBound(double x, double direction, double bound)
        {
            // Opposite finite endpoints can be more than double.MaxValue apart.
            var distance = bound - x;
            return double.IsFinite(distance) || !double.IsFinite(bound)
                ? distance / direction
                : bound / direction - x / direction;
        }

        private readonly void SetTrial(ReadOnlySpan<double> point, double step)
        {
            if (step == 1)
            {
                _target.CopyTo(_trial);
                return;
            }

            for (var i = 0; i < point.Length; i++)
            {
                var d = _direction[i];
                var bound = d > 0 ? _upper[i] : _lower[i];
                _trial[i] = step > 1 && d != 0 && StepToBound(point[i], d, bound) == step
                    ? bound
                    : Math.Clamp(Math.FusedMultiplyAdd(step, d, point[i]), _lower[i], _upper[i]);
            }
        }
    }
}
