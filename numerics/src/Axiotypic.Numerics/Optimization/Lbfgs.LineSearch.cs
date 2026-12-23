// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Numerics.Optimization;

public static partial class Lbfgs
{
    internal readonly record struct Sample(double Step, double Value, double Slope);

    private static SolverStatus Search(ObjectiveGradient objective, LbfgsOptions options,
        ReadOnlySpan<double> point, double value, double norm, ReadOnlySpan<double> direction, double slope, double step,
        Span<double> trial, Span<double> trialGradient, ref int evaluations, out double trialValue)
    {
        const double decrease = 1e-4;
        const double curvature = 0.9;

        trialValue = double.NaN;
        // Low is the best sufficient-decrease step so far. Its derivative points toward
        // high, which can lie on either side of low after a slope reversal.
        var low = new Sample(0, value, slope);
        var high = default(Sample);
        var bracketed = false;
        var haveFiniteTrial = false;
        var width = double.PositiveInfinity;
        for (var i = 0; i < options.MaxLineSearchEvaluations; i++)
        {
            if (evaluations == options.MaxEvaluations)
            {
                return SolverStatus.EvaluationLimit;
            }

            TensorPrimitives.MultiplyAdd(direction, step, point, trial);
            if (trial.SequenceEqual(point))
            {
                return SolverStatus.Stagnation;
            }

            var trialSlope = double.NaN;
            trialValue = double.NaN;
            if (double.IsFinite(Norm(trial)))
            {
                // A partially written gradient must never reuse a previous derivative.
                trialGradient.Fill(double.NaN);
                trialValue = objective(trial, trialGradient);
                evaluations++;
                trialSlope = TensorPrimitives.Dot<double>(trialGradient, direction);
            }

            var finite = double.IsFinite(trialValue) && double.IsFinite(trialSlope);
            haveFiniteTrial |= finite;
            var sample = new Sample(step, trialValue, trialSlope);
            var sufficient = trialValue <= value + decrease * slope * step;
            if (finite && Math.Abs(trialSlope) <= -curvature * slope)
            {
                // Near a minimum the predicted reduction may be smaller than the rounding
                // error in summing a loss. Still require strong curvature and a clear
                // gradient improvement before accepting such a step.
                var roundoff = Math.ScaleB(Math.Abs(value), -46);
                if (sufficient || (-slope * step <= roundoff &&
                    Math.Abs(trialValue - value) <= roundoff && Norm(trialGradient) <= 0.5 * norm))
                {
                    return SolverStatus.Converged;
                }
            }

            if (!finite || !sufficient || (low.Step > 0 && trialValue >= low.Value))
            {
                high = sample;
                bracketed = true;
            }
            else
            {
                if (bracketed ? trialSlope * (high.Step - low.Step) >= 0 : trialSlope >= 0)
                {
                    high = low;
                    bracketed = true;
                }

                low = sample;
            }

            if (bracketed)
            {
                step = Interpolate(low, high, 1, ref width);
                if (step == low.Step || step == high.Step)
                {
                    return SolverStatus.Stagnation;
                }
            }
            else
            {
                if (step == double.MaxValue)
                {
                    return SolverStatus.Stagnation;
                }

                step = Math.Min(2 * step, double.MaxValue);
            }
        }

        if (evaluations == options.MaxEvaluations)
        {
            return SolverStatus.EvaluationLimit;
        }

        return haveFiniteTrial ? SolverStatus.LineSearchFailed : SolverStatus.NonFiniteValue;
    }

    // Fit a quadratic to the two values and the slope at low, where divisor restores the scale of the
    // slope. A steep value at high puts every vertex next to low, so the bracket would shrink by only a
    // tenth each time. Bisect instead when it has barely shrunk. A value that is not finite gives no
    // curvature. Bisect then too, unless no step has been accepted yet. The domain may then be far
    // smaller than the step, so divide by ten.
    internal static double Interpolate(Sample low, Sample high, double divisor, ref double width)
    {
        var previous = width;
        var signed = high.Step - low.Step;
        width = Math.Abs(signed);
        if (!double.IsFinite(high.Value))
        {
            return low.Step + signed * (low.Step == 0 ? 0.1 : 0.5);
        }

        var linear = low.Slope * signed * divisor;
        var fraction = -0.5 * linear / (high.Value - low.Value - linear);
        var bisect = width > 0.66 * previous || !double.IsFinite(fraction);
        return low.Step + signed * (bisect ? 0.5 : Math.Clamp(fraction, 0.1, 0.9));
    }
}
