// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Optimization;

public static partial class LbfgsB
{
    private ref partial struct Search
    {
        private readonly SolverStatus LineSearch(ObjectiveGradient objective, LbfgsOptions options,
            ReadOnlySpan<double> point, double value, double gain, ref int evaluations,
            out double trialValue, out double trialNorm, out bool hidden)
        {
            trialValue = trialNorm = double.NaN;
            hidden = false;
            var slope = PinnedPrimitives.Dot<double>(_gradient, _direction);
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

                if (!double.IsFinite(slope))
                {
                    // Even a unit gradient can overflow the sum of large displacements.
                    // Leave room for every component of the normalized dot product.
                    divisor = Math.Min(double.MaxValue, divisor * Math.ScaleB(1, Math.ILogB(point.Length) + 1));
                }

                slope = divisor > 0 ? ScaledSlope(_gradient, divisor) : 0;
            }

            if (!(slope < 0 && double.IsFinite(slope)))
            {
                return SolverStatus.Stagnation;
            }

            var bracket = new WolfeBracket(value, gain, slope, divisor, StepLimit(point), step: 1);
            for (var i = 0; i < options.MaxLineSearchEvaluations; i++)
            {
                if (evaluations == options.MaxEvaluations)
                {
                    return SolverStatus.EvaluationLimit;
                }

                SetTrial(point, bracket.Step);
                if (_trial.SequenceEqual(point))
                {
                    return SolverStatus.Stagnation;
                }

                var trialSlope = trialValue = trialNorm = double.NaN;
                if (VectorKernels.AllFinite(_trial))
                {
                    trialValue = Lbfgs.Evaluate(objective, _trial, _trialGradient);
                    evaluations++;
                    trialNorm = ProjectedNorm(_trial, _trialGradient);
                    trialSlope = ScaledSlope(_trialGradient, divisor);
                }

                if (bracket.Advance(trialValue, trialSlope, trialNorm) is not { } status)
                {
                    continue;
                }

                if (status == SolverStatus.Converged && bracket.Hidden && trialValue > value)
                {
                    if (evaluations == options.MaxEvaluations)
                    {
                        return SolverStatus.EvaluationLimit;
                    }

                    // The model has finished with these two buffers for this iteration.
                    var midpoint = _product;
                    var midpointGradient = _residual;
                    for (var j = 0; j < point.Length; j++)
                    {
                        midpoint[j] = Math.Clamp(0.5 * point[j] + 0.5 * _trial[j], _lower[j], _upper[j]);
                    }

                    var midpointValue = Lbfgs.Evaluate(objective, midpoint, midpointGradient);
                    evaluations++;
                    if (!bracket.Confirm(midpointValue, ScaledSlope(midpointGradient, divisor)))
                    {
                        continue;
                    }
                }

                hidden = bracket.Hidden;
                return status;
            }

            return evaluations == options.MaxEvaluations ? SolverStatus.EvaluationLimit : bracket.Failure;
        }

        private readonly double ScaledSlope(ReadOnlySpan<double> gradient, double divisor)
        {
            if (divisor == 1)
            {
                return PinnedPrimitives.Dot<double>(gradient, _direction);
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
