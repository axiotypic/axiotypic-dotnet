// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Integration;

public static partial class Integrate
{
    // The number of times the epsilon algorithm runs over the sums. Each pass removes one more term of the error.
    private const int ExtrapolationPasses = 5;

    // The first estimates of the two halves of a split, the point between them and the origin of the panel it divided.
    private readonly record struct Split(double Lower, double Upper, double Middle, int Parent);

    // Estimates the integral next to a point where the integrand is infinite, when doubles are too coarse to split the
    // panel there again. Repeated splits toward the point leave a series of outer halves, each half as wide as the last.
    // Next to a power or a logarithm of the distance, their integrals shrink in a regular way, so Wynn's epsilon algorithm
    // can predict the sum of those that are missing. See https://doi.org/10.2307/2002183.
    //
    // QUADPACK does this as soon as a few estimates agree (https://www.netlib.org/quadpack/dqagse.f). An integrand such as
    // 1/sqrt(x + 1e-8) on [0, 1] changes its shape after that, so the early answer is wrong. This method runs only after
    // the last possible split, and checks the prediction against every later term.
    //
    // Returns a panel that covers the end panel and the outer halves beside it, or null if no prediction is reliable.
    private static Panel? Extrapolate(List<Split> splits, Panel end)
    {
        var segment = end.Segment;
        var side = end.Origin & 1;
        var count = 0;
        for (var i = end.Origin; i >= 0 && (i & 1) == side; i = splits[i >> 1].Parent)
        {
            count++;
        }

        // A prediction needs three sums, and its error needs the three predictions before it. The end at infinity runs out
        // of doubles only when x overflows, not because they are too coarse.
        if (count < 6 || segment.FromInfinity)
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

        // The most that rounding can move x near the point.
        var nearest = Math.Abs(segment.Tail == 0 ? point : segment.Anchor);
        var rounding = 0.5 * (Math.BitIncrement(nearest) - nearest);

        // Row k % 4 holds the predictions that end at term k, with the intermediate values between them.
        const int Width = 2 * ExtrapolationPasses + 1;
        Span<double> rows = stackalloc double[4 * Width];
        rows.Fill(double.NaN);
        var (error, limit, simple, last) = (double.PositiveInfinity, double.NaN, double.NaN, 0);
        for (var k = 1; k < count; k++)
        {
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
        // These panels are at the back of the queue.
        var ends = queue.UnorderedItems.Where(item => double.IsPositiveInfinity(item.Priority))
            .Select(item => item.Element).OrderByDescending(end => end.Error).ToList();
        foreach (var end in ends)
        {
            if (Extrapolate(splits, end) is not { } wider)
            {
                continue;
            }

            var kept = new PriorityQueue<Panel, double>(
                queue.UnorderedItems.Where(item => !wider.Segment.Covers(item.Element.Segment)));
            kept.Enqueue(wider, double.PositiveInfinity);
            queue = kept;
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
}
