// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace Axiotypic.Numerics.Integration;

/// <summary>Double-precision integration of sampled data and real functions.</summary>
public static partial class Integrate
{
    private static readonly IntegrationOptions s_defaults = new();
    private const int NodesPerPanel = 15;

    /// <summary>Approximates a definite integral with an adaptive embedded 7/15 Gauss–Kronrod rule.</summary>
    /// <param name="function">Deterministic integrand. Exceptions propagate to the caller.</param>
    /// <param name="lowerBound">Starting limit, possibly infinite.</param>
    /// <param name="upperBound">Ending limit, possibly infinite. Reversing the limits negates the result.</param>
    /// <param name="options">Tolerances, breakpoints and work limits, or null for the defaults.</param>
    /// <remarks>
    /// Bisects the interval with the largest estimated error until the total estimated error
    /// is at most max(absolute tolerance, relative tolerance times the absolute integral).
    /// On each initial interval it tries to bisect even within tolerance if the rules differ by at least a 200th of
    /// the integrated absolute deviation from the mean and that deviation exceeds the roundoff floor.
    /// If both limits are infinite and no breakpoint lies between them, it splits the range at zero and checks each
    /// side separately.
    /// Infinite tails use a rational transformation. Endpoints are never sampled, so the function can be infinite there.
    /// If the interval beside a limit or a breakpoint is too narrow to split and its error is over the tolerance, the solver
    /// predicts the integral there from those of the intervals next to it. It does the same if a work limit or an infinite
    /// value stops it after at least 200 splits in a row toward the point. It assumes that a trend which holds as far as its
    /// last split goes on up to the point, so a low work limit makes this less reliable.
    /// A narrow peak may be missed by both rules. Give known peaks, singularities and discontinuities in
    /// <see cref="IntegrationOptions.Breakpoints"/>. The solver then checks each interval between them separately.
    /// If a work or precision limit stops the search, the result holds the last complete estimate
    /// and its status names the limit. If a work limit prevents a split that a first estimate needs, the status is
    /// <see cref="IntegrationStatus.IntervalLimit"/> or <see cref="IntegrationStatus.EvaluationLimit"/>, even when the
    /// estimated error is within the tolerance.
    /// The rule and its error estimate are those of the QUADPACK routine dqk15. See
    /// <see href="https://doi.org/10.1145/2333112.2333117">Gonnet (2012), section 2.4</see>. The prediction uses the epsilon
    /// algorithm of <see href="https://doi.org/10.2307/2002183">Wynn (1956)</see>.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="function"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A limit is NaN, both limits are the same infinity, or an option is
    /// out of range.</exception>
    public static IntegrationResult GaussKronrod(Func<double, double> function, double lowerBound,
        double upperBound, IntegrationOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(function);
        if (double.IsNaN(lowerBound))
        {
            throw new ArgumentOutOfRangeException(nameof(lowerBound));
        }

        if (double.IsNaN(upperBound) || (lowerBound == upperBound && double.IsInfinity(upperBound)))
        {
            throw new ArgumentOutOfRangeException(nameof(upperBound));
        }

        options ??= s_defaults;
        IntegrationOptions.Validate(options);
        if (lowerBound == upperBound)
        {
            return new(0, 0, 0, 0, IntegrationStatus.Converged);
        }

        var sign = lowerBound < upperBound ? 1 : -1;
        var a = Math.Min(lowerBound, upperBound);
        var b = Math.Max(lowerBound, upperBound);
        var edges = options.Breakpoints.IsEmpty ? [] : InteriorBreakpoints(options.Breakpoints.Span, a, b);
        if (edges.IsEmpty && double.IsNegativeInfinity(a) && double.IsPositiveInfinity(b))
        {
            // Keep the two tails independent. Canceling large values at +x and -x
            // inside a single integrand can hide a divergent improper integral.
            edges = [0.0];
        }

        var count = edges.Length + 1;
        var evaluations = 0;
        if (count > options.MaxIntervals || (long)count * NodesPerPanel > options.MaxEvaluations)
        {
            return Failure(count > options.MaxIntervals ? IntegrationStatus.IntervalLimit : IntegrationStatus.EvaluationLimit, 0);
        }

        var total = NewSum();
        var error = NewSum();
        // An unresolved first panel can meet the absolute tolerance because its nodes barely touch a peak.
        var unresolved = 0;
        Panel panel = default;
        PriorityQueue<Panel, double>? queue = count == 1 ? null : new();
        for (var i = 0; i < count; i++)
        {
            var first = FirstSegment(i == 0 ? a : edges[i - 1], i == edges.Length ? b : edges[i]);
            if (!HoldsRule(first))
            {
                return Failure(IntegrationStatus.RoundoffLimit, evaluations);
            }

            if (!EvaluatePanel(function, first, ref evaluations, out panel, out _, out var disagree))
            {
                return Failure(IntegrationStatus.NonFiniteValue, evaluations);
            }

            total.Add(panel.Value);
            error.Add(panel.Error);
            unresolved += disagree ? 1 : 0;
            // Unresolved panels go first, so each split takes one of them until none is left.
            queue?.Enqueue(panel, disagree ? double.NegativeInfinity : -panel.Error);
        }

        var stalled = 0;
        // The number of panels that are too narrow to split, and their total error.
        var narrow = 0;
        var narrowError = 0.0;
        // Every split so far. Each panel names the one that made it.
        List<Split>? splits = null;
        // Whether to add up the panels again before the search ends. The first ones can pass the largest double before
        // one of the other sign brings the total back.
        var recount = queue is not null && !double.IsFinite(total.GetSum());
        while (true)
        {
            var value = total.GetSum();
            var estimate = Math.Max(0, error.GetSum());
            var tolerance = Tolerance(options, value);
            var finite = double.IsFinite(value) && double.IsFinite(estimate);
            IntegrationStatus? end = !finite ? IntegrationStatus.NonFiniteValue
                : estimate <= tolerance && unresolved == 0 ? IntegrationStatus.Converged
                : narrow == count || narrowError > tolerance ? IntegrationStatus.RoundoffLimit
                : count == options.MaxIntervals ? IntegrationStatus.IntervalLimit
                : options.MaxEvaluations - evaluations < 2 * NodesPerPanel ? IntegrationStatus.EvaluationLimit
                : stalled >= 10 ? IntegrationStatus.RoundoffLimit
                : null;
            if (end is not null && recount)
            {
                // The running totals keep rounding error from the panels that were split. If one of those was far
                // larger than the integral, that error can hide the panels that are left. Decide from those alone.
                (total, error) = AddPanels(queue!);
                recount = false;
                continue;
            }

            // The search goes on if the integral beside a point can be predicted instead.
            if (end is IntegrationStatus.IntervalLimit or IntegrationStatus.EvaluationLimit or
                IntegrationStatus.RoundoffLimit && queue is not null && splits is not null &&
                TryExtrapolateBeforeStopping(splits, ref queue, null, options, ref narrow, ref narrowError))
            {
                (total, error) = AddPanels(queue);
                count = queue.Count;
                continue;
            }

            if (end is { } reason)
            {
                return reason == IntegrationStatus.NonFiniteValue ? Failure(reason, evaluations)
                    : new(sign * value, estimate, evaluations, count, reason);
            }

            if (queue is not null)
            {
                panel = queue.Peek();
            }

            var segment = panel.Segment;
            var mid = Midpoint(segment.A, segment.B);
            var lower = segment with { B = mid };
            var upper = segment.RightChild(mid);
            var early = unresolved > 0;
            unresolved = Math.Max(0, unresolved - 1);
            if (!HoldsRule(lower) || !HoldsRule(upper))
            {
                // The panel is too narrow to split, so keep its estimate. If it went first only to be checked, its error
                // decides its place among the others. If it had the largest error, put it after all of them.
                if (early && queue is not null)
                {
                    queue.DequeueEnqueue(panel, -panel.Error);
                }
                else
                {
                    queue?.DequeueEnqueue(panel, double.PositiveInfinity);
                    narrow++;
                    narrowError += panel.Error;
                    while (narrowError > tolerance && queue is not null && splits is not null &&
                        TryExtrapolate(splits, ref queue, out narrow, out narrowError))
                    {
                        (total, error) = AddPanels(queue);
                        count = queue.Count;
                        recount = false;
                    }
                }

                continue;
            }

            Panel right = default;
            var rightAtFloor = false;
            if (!EvaluatePanel(function, lower, ref evaluations, out var left, out var leftAtFloor, out _) ||
                !EvaluatePanel(function, upper, ref evaluations, out right, out rightAtFloor, out _))
            {
                // Next to a point where the integrand is infinite, it can pass the largest double before the doubles there
                // are too coarse. A NaN usually means that the integrand is not defined, so it always ends the search.
                if ((double.IsInfinity(left.Value) || double.IsInfinity(right.Value)) &&
                    queue is not null && splits is not null &&
                    TryExtrapolateBeforeStopping(splits, ref queue, panel, options, ref narrow, ref narrowError))
                {
                    (total, error) = AddPanels(queue);
                    count = queue.Count;
                    recount = false;
                    continue;
                }

                return Failure(IntegrationStatus.NonFiniteValue, evaluations);
            }

            RaiseError(panel, ref left, ref right);
            var combined = left.Value + right.Value;
            // An unresolved oscillation can change very little on subdivision
            // even though its error is still far above floating-point noise.
            stalled = leftAtFloor && rightAtFloor &&
                Math.Abs(combined - panel.Value) <= 1e-5 * Math.Abs(combined) &&
                left.Error + right.Error >= 0.99 * panel.Error ? stalled + 1 : 0;

            total.Add(-panel.Value);
            total.Add(left.Value);
            total.Add(right.Value);
            error.Add(-panel.Error);
            error.Add(left.Error);
            error.Add(right.Error);
            count++;
            recount = true;
            splits ??= [];
            var origin = 2 * splits.Count;
            splits.Add(new(left.Value, right.Value, mid, panel.Origin));
            queue ??= new();
            // The first panel of a single interval was never in the queue.
            queue.TryDequeue(out _, out _);
            queue.Enqueue(left with { Origin = origin }, -left.Error);
            queue.Enqueue(right with { Origin = origin + 1 }, -right.Error);
        }
    }

    // Raises the error of one half of a split if later splits are likely to change the integral by more than its estimate.
    //
    // The estimate cannot exceed the deviation from the mean. If the integrand is infinite at one end and grows faster than
    // about the power -0.9 of the distance, that is too small, because most of the integral lies between the end and the
    // nearest node. Each split then multiplies the deviation by about the same ratio r, and also the change in the
    // integral. All the later changes add up to r / (1 - r) times this one.
    private static void RaiseError(in Panel panel, ref Panel left, ref Panel right)
    {
        if (panel.Deviation == 0)
        {
            return;
        }

        ref var end = ref left.Deviation > right.Deviation ? ref left : ref right;
        var ratio = end.Deviation / panel.Deviation;
        var later = Math.Abs(left.Value + right.Value - panel.Value) * ratio / (1 - ratio);
        var segment = end.Segment;
        if (ratio >= 1 || !double.IsFinite(later) || segment.B - segment.A < 8192 * segment.Rounding(segment.A))
        {
            // The sum has no limit, or the nodes are so close to the end that rounding x disturbs it. The error of the
            // whole panel shrinks by the same ratio, and rounding does not build up when that is repeated.
            later = panel.Error * ratio;
        }

        end = end with { Error = Math.Max(end.Error, later) };
    }

    // The breakpoints that divide (a, b), in ascending order. The array is a copy, because the integrand can change the
    // caller's memory.
    private static ReadOnlySpan<double> InteriorBreakpoints(ReadOnlySpan<double> breakpoints, double a, double b)
    {
        var points = breakpoints.ToArray();
        Array.Sort(points);
        var count = 0;
        var last = a;
        foreach (var point in points)
        {
            // A repeated point leaves no width, so the rule does not fit.
            if (point > a && point < b && (double.IsNegativeInfinity(last) || HoldsRule(new(last, point))))
            {
                last = point;
                points[count++] = point;
            }
        }

        while (count > 0 && double.IsFinite(b) && !HoldsRule(new(points[count - 1], b)))
        {
            count--;
        }

        return points.AsSpan(0, count);
    }

    private static Segment FirstSegment(double a, double b) =>
        double.IsNegativeInfinity(a) ? new(0, 1, b, Tail: -1)
        : double.IsPositiveInfinity(b) ? new(0, 1, a, Tail: 1)
        : new(a, b);

    private static double Tolerance(IntegrationOptions options, double value) =>
        Math.Max(options.AbsoluteTolerance, options.RelativeTolerance * Math.Abs(value));

    private static (FloatingPointSummation<double> Total, FloatingPointSummation<double> Error) AddPanels(
        PriorityQueue<Panel, double> queue)
    {
        var total = NewSum();
        var error = NewSum();
        foreach (var (panel, _) in queue.UnorderedItems)
        {
            total.Add(panel.Value);
            error.Add(panel.Error);
        }

        if (!double.IsFinite(total.GetSum()))
        {
            // The total can pass the largest double before panels of the other sign bring it back.
            var exact = new ExactProductSum();
            foreach (var (panel, _) in queue.UnorderedItems)
            {
                exact.AddProduct(panel.Value, 1);
            }

            total = NewSum();
            total.Add(exact.GetSum());
        }

        return (total, error);
    }

    private static IntegrationResult Failure(IntegrationStatus status, int evaluations) =>
        new(double.NaN, double.NaN, evaluations, 0, status);

    private readonly record struct Segment(double A, double B, double Anchor = 0, int Tail = 0, bool FromInfinity = false)
    {
        // At the first split of a tail, reflect its far half into s = 1 - t.
        // Both the finite endpoint and infinity can then be approached at zero
        // without losing the spacing of the nodes to subtraction near one.
        public Segment RightChild(double mid) => Tail != 0 && B == 1
            ? this with { A = 0, B = 1 - mid, FromInfinity = true }
            : this with { A = mid };

        public bool Covers(Segment other) => A <= other.A && other.B <= B &&
            Anchor == other.Anchor && Tail == other.Tail && FromInfinity == other.FromInfinity;

        // The most that rounding can move x near a point of the segment. Toward infinity, x has no fixed spacing.
        public double Rounding(double point)
        {
            var nearest = FromInfinity ? 0 : Math.Abs(Tail == 0 ? point : Anchor);
            return 0.5 * (Math.BitIncrement(nearest) - nearest);
        }

        public double Transform(double x) => FromInfinity
            ? Anchor + Tail * (1 - x) / x
            : Anchor + Tail * x / (1 - x);

        public bool ReachesEndpoint(double x)
        {
            var mapped = Transform(x);
            return !double.IsFinite(mapped) || mapped == Anchor;
        }

        public double Sample(Func<double, double> function, double x)
        {
            if (Tail == 0)
            {
                return function(x);
            }

            var denominator = FromInfinity ? x : 1 - x;
            return function(Transform(x)) / denominator / denominator;
        }
    }

    // Origin is twice the index of the split that made the panel, plus one for the upper half. A first panel has -1.
    // Deviation is the first error estimate if it stopped at the deviation from the mean, and zero if it did not.
    private readonly record struct Panel(
        Segment Segment, double Value, double Error, int Origin = -1, double Deviation = 0);

    // Reproduce the symmetric nodes and weights with integration.py --print-rule.
    // The center and every second positive node also belong to the Gauss rule.
    private static ReadOnlySpan<double> Nodes =>
    [
        0.0, 0.2077849550078984676, 0.4058451513773971669, 0.5860872354676911303,
        0.7415311855993944399, 0.8648644233597690728, 0.9491079123427585245, 0.9914553711208126392,
    ];

    private static ReadOnlySpan<double> KronrodWeights =>
    [
        0.209482141084727828, 0.2044329400752988924, 0.1903505780647854099, 0.1690047266392679028,
        0.1406532597155259187, 0.1047900103222501838, 0.06309209262997855329, 0.02293532201052922496,
    ];

    private static ReadOnlySpan<double> GaussWeights =>
    [
        0.4179591836734693878, 0.381830050505118945, 0.2797053914892766679, 0.1294849661688696933,
    ];

    // Whether every node is strictly inside the segment. The outer node closest to zero must also stay strictly inside
    // the original domain after mapping back to the integrand's coordinates.
    private static bool HoldsRule(Segment segment)
    {
        var mid = Midpoint(segment.A, segment.B);
        var half = HalfWidth(segment.A, segment.B);
        var outer = Nodes[^1];
        var first = Math.FusedMultiplyAdd(-outer, half, mid);
        return first > segment.A && Math.FusedMultiplyAdd(outer, half, mid) < segment.B &&
            (segment.Tail == 0 || !segment.ReachesEndpoint(first));
    }

    // Applies both rules to a segment that holds them. If a sample is not finite, returns false and a panel with that value.
    // Also returns false if a result is not finite.
    private static bool EvaluatePanel(Func<double, double> function, Segment segment,
        ref int evaluations, out Panel panel, out bool nearRoundoff, out bool unresolved)
    {
        panel = default;
        nearRoundoff = false;
        unresolved = false;
        var mid = Midpoint(segment.A, segment.B);
        var half = HalfWidth(segment.A, segment.B);
        Span<double> samples = stackalloc double[NodesPerPanel];
        ClearUpperVectorState(mid);
        var magnitude = 0.0;
        for (var i = 0; i < samples.Length; i++)
        {
            var node = Nodes[(i + 1) / 2];
            var x = Math.FusedMultiplyAdd((i & 1) == 0 ? node : -node, half, mid);
            var y = segment.Sample(function, x);
            evaluations++;
            if (!double.IsFinite(y))
            {
                panel = new(segment, y, double.NaN);
                return false;
            }

            samples[i] = y;
            magnitude = Math.Max(magnitude, Math.Abs(y));
        }

        // Keep the weighted averages in range even on very short intervals
        // with a large integrand, or very wide intervals with tiny values.
        var exponent = NormalizationExponent(magnitude);
        if (exponent != 0)
        {
            ScaleSamples(samples, exponent);
        }

        var fine = NewSum();
        var coarse = NewSum();
        var absolute = 0.0;
        for (var i = 0; i < samples.Length; i++)
        {
            var j = (i + 1) / 2;
            var term = samples[i] * KronrodWeights[j];
            fine.Add(term);
            absolute += Math.Abs(term);
            if ((j & 1) == 0)
            {
                coarse.Add(samples[i] * GaussWeights[j / 2]);
            }
        }

        var result = fine.GetSum();
        var deviation = 0.0;
        for (var i = 0; i < samples.Length; i++)
        {
            deviation += KronrodWeights[(i + 1) / 2] * Math.Abs(samples[i] - 0.5 * result);
        }

        // QUADPACK's error heuristic scales the rule difference by the
        // absolute deviation from the mean and includes a roundoff floor.
        var difference = Math.Abs(result - coarse.GetSum());
        if (deviation > 0 && difference > 0)
        {
            var ratio = Math.Min(1, 200 * difference / deviation);
            difference = deviation * ratio * Math.Sqrt(ratio);
        }

        var floor = 50 * DoubleConstants.MachineEpsilon * absolute;
        var error = Math.Max(difference, floor);
        nearRoundoff = error <= 100 * floor;
        // The heuristic stops at the deviation once the rules differ by a 200th of it. The estimate then says only that
        // the panel needs smaller parts. Rounding alone can do the same, but stays below the floor.
        unresolved = error > floor && error == deviation;
        var value = ScaleByHalfWidth(segment.A, segment.B, result, exponent);
        error = ScaleByHalfWidth(segment.A, segment.B, error, exponent);
        if (absolute > 0 && !double.IsNormal(value))
        {
            // Below the normal doubles, the value rounds to a multiple of the smallest one, and can round to zero.
            error = Math.Max(error, double.Epsilon);
        }

        panel = new(segment, value, error, Deviation: unresolved ? error : 0);
        return double.IsFinite(value) && double.IsFinite(error);
    }

    // Code that clears or copies memory with 256-bit registers leaves the processor marking their upper halves as in
    // use. On some Intel processors, a call into native code that uses SSE instructions, such as Math.Exp on Linux, then
    // costs about 160 ns more until a VZEROUPPER instruction resets the mark. .NET has no method for that instruction.
    // The .NET 11 JIT leaves it out before a native math call if the method only clears memory. It also leaves it out
    // before a delegate call, although a delegate made from Math.Exp runs the native code directly. It does add one at
    // the end of a method that uses Vector256, so this method uses Vector256 and must not be inlined. It checks for AVX
    // because Vector256.IsHardwareAccelerated is false without AVX2, and the JIT clears memory with AVX alone.
    // Call it after the last struct or buffer is cleared and before the first sample.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool ClearUpperVectorState(double value) =>
        Avx.IsSupported && Vector256.EqualsAll(Vector256.Create(value), Vector256<double>.Zero);

    private static FloatingPointSummation<double> NewSum() => new(SummationCompensation.KahanBabushkaNeumaier);

    internal static double Midpoint(double a, double b) =>
        double.IsFinite(b - a) ? a + (b - a) * 0.5 : a * 0.5 + b * 0.5;

    private static double HalfWidth(double a, double b) =>
        double.IsFinite(b - a) ? (b - a) * 0.5 : b * 0.5 - a * 0.5;

    internal static int NormalizationExponent(double magnitude) =>
        (magnitude > 1e300 && double.IsFinite(magnitude)) || (magnitude > 0 && magnitude < 1e-280)
            ? Math.ILogB(magnitude) : 0;

    private static void ScaleSamples(Span<double> samples, int exponent)
    {
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = Math.ScaleB(samples[i], -exponent);
        }
    }

    internal static double ScaleByHalfWidth(double a, double b, double value, int exponent)
    {
        // Halving the width can round away a significant bit at subnormal
        // spacing. Apply the factor of one half after forming the product.
        var half = HalfWidth(a, b);
        return double.IsNormal(half) ? RescaleProduct(half, value, exponent)
            : RescaleProduct(b - a, value, exponent - 1);
    }

    private static double RescaleProduct(double width, double value, int exponent)
    {
        if (exponent == 0 || width == 0)
        {
            return width * value;
        }

        var power = Math.ILogB(width);
        return Math.ScaleB(Math.ScaleB(width, -power) * value, power + exponent);
    }
}
