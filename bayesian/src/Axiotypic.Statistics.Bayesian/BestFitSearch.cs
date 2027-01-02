// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.Optimization;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Finds the highest point of a log likelihood and checks that it is a peak.</summary>
/// <remarks>
/// Several searches climb from different points. Newton steps from the best end then measure the curvature. At a peak
/// they shrink to zero. Where the log likelihood only rises toward a limit, each step shrinks the curvature to about 1/e
/// of its value and never arrives. Along a curved ridge without a peak, the standard errors keep changing, or each step
/// repeats the last.
/// </remarks>
internal sealed class BestFitSearch(CompiledModel target, CancellationToken cancellationToken)
{
    // Log likelihoods this close count as equal.
    private const double SameFit = 1e-5;
    // Estimates this close count as equal, in standard errors. Within the same fit, one estimate of the same peak can move by
    // at most the square root of twice the difference in log likelihood, which is 0.0045.
    private const double SamePoint = 0.01;
    // The limit on the reciprocal condition number of the curvature, after scaling its diagonal to one.
    private const double Flat = 1e-7;
    // The longest last step that counts as settled, in standard errors.
    private const double Settled = 1e-4;
    // A step repeats the last one if the two differ by less than this share of the last one.
    private const double Repeated = 0.5;
    // The limit on the relative change of a curvature, or of a standard error, over one Newton step at a peak.
    private const double Fading = 0.05;
    // The factor by which one Newton step changes a curvature that fades. It is e⁻¹ = 0.37 for exp(−h(u)) with any smooth
    // rising h, and from 0.30 to 0.37 for a power of 1/u.
    private const double LeastFade = 0.2, MostFade = 0.6;
    // A search stopped too soon if a parabola with its slope and curvature rises by more than this along a coordinate.
    private const double Unfinished = 1e-6;
    // How often to repeat a search that stopped too soon.
    private const int Repeats = 5;
    // The most Newton steps from the end of a search. Three are usual.
    private const int Steps = 15;

    private readonly int _d = target.CoordinateCount;
    private readonly double[] _workspace = new double[target.WorkspaceLength];
    private readonly double[] _shifted = new double[target.CoordinateCount];

    public BestFitResult Run(IReadOnlyList<double[]> starts)
    {
        var ends = new List<End>();
        var ones = new double[_d];
        Array.Fill(ones, 1);
        foreach (var start in starts)
        {
            if (Search(start, ones) is { } end)
            {
                ends.Add(Refine(end));
            }
        }

        if (ends.Count == 0)
        {
            return new SearchStopped();
        }

        // Check each search that ended as high as the best one. If two are different peaks, neither is the only best fit. A
        // search can also stop on a slope that is nearly level, so ignore one that does not settle if another does.
        var lowest = ends.Min(end => end.Loss);
        var peaks = new List<Peak>();
        foreach (var end in ends.Where(end => end.Loss <= lowest + SameFit).OrderBy(end => end.Loss))
        {
            if (peaks.Exists(known => known.Holds(end.Point)))
            {
                continue;
            }

            var (peak, failure) = Climb(end.Point);
            if (failure.Value is FlatLikelihood)
            {
                return failure;
            }

            if (peak is not null && !peaks.Exists(known => known.Matches(peak)))
            {
                peaks.Add(peak);
            }
        }

        if (peaks.Count == 0)
        {
            return new SearchStopped();
        }

        var agree = ends.Count(end => end.Loss <= peaks[0].Loss + SameFit);
        BestFit[] fits = [.. peaks.Select(peak => new BestFit(peak.Estimates, _d, -peak.Loss, starts.Count, agree))];
        return fits.Length == 1 ? fits[0] : new SeveralBestFits(Array.AsReadOnly(fits));
    }

    // The tolerance of a search is an absolute slope, so whether it stops too soon depends on the units of the data. Repeat a
    // search that did, in units that give the log likelihood a curvature of one along each coordinate.
    private End Refine(End end)
    {
        var slope = new double[_d];
        for (var repeat = 0; repeat < Repeats; repeat++)
        {
            Loss(end.Point, slope);
            var point = (double[])end.Point.Clone();
            var scales = new double[_d];
            var early = false;
            for (var j = 0; j < _d; j++)
            {
                var width = 1 / Math.Sqrt(Math.Abs(Bend(point, j, slope[j])));
                var stopped = 0.5 * Math.Pow(slope[j] * width, 2) is > Unfinished and < double.PositiveInfinity;
                early |= stopped;
                // Along an edge the width grows without limit, and a search in such units would run on.
                scales[j] = stopped ? width : Math.Min(double.IsNaN(width) ? 1 : width, Size(point[j]));
            }

            if (!early || Search(end.Point, scales) is not { } next)
            {
                break;
            }

            end = next;
        }

        return end;
    }

    // A search can run so far toward an edge that no curvature is left to measure. Step back until the log likelihood has
    // fallen by about a millionth. If it does not fall on the way to zero, leave the coordinate where it is.
    private double[] StepBack(double[] end)
    {
        const double Fall = 1e-6;
        var slope = new double[_d];
        var point = (double[])end.Clone();
        var best = Loss(point, slope);
        for (var j = 0; j < _d; j++)
        {
            var from = end[j];
            var size = Size(from);
            if (!(Math.Abs(Bend(point, j, slope[j])) * size * size < Fall))
            {
                continue;
            }

            point[j] = 0;
            double near = 0, far = 1;
            if (!(Loss(point, slope) - best > Fall))
            {
                near = far;
            }

            while (far - near > 1e-3 * far)
            {
                var middle = 0.5 * (near + far);
                point[j] = middle * from;
                if (Loss(point, slope) - best <= Fall)
                {
                    far = middle;
                }
                else
                {
                    near = middle;
                }
            }

            point[j] = far * from;
            best = Loss(point, slope);
        }

        return point;
    }

    private static double Size(double coordinate) => Math.Max(1, Math.Abs(coordinate));

    // The second derivative of the loss along one coordinate, from the slope there and a step to one side.
    private double Bend(double[] point, int j, double slope)
    {
        var center = point[j];
        point[j] = center + (1e-5 * Size(center));
        var step = point[j] - center;
        Loss(point, _shifted);
        point[j] = center;
        return (_shifted[j] - slope) / step;
    }

    private double Loss(ReadOnlySpan<double> point, Span<double> slope)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var value = target.Evaluate(point, slope, _workspace);
        PinnedPrimitives.Negate(slope, slope);
        return -value;
    }

    private End? Search(double[] start, double[] scales)
    {
        var point = new double[_d];
        double Scaled(ReadOnlySpan<double> position, Span<double> slope)
        {
            PinnedPrimitives.Multiply(position, scales, point);
            var value = Loss(point, slope);
            PinnedPrimitives.Multiply(slope, scales, slope);
            return value;
        }

        var from = new double[_d];
        PinnedPrimitives.Divide(start, scales, from);
        var result = Lbfgs.Minimize(Scaled, from);
        if (!double.IsFinite(result.Value))
        {
            return null;
        }

        PinnedPrimitives.Multiply(result.Point.Span, scales, from);
        return new End(from, result.Value);
    }

    // Takes Newton steps until every coordinate settles at a peak or is held at an edge.
    private (Peak? Peak, BestFitResult Failure) Climb(double[] end)
    {
        BestFitResult failure = default;
        var point = StepBack(end);
        var free = Enumerable.Range(0, _d).ToArray();
        // Where a coordinate began to fade, and the direction of its edge.
        var edges = new double?[_d];
        var rises = new bool[_d];
        var deferred = new List<(int Start, int FirstFlat)>();
        // The final loss must not be higher. A move to the edges must not raise it either.
        var most = Loss(end, new double[_d]) + SameFit;
        (Parabola Parabola, double[] Moves, bool[]? Repeating)? before = null;
        for (var step = 0; step < Steps && free.Length > 0; step++)
        {
            if (Newton(point, free, out failure) is not { } parabola)
            {
                if (failure.Value is FlatLikelihood && step == 0)
                {
                    DeferFlatSplits(point, edges, deferred);
                    if (deferred.Count > 0)
                    {
                        free = [.. free.Where(j => edges[j] is null)];
                        continue;
                    }
                }

                return (null, failure);
            }

            var (next, curvature, errors) = (parabola.Next, parabola.Curvature, parabola.Errors);
            // Each move is in standard errors.
            double[] moves = [.. free.Select(j => (next[j] - point[j]) / errors[j])];
            bool[]? repeating = null;
            if (before is { } last && Fades(point, next, free, last.Parabola.Curvature, curvature) is { } fades)
            {
                if (!fades.Contains(true))
                {
                    if (moves.All(move => Math.Abs(move) <= Settled)
                        && free.All(j => Math.Abs((errors[j] / last.Parabola.Errors[j]) - 1) <= Fading))
                    {
                        repeating = FindRepeating(parabola.Slopes, moves, last);
                        if (!repeating.Contains(true))
                        {
                            return Finish(point, errors, parabola);
                        }
                    }
                }
                else
                {
                    for (var i = 0; i < free.Length; i++)
                    {
                        if (fades[i])
                        {
                            edges[free[i]] = point[free[i]];
                            rises[free[i]] = next[free[i]] > point[free[i]];
                        }
                    }

                    var far = MoveOut(point, next, edges);
                    if (!AreIndependent(point, far, free, parabola))
                    {
                        return (null, new FlatLikelihood());
                    }

                    var loss = Loss(point, new double[_d]);
                    most = Math.Min(most, loss + (1e-10 * Size(loss)));
                    point = far;
                    free = [.. free.Where((_, i) => !fades[i])];
                    before = null;
                    continue;
                }
            }

            point = next;
            before = (parabola, moves, repeating);
        }

        return free.Length == 0 ? Finish(point, new double[_d]) : (null, new SearchStopped());

        (Peak?, BestFitResult) Finish(double[] peak, double[] errors, Parabola? shape = null)
        {
            // Only an earlier split at its upper edge leaves nothing for the flat splits to divide.
            foreach (var (start, firstFlat) in deferred)
            {
                if (!rises.AsSpan(start, firstFlat - start).Contains(true))
                {
                    return (null, new FlatLikelihood());
                }
            }

            var loss = Loss(peak, new double[_d]);
            if (!(loss <= most))
            {
                return (null, new SearchStopped());
            }

            var result = new Peak([.. peak.Select((x, j) => edges[j] ?? x)], loss,
                [.. errors.Select((error, j) => edges[j] is null ? error : (double?)null)], rises);
            return (result with { Estimates = Estimates(result, shape) }, default);
        }
    }

    // Which coordinates have repeated their move at every step since the moves became short and the standard errors stayed the
    // same. Near a peak each move is far shorter than the last, until only rounding is left. A curved ridge can rise without end
    // and still have short moves. Each straight move lands beside it, and the slope back to it adds to the curvature. But each
    // move then repeats the last. Rounding can repeat a move too. With many coordinates some do so by chance, but not for long.
    // A move too short to change the slope repeats exactly, so it does not count.
    private static bool[] FindRepeating(double[] slopes, double[] moves,
        (Parabola Parabola, double[] Moves, bool[]? Repeating) last) =>
        [.. moves.Select((move, i) => last.Repeating?[i] != false && slopes[i] != last.Parabola.Slopes[i]
            && Math.Abs(move - last.Moves[i]) < Repeated * Math.Abs(last.Moves[i]))];

    // A count of zero in every remaining category can leave the last splits absent from the likelihood.
    // Hold these coordinates fixed while checking whether the preceding splits take the whole total.
    private void DeferFlatSplits(double[] point, double?[] edges, List<(int Start, int FirstFlat)> deferred)
    {
        var slope = new double[_d];
        Loss(point, slope);
        foreach (var block in target.Parameters)
        {
            if (block.Transform != ParameterTransform.StickBreaking)
            {
                continue;
            }

            var width = block.Length / (block.ProportionGroups?.Count ?? 1);
            for (var start = block.Offset; start < block.Offset + block.Length; start += width)
            {
                var end = start + width;
                var first = end;
                while (first > start + 1 && slope[first - 1] == 0 && Bend(point, first - 1, 0) == 0)
                {
                    first--;
                    edges[first] = point[first];
                }

                if (first < end)
                {
                    deferred.Add((start, first));
                }
            }
        }
    }

    // Whether each free coordinate fades, or null while that is not clear. Compares the curvature with that one step before.
    private bool[]? Fades(double[] point, double[] next, int[] free, double[] before, double[] curvature)
    {
        var slope = new double[_d];
        Loss(point, slope);
        var fades = new bool[free.Length];
        for (var i = 0; i < free.Length; i++)
        {
            var change = curvature[i * (free.Length + 1)] / before[i * (free.Length + 1)];
            fades[i] = change is >= LeastFade and <= MostFade;
            if (!fades[i] && !(Math.Abs(change - 1) <= Fading))
            {
                return null;
            }
        }

        // The parabola at the point shows how much there is left to climb.
        var left = 0.5 * free.Sum(j => slope[j] * (point[j] - next[j]));
        return !fades.Contains(true) || left <= SameFit ? fades : null;
    }

    // What is left between a coordinate and its edge would shift the other estimates. One Newton step is the distance over
    // which the log likelihood fades by a factor of e, so go 20 steps out, or fewer if it is not finite there.
    private double[] MoveOut(double[] point, double[] next, double?[] edges)
    {
        var slope = new double[_d];
        for (var steps = 20.0; steps > 1; steps /= 2)
        {
            double[] far = [.. point.Select((x, j) => edges[j] == x ? x + (steps * (next[j] - x)) : x)];
            if (double.IsFinite(Loss(far, slope)))
            {
                return far;
            }
        }

        return point;
    }

    // Whether each new edge is an edge on its own. With the others at their edges, the log likelihood must stay as high and must
    // still depend on this coordinate. If a line separates all outcomes of a logistic regression, the intercept and the slope
    // grow together without limit. Many directions then fit equally well, so no estimate is best.
    private bool AreIndependent(double[] point, double[] far, int[] free, Parabola parabola)
    {
        var back = (double[])far.Clone();
        var loss = Loss(point, new double[_d]);
        for (var i = 0; i < free.Length; i++)
        {
            var j = free[i];
            if (far[j] == point[j])
            {
                continue;
            }

            back[j] = point[j];
            if (!(Loss(back, _shifted) - loss <= SameFit && Curvature(back, [j], [parabola.Steps[i]])[0]
                > 0.1 * parabola.Curvature[i * (free.Length + 1)]))
            {
                return false;
            }

            back[j] = far[j];
        }

        return true;
    }

    // Goes to the peak of the parabola with the slope and the curvature at a point. Only the free coordinates move.
    private Parabola? Newton(double[] point, int[] free, out BestFitResult failure)
    {
        var k = free.Length;
        var slope = new double[_d];
        Loss(point, slope);
        double[] slopes = [.. free.Select(j => slope[j])];
        double[] steps = [.. free.Select(j => 1e-5 * Size(point[j]))];
        var rough = Curvature(point, free, steps);
        if (Widths(rough, slopes, out failure) is not { } widths)
        {
            return null;
        }

        // A longer step that suits the width of each coordinate has less rounding error. An edge has no width, so shorten the
        // step until two measurements agree.
        steps = [.. free.Select((j, i) => 1e-3 * Math.Min(widths[i], Size(point[j])))];
        var curvature = Curvature(point, free, steps);
        for (var repeat = 0; repeat < Repeats; repeat++)
        {
            var agree = true;
            for (var i = 0; i < k; i++)
            {
                if (!(Math.Abs((rough[i * (k + 1)] / curvature[i * (k + 1)]) - 1) <= 0.01))
                {
                    steps[i] /= 8;
                    agree = false;
                }
            }

            if (agree)
            {
                break;
            }

            rough = curvature;
            curvature = Curvature(point, free, steps);
        }

        widths = Widths(curvature, slopes, out failure);
        if (widths is null)
        {
            return null;
        }

        var scaled = new double[k * k];
        for (var i = 0; i < k; i++)
        {
            for (var j = 0; j < k; j++)
            {
                scaled[(i * k) + j] = curvature[(i * k) + j] * (widths[i] * widths[j]);
            }
        }

        if (!Numerics.VectorKernels.AllFinite(scaled))
        {
            failure = new SearchStopped();
            return null;
        }

        if (!CholeskyFactorization.TryCreate(new ReadOnlyTensorSpan<double>(scaled, [k, k]), out var factor)
            || factor.EstimateReciprocalConditionNumber() < Flat)
        {
            failure = Curves(scaled, k) ? new SearchStopped() : new FlatLikelihood();
            return null;
        }

        var step = new double[k];
        PinnedPrimitives.Multiply(slopes, widths, step);
        factor.SolveLower(step, step);
        factor.SolveLower(step, step, transpose: true);

        var next = (double[])point.Clone();
        var errors = new double[_d];
        var unit = new double[k];
        for (var i = 0; i < k; i++)
        {
            next[free[i]] -= step[i] * widths[i];
            Array.Clear(unit);
            unit[i] = 1;
            factor.SolveLower(unit, unit);
            errors[free[i]] = widths[i] * PinnedPrimitives.Norm<double>(unit);
        }

        return new Parabola(next, slopes, curvature, errors, steps, free, widths, factor);
    }

    // Whether the log likelihood rises clearly in some direction, so that the point is no peak and no plateau either.
    private static bool Curves(double[] scaled, int k)
    {
        for (var i = 0; i < k; i++)
        {
            scaled[i * (k + 1)] += 1e-3;
        }

        return !CholeskyFactorization.TryCreate(new ReadOnlyTensorSpan<double>(scaled, [k, k]), out _);
    }

    // The width of the peak along each coordinate while the others stay fixed.
    private static double[]? Widths(double[] curvature, double[] slopes, out BestFitResult failure)
    {
        failure = default;
        var widths = new double[slopes.Length];
        for (var i = 0; i < widths.Length; i++)
        {
            var bend = curvature[i * (widths.Length + 1)];
            widths[i] = 1 / Math.Sqrt(bend);
            if (!(widths[i] > 0 && double.IsFinite(widths[i])))
            {
                // A straight line that still rises has no peak. It is not flat.
                failure = bend == 0 && Math.Abs(slopes[i]) <= SameFit ? new FlatLikelihood() : new SearchStopped();
                return null;
            }
        }

        return widths;
    }

    // Second derivatives by the free coordinates, from differences of the slopes.
    private double[] Curvature(double[] center, int[] free, double[] steps)
    {
        var k = free.Length;
        var differences = new double[k * k];
        var high = new double[_d];
        var low = new double[_d];
        var point = (double[])center.Clone();
        for (var j = 0; j < k; j++)
        {
            var x = center[free[j]];
            point[free[j]] = x + steps[j];
            var width = point[free[j]];
            Loss(point, high);
            point[free[j]] = x - steps[j];
            width -= point[free[j]];
            Loss(point, low);
            point[free[j]] = x;
            for (var i = 0; i < k; i++)
            {
                // The average of the two halves is symmetric.
                var half = (high[free[i]] - low[free[i]]) / (2 * width);
                differences[(i * k) + j] += half;
                differences[(j * k) + i] += half;
            }
        }

        return differences;
    }

    private BestFitEstimate[] Estimates(Peak peak, Parabola? shape)
    {
        var estimates = new BestFitEstimate[target.Parameters.Sum(p => p.ValueCount)];
        var start = 0;
        foreach (var parameter in target.Parameters)
        {
            if (parameter.Transform == ParameterTransform.StickBreaking)
            {
                EstimateProportions(parameter, peak, shape, estimates.AsSpan(start, parameter.ValueCount));
            }
            else
            {
                for (var element = 0; element < parameter.Length; element++)
                {
                    var j = parameter.Offset + element;
                    estimates[start + element] = Estimate(parameter, element, peak.Point[j], peak.Errors[j], peak.Rises[j]);
                }
            }

            start += parameter.ValueCount;
        }

        return estimates;
    }

    private static void EstimateProportions(ModelParameter block, Peak peak, Parabola? shape, Span<BestFitEstimate> estimates)
    {
        var groups = block.ProportionGroups?.Count ?? 1;
        var width = estimates.Length / groups;
        for (var g = 0; g < groups; g++)
        {
            EstimateGroup(block, peak, shape, estimates.Slice(g * width, width), g);
        }
    }

    private static void EstimateGroup(ModelParameter block, Peak peak, Parabola? shape, Span<BestFitEstimate> estimates, int group)
    {
        var offset = block.Offset + group * (estimates.Length - 1);
        var logits = peak.Point.AsSpan(offset, estimates.Length - 1).ToArray();
        for (var j = 0; j < logits.Length; j++)
        {
            if (peak.Errors[offset + j] is null)
            {
                logits[j] = peak.Rises[offset + j] ? double.PositiveInfinity : double.NegativeInfinity;
            }
        }

        var gradient = new double[logits.Length];
        var remaining = 1.0;
        var whole = true;
        var empty = false;
        for (var i = 0; i < estimates.Length; i++)
        {
            // A finite split can round to one while its complement is still measurable.
            var logit = i == logits.Length ? double.PositiveInfinity : logits[i];
            var fraction = VariableDraws.Logistic(logit);
            var complement = VariableDraws.Logistic(-logit);
            var p = remaining * fraction;
            var name = block.ElementName((group * estimates.Length) + i);
            if (empty || double.IsNegativeInfinity(logit) || (whole && double.IsPositiveInfinity(logit)))
            {
                estimates[i] = new BestFitEstimate(name, p, null, RangePosition.AtEdge);
            }
            else
            {
                // Earlier splits reduce the remaining total. The variance of this share needs their covariances too.
                for (var j = 0; j < i; j++)
                {
                    gradient[j] = -p * VariableDraws.Logistic(logits[j]);
                }

                if (i < logits.Length)
                {
                    gradient[i] = p * complement;
                }

                var error = shape!.StandardError(offset, gradient);
                var near = Math.Min(p, 1 - p) < 1.96 * error;
                estimates[i] = new BestFitEstimate(name, p, error, near ? RangePosition.NearEdge : RangePosition.Inside);
            }

            remaining *= complement;
            empty |= double.IsPositiveInfinity(logit);
            whole &= double.IsNegativeInfinity(logit);
        }
    }

    private static BestFitEstimate Estimate(ModelParameter parameter, int element, double coordinate, double? error, bool rises)
    {
        var name = parameter.ElementName(element);
        var (transform, bounds) = parameter.SupportAt(element);
        var (lower, upper) = transform switch
        {
            ParameterTransform.Log => (0, double.PositiveInfinity),
            ParameterTransform.Logit => (0, 1),
            ParameterTransform.ScaledLogit or ParameterTransform.LowerLog or ParameterTransform.UpperLog => (bounds!.Value.Lower, bounds.Value.Upper),
            _ => (double.NegativeInfinity, double.PositiveInfinity),
        };
        if (error is not { } width)
        {
            return new BestFitEstimate(name, rises ? upper : lower, null, RangePosition.AtEdge);
        }

        // Transform the standard error with the exact slope. Near a bound two neighboring
        // values can round to the same number even when the slope is appreciable.
        var value = VariableDraws.FromCoordinate(coordinate, transform, bounds);
        width *= transform switch
        {
            ParameterTransform.Identity => 1,
            ParameterTransform.Log => value,
            ParameterTransform.LowerLog => Math.Exp(coordinate),
            ParameterTransform.UpperLog => Math.Exp(-coordinate),
            ParameterTransform.Logit => value * VariableDraws.Logistic(-coordinate),
            ParameterTransform.ScaledLogit => bounds!.Value.Derivative(coordinate),
            _ => throw new InvalidOperationException("Unknown support."),
        };
        var near = value - (1.96 * width) < lower || value + (1.96 * width) > upper;
        return new BestFitEstimate(name, value, width, near ? RangePosition.NearEdge : RangePosition.Inside);
    }

    // The parabola with the slope and the curvature at a point. Next is its peak, and Steps are the differences that measured it.
    private sealed record Parabola(double[] Next, double[] Slopes, double[] Curvature, double[] Errors, double[] Steps,
        int[] Free, double[] Widths, CholeskyFactorization Factor)
    {
        // The inverse curvature is the covariance. Apply its square root to the gradient on the free coordinates.
        internal double StandardError(int offset, double[] gradient)
        {
            var scaled = new double[Free.Length];
            for (var i = 0; i < Free.Length; i++)
            {
                var j = Free[i] - offset;
                if (j >= 0 && j < gradient.Length)
                {
                    scaled[i] = Widths[i] * gradient[j];
                }
            }

            Factor.SolveLower(scaled, scaled);
            return PinnedPrimitives.Norm<double>(scaled);
        }
    }

    private sealed record End(double[] Point, double Loss);

    // A coordinate at an edge has no standard error. Its point is where it began to fade, and Rises says whether the edge is
    // the upper one.
    private sealed record Peak(double[] Point, double Loss, double?[] Errors, bool[] Rises)
    {
        internal BestFitEstimate[] Estimates { get; init; } = [];

        // Whether a point is this peak. Along a coordinate at an edge, any point farther out counts.
        public bool Holds(double[] point)
        {
            for (var j = 0; j < point.Length; j++)
            {
                var distance = point[j] - Point[j];
                if (Errors[j] is { } error ? !(Math.Abs(distance) <= SamePoint * error) : (Rises[j] ? distance : -distance) < -5)
                {
                    return false;
                }
            }

            return true;
        }

        public bool Matches(Peak other)
        {
            for (var j = 0; j < Point.Length; j++)
            {
                if (Errors[j] is { } error
                    ? other.Errors[j] is null || !(Math.Abs(other.Point[j] - Point[j]) <= SamePoint * error)
                    : other.Errors[j] is not null || other.Rises[j] != Rises[j])
                {
                    return false;
                }
            }

            return true;
        }
    }
}
