// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace Axiotypic.Numerics.DifferentialEquations;

public static partial class Ode
{
    // Keep each unscaled stage derivative available for dense output and event location.
    private static OdeStatus FixedStep(OdeMethod method, OdeFunction function, double t, double end,
        ReadOnlySpan<double> y, Span<double> next, Span<double> stages, Span<double> scratch, ref int evaluations)
    {
        var n = y.Length;
        var h = end - t;
        var k1 = stages[..n];
        if (!EvaluateDerivative(function, t, y, k1, ref evaluations))
        {
            return OdeStatus.NonFiniteDerivative;
        }

        if (method == OdeMethod.Euler)
        {
            AdvanceFixed(y, k1, h, next);
            return OdeStatus.Converged;
        }

        var midpoint = Math.FusedMultiplyAdd(0.5, h, t);
        var k2 = stages.Slice(n, n);
        scratch = scratch[..n];
        AdvanceFixed(y, k1, h, scratch, halfStep: true);
        if (!EvaluateDerivative(function, midpoint, scratch, k2, ref evaluations))
        {
            return OdeStatus.NonFiniteDerivative;
        }

        if (method == OdeMethod.Midpoint)
        {
            AdvanceFixed(y, k2, h, next);
            return OdeStatus.Converged;
        }

        var k3 = stages.Slice(2 * n, n);
        AdvanceFixed(y, k2, h, scratch, halfStep: true);
        if (!EvaluateDerivative(function, midpoint, scratch, k3, ref evaluations))
        {
            return OdeStatus.NonFiniteDerivative;
        }

        var k4 = stages.Slice(3 * n, n);
        AdvanceFixed(y, k3, h, scratch);
        if (!EvaluateDerivative(function, end, scratch, k4, ref evaluations))
        {
            return OdeStatus.NonFiniteDerivative;
        }

        for (var i = CombineVectors<RungeKutta4>(stages, y, h, next); i < n; i++)
        {
            var (up, down) = SlopeFactors(stages, n, i, 4);
            var sum = (k1[i] * up + k4[i] * up) + 2 * (k2[i] * up + k3[i] * up);
            // The weighted sum can overflow even though its mean is finite.
            // Scale numerator and denominator by 1/8 in that case.
            var slope = double.IsFinite(sum) ? sum / 6
                : ((k1[i] * 0.125 + k4[i] * 0.125) + (k2[i] * 0.25 + k3[i] * 0.25)) / 0.75;
            next[i] = Math.FusedMultiplyAdd(h * down, slope, y[i]);
        }

        return OdeStatus.Converged;
    }

    private static void AdvanceFixed(ReadOnlySpan<double> y, ReadOnlySpan<double> slope, double h,
        Span<double> output, bool halfStep = false)
    {
        var step = halfStep ? 0.5 * h : h;
        // At the smallest time scales, h/2 can round to zero while h*k/2 is representable.
        if (halfStep && step + step != h)
        {
            for (var i = 0; i < y.Length; i++)
            {
                output[i] = Math.FusedMultiplyAdd(h, 0.5 * slope[i], y[i]);
            }

            return;
        }

        VectorKernels.FusedMultiplyAdd(slope, step, y, output);
    }

    private readonly struct RungeKutta4 : IStageRow
    {
        public static int Stages => 4;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector<double> Combine(ReadOnlySpan<double> stages, int n, int i, Vector<double> up,
            Vector<double> step, Vector<double> y)
        {
            var k1 = Stage(stages, n, 0, i);
            var k2 = Stage(stages, n, 1, i);
            var k3 = Stage(stages, n, 2, i);
            var k4 = Stage(stages, n, 3, i);
            var sum = (k1 * up + k4 * up) + 2 * (k2 * up + k3 * up);
            var slope = sum / 6;
            // As in the scalar row, a lane whose weighted sum overflows takes the scaled mean.
            var finite = Vector.LessThanOrEqual(Vector.Abs(sum), new Vector<double>(double.MaxValue));
            if (!Vector.EqualsAll(finite, Vector<long>.AllBitsSet))
            {
                var scaled = ((k1 * 0.125 + k4 * 0.125) + (k2 * 0.25 + k3 * 0.25)) / 0.75;
                slope = Vector.ConditionalSelect(finite, slope, scaled);
            }

            return Vector.FusedMultiplyAdd(step, slope, y);
        }
    }
}
