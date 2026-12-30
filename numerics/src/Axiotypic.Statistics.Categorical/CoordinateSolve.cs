// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>Matches a signed or scored column total by changing one coefficient of the log means.</summary>
internal static class CoordinateSolve
{
    internal static bool Adjust(ReadOnlySpan<double> scores, double target, Span<double> logs, CancellationToken cancellationToken)
    {
        var step = FindStep(scores, target, logs, cancellationToken);
        if (!double.IsFinite(step))
            return false;
        for (var i = 0; i < scores.Length; i++)
        {
            logs[i] = Math.FusedMultiplyAdd(step, scores[i], logs[i]);
            if (!double.IsFinite(logs[i]))
                return false;
        }

        return true;
    }

    private static double FindStep(ReadOnlySpan<double> scores, double target, ReadOnlySpan<double> logs,
        CancellationToken cancellationToken)
    {
        var (value, _) = Evaluate(scores, target, logs, 0);
        if (value == 0 || !double.IsFinite(value))
            return value;

        // The log ratio increases with the step. Expand in the direction of the root until its sign changes.
        var end = value > 0 ? -1.0 : 1.0;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (other, _) = Evaluate(scores, target, logs, end);
            if (other == 0)
                return end;
            if (!double.IsFinite(other))
                return double.NaN;
            if ((other > 0) != (value > 0))
                break;
            end *= 2;
            if (!double.IsFinite(end))
                return double.NaN;
        }

        var (lower, upper) = (Math.Min(end, 0), Math.Max(end, 0));
        var step = 0.0;
        var previousError = double.PositiveInfinity;
        for (var iteration = 0; iteration < 128; iteration++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (error, slope) = Evaluate(scores, target, logs, step);
            if (!double.IsFinite(error))
                return double.NaN;
            if (error == 0)
                return step;
            if (error < 0)
                lower = step;
            else
                upper = step;

            // Different steps can give the same rounded log means. Bisect if Newton stops reducing the error.
            var improved = Math.Abs(error) < previousError / 2;
            previousError = Math.Abs(error);
            var next = improved && slope > 0 && double.IsFinite(slope) ? step - (error / slope) : double.NaN;
            if (next == step)
                return step;
            if (!(next > lower && next < upper))
                next = lower + ((upper - lower) / 2);
            if (next == lower || next == upper)
                return next;
            step = next;
        }

        return double.NaN;
    }

    // Move negative terms of Σ xᵢ exp(log μᵢ + xᵢ step) − target to the right. Both sides are positive after
    // the sign checks. The derivative of the log of each side is its weighted average score.
    private static (double Error, double Slope) Evaluate(ReadOnlySpan<double> scores, double target, ReadOnlySpan<double> logs,
        double step)
    {
        var positive = new LogSum();
        var negative = new LogSum();
        if (target > 0)
            negative.Add(Math.Log(target), 0);
        else if (target < 0)
            positive.Add(Math.Log(-target), 0);

        for (var i = 0; i < scores.Length; i++)
        {
            var x = scores[i];
            if (x == 0)
                continue;
            var logWeight = Math.FusedMultiplyAdd(step, x, logs[i]) + Math.Log(Math.Abs(x));
            if (x > 0)
                positive.Add(logWeight, x);
            else
                negative.Add(logWeight, x);
        }

        return (positive.LogRatio(negative), positive.Mean - negative.Mean);
    }

    private struct LogSum
    {
        private double _peak;
        private DoubleDouble _sum;
        private DoubleDouble _weighted;

        internal readonly double Mean => _weighted.High / _sum.High;

        internal readonly double LogRatio(LogSum other) =>
            (_peak - other._peak) + (Math.Log(_sum.High) - Math.Log(other._sum.High));

        internal void Add(double logWeight, double score)
        {
            if (_sum.High == 0 || logWeight > _peak)
            {
                var factor = _sum.High == 0 ? 0 : Math.Exp(_peak - logWeight);
                _sum = (_sum * factor) + 1;
                _weighted = (_weighted * factor) + score;
                _peak = logWeight;
            }
            else
            {
                var weight = Math.Exp(logWeight - _peak);
                _sum += weight;
                _weighted += (DoubleDouble)weight * score;
            }
        }
    }
}
