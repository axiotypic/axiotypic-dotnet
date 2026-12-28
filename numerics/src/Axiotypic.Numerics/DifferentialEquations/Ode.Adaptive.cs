// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace Axiotypic.Numerics.DifferentialEquations;

public static partial class Ode
{
    // Use a short Euler probe to estimate the scale of the first two derivatives.
    // The probe is bounded by the requested interval even when starting backwards.
    private static OdeStatus InitialStep(OdeFunction function, double t, double target, ReadOnlySpan<double> y,
        ReadOnlySpan<double> derivative, Span<double> scratch, Span<double> probe, OdeOptions options,
        ref int evaluations, out double step)
    {
        var limit = Math.Min(Math.Abs(target - t), options.MaxStep);
        var minimum = TimeSpacing(t, target);
        step = minimum;
        if (minimum > limit)
        {
            return OdeStatus.StepSizeUnderflow;
        }

        var n = y.Length;
        scratch = scratch[..n];
        probe = probe[..n];
        var stateNorm = 0.0;
        var slopeNorm = 0.0;
        for (var i = 0; i < n; i++)
        {
            var scale = ProbeScale(options, i, y[i]);
            stateNorm = double.Hypot(stateNorm, y[i] / scale);
            slopeNorm = double.Hypot(slopeNorm, derivative[i] / scale);
        }

        var rootN = Math.Sqrt(n);
        stateNorm /= rootN;
        slopeNorm /= rootN;
        var guess = stateNorm < 1e-5 || slopeNorm < 1e-5 || !double.IsFinite(stateNorm)
            ? 1e-6 : 0.01 * stateNorm / slopeNorm;
        var distance = Math.Clamp(guess, minimum, limit);
        var time = distance == Math.Abs(target - t) ? target : t + Math.CopySign(distance, target - t);
        // At large times, rounding the probe time can exceed the specified limit.
        if (Math.Abs(time - t) > limit)
        {
            time = target > t ? Math.BitDecrement(time) : Math.BitIncrement(time);
        }

        var h = time - t;
        for (var i = 0; i < n; i++)
        {
            scratch[i] = Math.FusedMultiplyAdd(h, derivative[i], y[i]);
        }

        // A probe outside the domain says nothing about the second derivative.
        var changeNorm = 0.0;
        var length = EvaluateDerivative(function, time, scratch, probe, ref evaluations) ? n : 0;
        for (var i = 0; i < length; i++)
        {
            var change = (probe[i] - derivative[i]) / ProbeScale(options, i, y[i]);
            changeNorm = double.Hypot(changeNorm, change);
        }

        // Target a scaled error of 0.01 on the first step. Bound the increase
        // from the probe when both derivative estimates are close to zero.
        // Saturate an overflowing norm before the reciprocal, otherwise the
        // estimate collapses to the smallest representable time increment.
        var size = Math.Min(double.MaxValue, Math.Max(slopeNorm, changeNorm / rootN / Math.Abs(h)));
        var order = options.Method == OdeMethod.RK23 ? 3 : 5;
        var estimate = size <= 1e-15 ? Math.Max(1e-6, distance * 0.001) : Math.Pow(0.01 / size, 1.0 / order);
        step = Math.Clamp(Math.Min(estimate, 100 * distance), minimum, limit);
        return OdeStatus.Converged;
    }

    private static double TimeSpacing(double t, double target) =>
        target > t ? Math.BitIncrement(t) - t : t - Math.BitDecrement(t);

    // A relative-only component starting at zero has no scale until the first
    // step. Use a unit reference just for estimating the initial step size.
    private static double ProbeScale(OdeOptions options, int i, double value)
    {
        var scale = AbsoluteTolerance(options, i) + options.RelativeTolerance * Math.Abs(value);
        return scale == 0 ? options.RelativeTolerance : Math.Min(double.MaxValue, scale);
    }

    // Keep the slopes unscaled for interpolation. Both embedded pairs use the
    // endpoint slope as the first slope of the next accepted step (FSAL).
    private static OdeStatus AdaptiveStep(OdeMethod method, OdeFunction function, double t, double end,
        ReadOnlySpan<double> y, Span<double> next, Span<double> stages, Span<double> scratch,
        OdeOptions options, ref int evaluations, out double errorNorm)
    {
        errorNorm = double.PositiveInfinity;
        var completed = method == OdeMethod.RK23
            ? BogackiShampine(function, t, end, y, next, stages, scratch[..y.Length], ref evaluations)
            : DormandPrince(function, t, end, y, next, stages, scratch[..y.Length], ref evaluations);
        if (!completed)
        {
            return OdeStatus.NonFiniteDerivative;
        }

        // The scratch vector now holds the embedded error in state units.
        // An overflowing sum of squares already implies rejection of this step.
        var sum = 0.0;
        for (var i = 0; i < y.Length; i++)
        {
            var absolute = AbsoluteTolerance(options, i);
            var magnitude = Math.Max(Math.Abs(y[i]), Math.Abs(next[i]));
            var scale = absolute + options.RelativeTolerance * magnitude;
            var error = scratch[i];
            if (!double.IsNormal(scale) || !double.IsFinite(error))
            {
                var ratio = ExtremeErrorRatio(method, stages, y.Length, i, end - t,
                    absolute, options.RelativeTolerance, magnitude);
                sum += ratio * ratio;
            }
            else if (error != 0)
            {
                var ratio = error / scale;
                sum += ratio * ratio;
            }
        }

        errorNorm = Math.Sqrt(sum / y.Length);
        return OdeStatus.Converged;
    }

    // The error and its tolerance can both round to zero or infinity. Rebuild just this component
    // from the stages, dividing both products by the same power of two before forming the ratio.
    private static double ExtremeErrorRatio(OdeMethod method, ReadOnlySpan<double> stages, int n, int i,
        double h, double absolute, double relative, double magnitude)
    {
        var (up, down) = SlopeFactors(stages, n, i, StageCount(method));
        var slope = method == OdeMethod.RK23
            ? BogackiShampineErrorSlope(stages, n, i, up)
            : DormandPrinceErrorSlope(stages, n, i, up);
        if (slope == 0)
        {
            return 0;
        }

        var exponent = Math.ILogB(absolute);
        if (relative != 0 && magnitude != 0)
        {
            exponent = Math.Max(exponent, Math.ILogB(relative) + Math.ILogB(magnitude));
        }

        if (exponent == int.MinValue)
        {
            return double.PositiveInfinity;
        }

        var scale = Math.ScaleB(absolute, -exponent) + ScaledProduct(relative, magnitude, exponent);
        return ScaledProduct(h, slope, exponent - Math.ILogB(down)) / scale;

        static double ScaledProduct(double a, double b, int exponent)
        {
            if (a == 0 || b == 0)
            {
                return 0;
            }

            var shift = Math.ILogB(a);
            return Math.ScaleB(a, -shift) * Math.ScaleB(b, shift - exponent);
        }
    }

    // The largest absolute row sum is below 32. Scale the differences by
    // a power of two so opposite signs cannot overflow before cancellation.
    private const double SlopeScale = 64;

    private static double Difference(double first, double value) => value / SlopeScale - first / SlopeScale;

    // Rows with negative weights can overflow even when every stage derivative and the new state fit.
    // In that case leave the row scaled and move the power of two to the step.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static double AdvanceStage(double step, double firstTerm, double correction, double y)
    {
        var slope = Math.FusedMultiplyAdd(SlopeScale, correction, firstTerm);
        return double.IsFinite(slope)
            ? Math.FusedMultiplyAdd(step, slope, y)
            : Math.FusedMultiplyAdd(step * SlopeScale, firstTerm / SlopeScale + correction, y);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector<double> AdvanceStage(Vector<double> step, Vector<double> firstTerm,
        Vector<double> correction, Vector<double> y)
    {
        var slope = Vector.FusedMultiplyAdd(new Vector<double>(SlopeScale), correction, firstTerm);
        var finite = Vector.LessThanOrEqual(Vector.Abs(slope), new Vector<double>(double.MaxValue));
        if (!Vector.EqualsAll(finite, Vector<long>.AllBitsSet))
        {
            slope = Vector.ConditionalSelect(finite, slope, Shift(firstTerm) + correction);
            step = Vector.ConditionalSelect(finite, step, step * SlopeScale);
        }

        return Vector.FusedMultiplyAdd(step, slope, y);
    }

    // The coefficients of a Runge–Kutta row sum to its time fraction.
    // Express rows in differences from k1 to preserve constant derivatives
    // exactly, including a zero error estimate, even at very large scales.
    // Bogacki and Shampine, https://doi.org/10.1016/0893-9659(89)90079-7
    private static bool BogackiShampine(OdeFunction function, double t, double end, ReadOnlySpan<double> y,
        Span<double> next, Span<double> stages, Span<double> scratch, ref int evaluations)
    {
        var n = y.Length;
        var h = end - t;
        var k1 = stages[..n];
        var k2 = stages.Slice(n, n);
        var k3 = stages.Slice(2 * n, n);
        var k4 = stages.Slice(3 * n, n);
        for (var i = CombineVectors<BogackiShampine1>(stages, y, h, scratch); i < n; i++)
        {
            var (up, down) = SlopeFactors(stages, n, i, 1);
            var first = k1[i] * up;
            scratch[i] = Math.FusedMultiplyAdd(h * down, 0.5 * first, y[i]);
        }

        if (!EvaluateDerivative(function, Math.FusedMultiplyAdd(0.5, h, t), scratch, k2, ref evaluations))
        {
            return false;
        }

        for (var i = CombineVectors<BogackiShampine2>(stages, y, h, scratch); i < n; i++)
        {
            var (up, down) = SlopeFactors(stages, n, i, 2);
            scratch[i] = Math.FusedMultiplyAdd(h * down, 0.75 * (k2[i] * up), y[i]);
        }

        if (!EvaluateDerivative(function, Math.FusedMultiplyAdd(0.75, h, t), scratch, k3, ref evaluations))
        {
            return false;
        }

        for (var i = CombineVectors<BogackiShampine3>(stages, y, h, next); i < n; i++)
        {
            var (up, down) = SlopeFactors(stages, n, i, 3);
            var first = k1[i] * up;
            var correction = (1.0 / 3) * Difference(first, k2[i] * up) + (4.0 / 9) * Difference(first, k3[i] * up);
            var slope = Math.FusedMultiplyAdd(SlopeScale, correction, first);
            next[i] = Math.FusedMultiplyAdd(h * down, slope, y[i]);
        }

        if (!EvaluateDerivative(function, end, next, k4, ref evaluations))
        {
            return false;
        }

        for (var i = CombineVectors<BogackiShampineError>(stages, y, h, scratch); i < n; i++)
        {
            var (up, down) = SlopeFactors(stages, n, i, 4);
            scratch[i] = (h * down) * BogackiShampineErrorSlope(stages, n, i, up);
        }

        return true;
    }

    private static double BogackiShampineErrorSlope(ReadOnlySpan<double> stages, int n, int i, double up)
    {
        var first = stages[i] * up;
        var error = (1.0 / 12) * Difference(first, stages[n + i] * up)
            + (1.0 / 9) * Difference(first, stages[2 * n + i] * up)
            - (1.0 / 8) * Difference(first, stages[3 * n + i] * up);
        return SlopeScale * error;
    }

    // Dormand and Prince, https://doi.org/10.1016/0771-050X(80)90013-3
    private static bool DormandPrince(OdeFunction function, double t, double end, ReadOnlySpan<double> y,
        Span<double> next, Span<double> stages, Span<double> scratch, ref int evaluations)
    {
        var n = y.Length;
        var h = end - t;
        var k1 = stages[..n];
        var k2 = stages.Slice(n, n);
        var k3 = stages.Slice(2 * n, n);
        var k4 = stages.Slice(3 * n, n);
        var k5 = stages.Slice(4 * n, n);
        var k6 = stages.Slice(5 * n, n);
        var k7 = stages.Slice(6 * n, n);
        for (var i = CombineVectors<DormandPrince1>(stages, y, h, scratch); i < n; i++)
        {
            var (up, down) = SlopeFactors(stages, n, i, 1);
            var first = k1[i] * up;
            scratch[i] = Math.FusedMultiplyAdd(h * down, 0.2 * first, y[i]);
        }

        if (!EvaluateDerivative(function, Math.FusedMultiplyAdd(0.2, h, t), scratch, k2, ref evaluations))
        {
            return false;
        }

        for (var i = CombineVectors<DormandPrince2>(stages, y, h, scratch); i < n; i++)
        {
            var (up, down) = SlopeFactors(stages, n, i, 2);
            var first = k1[i] * up;
            var correction = (9.0 / 40) * Difference(first, k2[i] * up);
            var slope = Math.FusedMultiplyAdd(SlopeScale, correction, 0.3 * first);
            scratch[i] = Math.FusedMultiplyAdd(h * down, slope, y[i]);
        }

        if (!EvaluateDerivative(function, Math.FusedMultiplyAdd(0.3, h, t), scratch, k3, ref evaluations))
        {
            return false;
        }

        for (var i = CombineVectors<DormandPrince3>(stages, y, h, scratch); i < n; i++)
        {
            var (up, down) = SlopeFactors(stages, n, i, 3);
            var first = k1[i] * up;
            var correction = -(56.0 / 15) * Difference(first, k2[i] * up) + (32.0 / 9) * Difference(first, k3[i] * up);
            scratch[i] = AdvanceStage(h * down, 0.8 * first, correction, y[i]);
        }

        if (!EvaluateDerivative(function, Math.FusedMultiplyAdd(0.8, h, t), scratch, k4, ref evaluations))
        {
            return false;
        }

        for (var i = CombineVectors<DormandPrince4>(stages, y, h, scratch); i < n; i++)
        {
            var (up, down) = SlopeFactors(stages, n, i, 4);
            var first = k1[i] * up;
            var correction = -(25360.0 / 2187) * Difference(first, k2[i] * up)
                + (64448.0 / 6561) * Difference(first, k3[i] * up) - (212.0 / 729) * Difference(first, k4[i] * up);
            scratch[i] = AdvanceStage(h * down, (8.0 / 9) * first, correction, y[i]);
        }

        if (!EvaluateDerivative(function, Math.FusedMultiplyAdd(8.0 / 9, h, t), scratch, k5, ref evaluations))
        {
            return false;
        }

        for (var i = CombineVectors<DormandPrince5>(stages, y, h, scratch); i < n; i++)
        {
            var (up, down) = SlopeFactors(stages, n, i, 5);
            var first = k1[i] * up;
            var correction = -(355.0 / 33) * Difference(first, k2[i] * up) + (46732.0 / 5247) * Difference(first, k3[i] * up)
                + (49.0 / 176) * Difference(first, k4[i] * up) - (5103.0 / 18656) * Difference(first, k5[i] * up);
            scratch[i] = AdvanceStage(h * down, first, correction, y[i]);
        }

        if (!EvaluateDerivative(function, end, scratch, k6, ref evaluations))
        {
            return false;
        }

        for (var i = CombineVectors<DormandPrince6>(stages, y, h, next); i < n; i++)
        {
            var (up, down) = SlopeFactors(stages, n, i, 6);
            var first = k1[i] * up;
            var correction = (500.0 / 1113) * Difference(first, k3[i] * up) + (125.0 / 192) * Difference(first, k4[i] * up)
                - (2187.0 / 6784) * Difference(first, k5[i] * up) + (11.0 / 84) * Difference(first, k6[i] * up);
            next[i] = AdvanceStage(h * down, first, correction, y[i]);
        }

        if (!EvaluateDerivative(function, end, next, k7, ref evaluations))
        {
            return false;
        }

        for (var i = CombineVectors<DormandPrinceError>(stages, y, h, scratch); i < n; i++)
        {
            var (up, down) = SlopeFactors(stages, n, i, 7);
            scratch[i] = (h * down) * DormandPrinceErrorSlope(stages, n, i, up);
        }

        return true;
    }

    private static double DormandPrinceErrorSlope(ReadOnlySpan<double> stages, int n, int i, double up)
    {
        var first = stages[i] * up;
        var error = -(71.0 / 16695) * Difference(first, stages[2 * n + i] * up)
            + (71.0 / 1920) * Difference(first, stages[3 * n + i] * up)
            - (17253.0 / 339200) * Difference(first, stages[4 * n + i] * up)
            + (22.0 / 525) * Difference(first, stages[5 * n + i] * up)
            - (1.0 / 40) * Difference(first, stages[6 * n + i] * up);
        return SlopeScale * error;
    }

    // The vector rows compute first / SlopeScale once for all their differences.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector<double> Shift(Vector<double> first) => first * (1 / SlopeScale);

    // Multiplying by the exact power of two 1/SlopeScale rounds the same quotient as dividing by SlopeScale.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector<double> Difference(Vector<double> shiftedFirst, Vector<double> value) =>
        value * (1 / SlopeScale) - shiftedFirst;

    private readonly struct BogackiShampine1 : IStageRow
    {
        public static int Stages => 1;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector<double> Combine(ReadOnlySpan<double> stages, int n, int i, Vector<double> up,
            Vector<double> step, Vector<double> y) =>
            Vector.FusedMultiplyAdd(step, 0.5 * Slope(stages, n, 0, i, up), y);
    }

    private readonly struct BogackiShampine2 : IStageRow
    {
        public static int Stages => 2;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector<double> Combine(ReadOnlySpan<double> stages, int n, int i, Vector<double> up,
            Vector<double> step, Vector<double> y) =>
            Vector.FusedMultiplyAdd(step, 0.75 * Slope(stages, n, 1, i, up), y);
    }

    private readonly struct BogackiShampine3 : IStageRow
    {
        public static int Stages => 3;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector<double> Combine(ReadOnlySpan<double> stages, int n, int i, Vector<double> up,
            Vector<double> step, Vector<double> y)
        {
            var first = Slope(stages, n, 0, i, up);
            var shifted = Shift(first);
            var correction = (1.0 / 3) * Difference(shifted, Slope(stages, n, 1, i, up))
                + (4.0 / 9) * Difference(shifted, Slope(stages, n, 2, i, up));
            var slope = Vector.FusedMultiplyAdd(new Vector<double>(SlopeScale), correction, first);
            return Vector.FusedMultiplyAdd(step, slope, y);
        }
    }

    private readonly struct BogackiShampineError : IStageRow
    {
        public static int Stages => 4;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector<double> Combine(ReadOnlySpan<double> stages, int n, int i, Vector<double> up,
            Vector<double> step, Vector<double> y)
        {
            var shifted = Shift(Slope(stages, n, 0, i, up));
            var error = (1.0 / 12) * Difference(shifted, Slope(stages, n, 1, i, up))
                + (1.0 / 9) * Difference(shifted, Slope(stages, n, 2, i, up))
                - (1.0 / 8) * Difference(shifted, Slope(stages, n, 3, i, up));
            return step * (SlopeScale * error);
        }
    }

    private readonly struct DormandPrince1 : IStageRow
    {
        public static int Stages => 1;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector<double> Combine(ReadOnlySpan<double> stages, int n, int i, Vector<double> up,
            Vector<double> step, Vector<double> y) =>
            Vector.FusedMultiplyAdd(step, 0.2 * Slope(stages, n, 0, i, up), y);
    }

    private readonly struct DormandPrince2 : IStageRow
    {
        public static int Stages => 2;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector<double> Combine(ReadOnlySpan<double> stages, int n, int i, Vector<double> up,
            Vector<double> step, Vector<double> y)
        {
            var first = Slope(stages, n, 0, i, up);
            var correction = (9.0 / 40) * Difference(Shift(first), Slope(stages, n, 1, i, up));
            var slope = Vector.FusedMultiplyAdd(new Vector<double>(SlopeScale), correction, 0.3 * first);
            return Vector.FusedMultiplyAdd(step, slope, y);
        }
    }

    private readonly struct DormandPrince3 : IStageRow
    {
        public static int Stages => 3;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector<double> Combine(ReadOnlySpan<double> stages, int n, int i, Vector<double> up,
            Vector<double> step, Vector<double> y)
        {
            var first = Slope(stages, n, 0, i, up);
            var shifted = Shift(first);
            var correction = -(56.0 / 15) * Difference(shifted, Slope(stages, n, 1, i, up))
                + (32.0 / 9) * Difference(shifted, Slope(stages, n, 2, i, up));
            return AdvanceStage(step, 0.8 * first, correction, y);
        }
    }

    private readonly struct DormandPrince4 : IStageRow
    {
        public static int Stages => 4;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector<double> Combine(ReadOnlySpan<double> stages, int n, int i, Vector<double> up,
            Vector<double> step, Vector<double> y)
        {
            var first = Slope(stages, n, 0, i, up);
            var shifted = Shift(first);
            var correction = -(25360.0 / 2187) * Difference(shifted, Slope(stages, n, 1, i, up))
                + (64448.0 / 6561) * Difference(shifted, Slope(stages, n, 2, i, up))
                - (212.0 / 729) * Difference(shifted, Slope(stages, n, 3, i, up));
            return AdvanceStage(step, (8.0 / 9) * first, correction, y);
        }
    }

    private readonly struct DormandPrince5 : IStageRow
    {
        public static int Stages => 5;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector<double> Combine(ReadOnlySpan<double> stages, int n, int i, Vector<double> up,
            Vector<double> step, Vector<double> y)
        {
            var first = Slope(stages, n, 0, i, up);
            var shifted = Shift(first);
            var correction = -(355.0 / 33) * Difference(shifted, Slope(stages, n, 1, i, up))
                + (46732.0 / 5247) * Difference(shifted, Slope(stages, n, 2, i, up))
                + (49.0 / 176) * Difference(shifted, Slope(stages, n, 3, i, up))
                - (5103.0 / 18656) * Difference(shifted, Slope(stages, n, 4, i, up));
            return AdvanceStage(step, first, correction, y);
        }
    }

    private readonly struct DormandPrince6 : IStageRow
    {
        public static int Stages => 6;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector<double> Combine(ReadOnlySpan<double> stages, int n, int i, Vector<double> up,
            Vector<double> step, Vector<double> y)
        {
            var first = Slope(stages, n, 0, i, up);
            var shifted = Shift(first);
            var correction = (500.0 / 1113) * Difference(shifted, Slope(stages, n, 2, i, up))
                + (125.0 / 192) * Difference(shifted, Slope(stages, n, 3, i, up))
                - (2187.0 / 6784) * Difference(shifted, Slope(stages, n, 4, i, up))
                + (11.0 / 84) * Difference(shifted, Slope(stages, n, 5, i, up));
            return AdvanceStage(step, first, correction, y);
        }
    }

    private readonly struct DormandPrinceError : IStageRow
    {
        public static int Stages => 7;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector<double> Combine(ReadOnlySpan<double> stages, int n, int i, Vector<double> up,
            Vector<double> step, Vector<double> y)
        {
            var shifted = Shift(Slope(stages, n, 0, i, up));
            var error = -(71.0 / 16695) * Difference(shifted, Slope(stages, n, 2, i, up))
                + (71.0 / 1920) * Difference(shifted, Slope(stages, n, 3, i, up))
                - (17253.0 / 339200) * Difference(shifted, Slope(stages, n, 4, i, up))
                + (22.0 / 525) * Difference(shifted, Slope(stages, n, 5, i, up))
                - (1.0 / 40) * Difference(shifted, Slope(stages, n, 6, i, up));
            return step * (SlopeScale * error);
        }
    }
}
