// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Optimization;

public static partial class Lbfgs
{
    private static SolverStatus Search(ObjectiveGradient objective, LbfgsOptions options,
        ReadOnlySpan<double> point, double value, ReadOnlySpan<double> direction, double slope, double step,
        Span<double> trial, Span<double> trialGradient, ref int evaluations,
        out double trialValue, out double trialNorm, out bool hidden)
    {
        trialValue = trialNorm = double.NaN;
        hidden = false;
        var bracket = new WolfeBracket(value, slope, divisor: 1, limit: double.PositiveInfinity, step);
        for (var i = 0; i < options.MaxLineSearchEvaluations; i++)
        {
            if (evaluations == options.MaxEvaluations)
            {
                return SolverStatus.EvaluationLimit;
            }

            PinnedPrimitives.MultiplyAdd(direction, bracket.Step, point, trial);
            if (trial.SequenceEqual(point))
            {
                return SolverStatus.Stagnation;
            }

            var trialSlope = trialValue = trialNorm = double.NaN;
            if (VectorKernels.AllFinite(trial))
            {
                trialValue = Evaluate(objective, trial, trialGradient);
                evaluations++;
                trialNorm = Norm(trialGradient);
                trialSlope = PinnedPrimitives.Dot<double>(trialGradient, direction);
            }

            if (bracket.Advance(trialValue, trialSlope, trialNorm) is { } status)
            {
                hidden = bracket.Hidden;
                return status;
            }
        }

        return evaluations == options.MaxEvaluations ? SolverStatus.EvaluationLimit : bracket.Failure;
    }
}
