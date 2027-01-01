// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Optimization;

public static partial class Lbfgs
{
    private static SolverStatus Search(ObjectiveGradient objective, LbfgsOptions options,
        ReadOnlySpan<double> point, double value, double gain, double norm, ReadOnlySpan<double> direction, double slope, double step,
        Span<double> trial, Span<double> trialGradient, Span<double> kept, ref int evaluations, out double trialValue, out double trialNorm)
    {
        trialValue = trialNorm = double.NaN;
        var (keptValue, keptNorm) = (double.NaN, double.NaN);
        var bracket = new WolfeBracket(value, gain, slope, divisor: 1, limit: double.PositiveInfinity, step);
        for (var i = 0; i < options.MaxLineSearchEvaluations; i++)
        {
            if (evaluations == options.MaxEvaluations)
            {
                return SolverStatus.EvaluationLimit;
            }

            if (bracket.Checking)
            {
                trial.CopyTo(kept);
                trialGradient.CopyTo(kept[trial.Length..]);
                (keptValue, keptNorm) = (trialValue, trialNorm);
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
                if (status == SolverStatus.Converged && bracket.Checking)
                {
                    kept[..trial.Length].CopyTo(trial);
                    kept[trial.Length..].CopyTo(trialGradient);
                    (trialValue, trialNorm) = (keptValue, keptNorm);
                }

                return status;
            }
        }

        return evaluations == options.MaxEvaluations ? SolverStatus.EvaluationLimit : bracket.Failure;
    }
}
