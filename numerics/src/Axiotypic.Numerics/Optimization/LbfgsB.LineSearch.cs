// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Optimization;

public static partial class LbfgsB
{
    private ref partial struct Search
    {
        private readonly SolverStatus LineSearch(ObjectiveGradient objective, LbfgsOptions options,
            ReadOnlySpan<double> point, double value, double gain, double norm, ref int evaluations,
            out double trialValue, out double trialNorm)
        {
            trialValue = trialNorm = double.NaN;
            var (keptValue, keptNorm) = (double.NaN, double.NaN);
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

                if (bracket.Checking)
                {
                    _trial.CopyTo(_kept);
                    _trialGradient.CopyTo(_kept[_trial.Length..]);
                    (keptValue, keptNorm) = (trialValue, trialNorm);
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

                if (bracket.Advance(trialValue, trialSlope, trialNorm) is { } status)
                {
                    if (status == SolverStatus.Converged && bracket.Checking)
                    {
                        _kept[.._trial.Length].CopyTo(_trial);
                        _kept[_trial.Length..].CopyTo(_trialGradient);
                        (trialValue, trialNorm) = (keptValue, keptNorm);
                    }

                    return status;
                }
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
