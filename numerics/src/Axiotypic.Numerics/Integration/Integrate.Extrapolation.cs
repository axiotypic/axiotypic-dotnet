// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Integration;

public static partial class Integrate
{
    // The number of times the epsilon algorithm runs over the sums. Each pass removes one more term of the error.
    private const int ExtrapolationPasses = 5;

    // The number of terms that a prediction needs if doubles are too coarse to split the end panel again.
    private const int ShortSeries = 6;

    // The number of terms that it needs if they are not. The solver then knows less about what lies beyond the last one.
    // Each term halves the distance from the point, so this many reach about 1e-60 of the range.
    private const int LongSeries = 200;

    // The first estimates of the two halves of a split, the point between them and the origin of the panel it divided.
    private readonly record struct Split(double Lower, double Upper, double Middle, int Parent);

    // Estimates the integral next to a point where the integrand is infinite, when the panel there cannot be split again.
    // Repeated splits toward the point leave a series of outer halves, each half as wide as the last.
    // Next to a power or a logarithm of the distance, their integrals shrink in a regular way, so Wynn's epsilon algorithm
    // can predict the sum of those that are missing. See https://doi.org/10.2307/2002183.
    //
    // QUADPACK does this as soon as a few estimates agree (https://www.netlib.org/quadpack/dqagse.f). An integrand such as
    // 1/sqrt(x + 1e-8) on [0, 1] changes its shape after that, so the early answer is wrong. This method runs only if the
    // solver would otherwise stop, and checks the prediction against every later term.
    //
    // Returns a panel that covers the end panel and the outer halves beside it, or null if no prediction is reliable.
    private static Panel? Extrapolate(List<Split> splits, Panel end, int fewest)
    {
        var segment = end.Segment;
        var side = end.Origin & 1;
        var count = 0;
        for (var i = end.Origin; i >= 0 && (i & 1) == side; i = splits[i >> 1].Parent)
        {
            count++;
        }

        // A prediction needs three sums, and its error needs the three predictions before it.
        if (count < fewest)
        {
            return null;
        }

        // Use only the outer halves. The end panel has a node so close to the point that rounding x changes its estimate
        // too much. Count the sums back from the last term, so that the limit is the integral over the end panel and
        // loses no digits to the terms before it.
        var point = side == 0 ? segment.A : segment.B;
        var terms = new double[count];
        var widths = new double[count];
        var sums = new double[count];
        var sum = 0.0;
        for (int i = end.Origin, k = count - 1; k >= 0; k--)
        {
            var split = splits[i >> 1];
            terms[k] = side == 0 ? split.Upper : split.Lower;
            widths[k] = Math.Abs(split.Middle - point);
            sums[k] = -sum;
            sum += terms[k];
            i = split.Parent;
        }

        var rounding = segment.Rounding(point);

        // Row k % 4 holds the predictions that end at term k, with the intermediate values between them.
        const int Width = 2 * ExtrapolationPasses + 1;
        Span<double> rows = stackalloc double[4 * Width];
        rows.Fill(double.NaN);
        var (error, limit, simple, last) = (double.PositiveInfinity, double.NaN, double.NaN, 0);
        var early = double.NaN;
        for (var k = 1; k < count; k++)
        {
            if (k == count / 4)
            {
                early = limit;
            }

            var ratio = terms[k] / terms[k - 1];
            var row = rows.Slice(k % 4 * Width, Width);
            var previous = rows.Slice((k + 3) % 4 * Width, Width);
            row[0] = sums[k];
            if (ratio is > 0 and < 1)
            {
                // The split points are rounded too, so an outer half can be slightly more or less than half as wide as the
                // one before. Correct the sum for the difference, with the value there of the power of the distance that
                // the two terms imply.
                row[0] += terms[k] / widths[k] * -Math.Log2(ratio) * ratio / (1 - ratio) *
                    (widths[k] - Math.ScaleB(widths[0], -k));
            }

            for (var j = 1; j < Width; j++)
            {
                row[j] = (j == 1 ? 0 : previous[j - 2]) + 1 / (row[j - 1] - previous[j - 1]);
            }

            // If the terms do not shrink, the integral diverges.
            if (!(Math.Abs(ratio) < 1))
            {
                continue;
            }

            var second = rows.Slice((k + 2) % 4 * Width, Width);
            var third = rows.Slice((k + 1) % 4 * Width, Width);
            for (var j = 2; j < Width; j += 2)
            {
                // The changes from the three predictions before, as in QUADPACK, and the effect of rounding x. The slower
                // the terms shrink, the more an error in one of them moves the limit.
                var change = Math.Abs(row[j] - previous[j]) + Math.Abs(previous[j] - second[j]) +
                    Math.Abs(second[j] - third[j]);
                var estimate = (change + Math.Abs(terms[k]) * rounding / widths[k]) / (1 - Math.Abs(ratio));
                if (estimate < error)
                {
                    (error, limit, simple, last) = (estimate, row[j], row[2], k);
                }
            }
        }

        if (!double.IsFinite(error))
        {
            return null;
        }

        if (fewest == LongSeries)
        {
            // Next to 1/(x log(x)^2), the terms shrink more and more slowly. The predictions then creep toward the limit, and
            // successive ones differ by much less than their error. Those far apart in the series show it. In a long series,
            // a few successive ones can also agree by chance far better than rounding allows.
            error = Math.Max(error, Math.Abs(limit - early));
        }

        // If the terms go on shrinking at the same ratio r, those after any later term add up to r / (1 - r) times it.
        // Compare that with the prediction. Allow for the error that the same calculation has at the last term used, and for
        // rounding, which matters more as the distance from the point shrinks.
        var factor = 1 / (1 - terms[last] / terms[last - 1]);
        for (var k = last + 1; k < count; k++)
        {
            var difference = Math.Abs(limit - sums[k] - terms[k] * (factor - 1));
            var allowance = Math.Abs(terms[k]) * factor * 8 * (rounding / widths[k] + DoubleConstants.MachineEpsilon);
            if (!(difference <= error + Math.Abs(simple - limit) + allowance))
            {
                return null;
            }
        }

        // Rounding x also affects the outer halves after the last term used, so replace them as well.
        var origin = end.Origin;
        for (var k = count - 1; k > last; k--)
        {
            origin = splits[origin >> 1].Parent;
        }

        var middle = splits[origin >> 1].Middle;
        var value = limit - sums[last];
        error = Math.Max(error, 50 * DoubleConstants.MachineEpsilon * Math.Abs(value));
        return double.IsFinite(value) && error < end.Error
            ? new(side == 0 ? segment with { B = middle } : segment with { A = middle }, value, error)
            : null;
    }

    // Extrapolates one of the panels that are too narrow to split, and puts the result in place of the panels that it
    // covers. Tries the largest error first. Counts the panels that are still too narrow, and adds up their errors.
    private static bool TryExtrapolate(List<Split> splits, ref PriorityQueue<Panel, double> queue, out int narrow,
        out double narrowError)
    {
        var ends = SetAside(queue).OrderByDescending(end => end.Error).ToList();
        foreach (var end in ends)
        {
            // The end at infinity runs out of doubles only when x overflows, not because they are too coarse.
            if (end.Segment.FromInfinity || Extrapolate(splits, end, ShortSeries) is not { } wider)
            {
                continue;
            }

            queue = Replace(queue, wider);
            ends.RemoveAll(other => wider.Segment.Covers(other.Segment));
            ends.Add(wider);
            narrow = ends.Count;
            narrowError = ends.Sum(other => other.Error);
            return true;
        }

        narrow = ends.Count;
        narrowError = ends.Sum(end => end.Error);
        return false;
    }

    // Does the same when the solver would otherwise stop, although doubles are still fine enough for more splits beside the
    // point. It needs a longer series, and changes nothing unless the panels that it sets aside meet the tolerance. If a
    // panel failed to split, it tries only that one.
    private static bool TryExtrapolateBeforeStopping(List<Split> splits, ref PriorityQueue<Panel, double> queue,
        Panel? failed, IntegrationOptions options, ref int narrow, ref double narrowError)
    {
        var ends = failed is { } only ? [only] : queue.UnorderedItems.Select(item => item.Element).ToArray();
        foreach (var end in ends.OrderByDescending(end => end.Error))
        {
            if (Extrapolate(splits, end, LongSeries) is not { } wider)
            {
                continue;
            }

            var next = Replace(queue, wider);
            var left = Tolerance(options, AddPanels(next).Total.GetSum()) - SetAside(next).Sum(panel => panel.Error);
            if (!(left >= 0))
            {
                continue;
            }

            // The outer halves usually need no more splits. Merge them into the new panel, to leave room for splits elsewhere.
            // Together, they can use up to half of the tolerance that is left.
            var largest = left / 2 / options.MaxIntervals;
            var atLower = (end.Origin & 1) == 0;
            foreach (var panel in next.UnorderedItems.Where(item => !double.IsPositiveInfinity(item.Priority))
                .Select(item => item.Element).OrderBy(panel => atLower ? panel.Segment.A : -panel.Segment.B))
            {
                var (inner, outer) = (wider.Segment, panel.Segment);
                var both = atLower ? inner with { B = outer.B } : inner with { A = outer.A };
                if (!both.Covers(outer) || (atLower ? outer.A < inner.B : outer.B > inner.A))
                {
                    continue;
                }

                if (panel.Error > largest || (atLower ? outer.A != inner.B : outer.B != inner.A))
                {
                    break;
                }

                wider = new(both, wider.Value + panel.Value, wider.Error + panel.Error);
            }

            queue = Replace(next, wider);
            var aside = SetAside(queue);
            narrow = aside.Count;
            narrowError = aside.Sum(panel => panel.Error);
            return true;
        }

        return false;
    }

    // Puts a panel in place of those that it covers, and after all those that can be split.
    private static PriorityQueue<Panel, double> Replace(PriorityQueue<Panel, double> queue, Panel wider)
    {
        var kept = new PriorityQueue<Panel, double>(
            queue.UnorderedItems.Where(item => !wider.Segment.Covers(item.Element.Segment)));
        kept.Enqueue(wider, double.PositiveInfinity);
        return kept;
    }

    // The panels at the back of the queue, which are not split again.
    private static List<Panel> SetAside(PriorityQueue<Panel, double> queue) =>
        [.. queue.UnorderedItems.Where(item => double.IsPositiveInfinity(item.Priority)).Select(item => item.Element)];
}
