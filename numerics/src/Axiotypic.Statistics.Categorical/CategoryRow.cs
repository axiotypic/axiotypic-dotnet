// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Categorical;

// Per-profile workspace for both the likelihood and prediction.
internal sealed class CategoryRow(CategoryDesign model)
{
    private readonly double[] _basis = new double[model.Classes * model.Rank];
    private readonly double[] _center = new double[model.Rank];
    private readonly double[] _work = new double[model.Rank];
    private readonly double[] _gaps = new double[model.Classes];
    private readonly double[] _gapSlopes = new double[model.Classes];
    private readonly double[] _logFactors = new double[model.Classes];
    private int _largest;

    internal double[] Eta { get; } = new double[model.Classes];
    internal double[] LogMass { get; } = new double[model.Classes];

    private ReadOnlySpan<double> Block(int category) => _basis.AsSpan(category * model.Rank, model.Rank);

    // Bound the rounding in this logit's dot product. An unrelated large row
    // must never obscure a small change in the opposite direction.
    internal double DirectionError(int category, ReadOnlySpan<double> delta) => DotError(Block(category), delta);

    private static double DotError(ReadOnlySpan<double> row, ReadOnlySpan<double> coefficients)
    {
        var magnitude = 0.0;
        for (var j = 0; j < row.Length; j++)
            magnitude += Math.Abs(row[j] * coefficients[j]);
        return 32 * row.Length * (double.BitIncrement(1) - 1) * magnitude;
    }

    internal void LinearPredictors(ReadOnlySpan<double> row, ReadOnlySpan<double> coefficients)
    {
        model.Fill(row, _basis);
        for (var i = 0; i < Eta.Length; i++)
            Eta[i] = PinnedPrimitives.Dot(Block(i), coefficients);
    }

    // Difference the design rows first. Shared slopes cancel even if the
    // common predictor is too large to retain either threshold.
    private ReadOnlySpan<double> GapRow(int cut)
    {
        PinnedPrimitives.Subtract(Block(cut), Block(cut - 1), _work);
        return _work;
    }

    internal bool GapsConverged(ReadOnlySpan<double> row, ReadOnlySpan<double> beta, ReadOnlySpan<double> delta,
        ReadOnlySpan<int> counts, double tolerance)
    {
        model.Fill(row, _basis);
        for (var cut = 1; cut < Eta.Length - 1; cut++)
        {
            var contrast = GapRow(cut);
            var gap = PinnedPrimitives.Dot(contrast, beta);
            var change = Math.Abs(PinnedPrimitives.Dot(contrast, delta));
            var error = DotError(contrast, beta);
            // Leave room for the remaining Newton step and its rounding error.
            if (!(gap > 2 * change + error))
                return false;
            // For a narrow interval the mass is proportional to its width. A tiny
            // absolute step can still change an observed count by several percent.
            if (!counts.IsEmpty && counts[cut] > 0 && change > tolerance * gap + error)
                return false;
        }
        return true;
    }

    internal bool Evaluate(ReadOnlySpan<double> row, ReadOnlySpan<double> coefficients)
    {
        LinearPredictors(row, coefficients);
        foreach (var value in Eta)
            if (!double.IsFinite(value))
                return false;
        if (!model.Cumulative)
        {
            _largest = LogSoftmax(Eta, LogMass);
            return true;
        }

        for (var i = 0; i < Eta.Length; i++)
        {
            // F(u) - F(l) = F(u) F(-l) (1 - exp(l - u)). Subtracting rounded CDFs
            // would lose an entire category when both endpoints are in the same tail.
            var gap = i == 0 || i == Eta.Length - 1
                ? double.PositiveInfinity
                : PinnedPrimitives.Dot(GapRow(i), coefficients);
            if (!(gap > 0))
                return false;
            _gaps[i] = gap;
            var lower = i == 0 ? double.NegativeInfinity : Eta[i - 1];
            var upper = i == Eta.Length - 1 ? double.PositiveInfinity : Eta[i];
            // Compute 1 - exp(-gap) without cancellation for narrow intervals.
            // Reuse the same value for the log mass and its derivative.
            var decay = Math.Exp(-gap);
            var width = gap < 1 ? 2 * Math.Sinh(0.5 * gap) * Math.Exp(-0.5 * gap) : 1 - decay;
            _gapSlopes[i] = decay / width;
            // Retain the bounded terms separately for contrasts in the same tail.
            _logFactors[i] = Math.Log(width)
                - double.LogP1(Math.Exp(-Math.Abs(lower))) - double.LogP1(Math.Exp(-Math.Abs(upper)));
            LogMass[i] = Math.Min(0, upper) - Math.Max(0, lower) + _logFactors[i];
        }
        return true;
    }

    internal static int LogSoftmax(ReadOnlySpan<double> logits, Span<double> result)
    {
        var largest = TensorPrimitives.IndexOfMax(logits);
        var max = logits[largest];
        var others = 0.0;
        for (var i = 0; i < logits.Length; i++)
            if (i != largest)
                others += Math.Exp(logits[i] - max);
        var normalizer = double.LogP1(others);
        for (var i = 0; i < logits.Length; i++)
            result[i] = (logits[i] - max) - normalizer;
        return largest;
    }

    private static double LogSigmoid(double x) => Math.Min(0, x) - double.LogP1(Math.Exp(-Math.Abs(x)));

    private static double Sigmoid(double x) => Math.Exp(LogSigmoid(x));

    internal void AddDerivatives(ReadOnlySpan<int> counts, int trials, Span<double> score, Span<double> information)
    {
        if (model.Cumulative)
        {
            for (var i = 0; i < Eta.Length - 1; i++)
            {
                var p = Sigmoid(Eta[i]);
                var q = Sigmoid(-Eta[i]);
                Add(Block(i), counts[i] * q - counts[i + 1] * p, (counts[i] + counts[i + 1]) * p * q, score, information);
                if (i > 0 && counts[i] != 0)
                {
                    // The only coupling between neighboring cuts is log(1 - exp(-gap)).
                    var slope = _gapSlopes[i];
                    Add(GapRow(i), counts[i] * slope, counts[i] * slope * (1 + slope), score, information);
                }
            }
            return;
        }

        // Center at the most probable class first. Both the score and the information
        // are invariant to this shift, even when its probability rounds to one.
        Array.Clear(_center);
        for (var i = 0; i < Eta.Length; i++)
        {
            if (i == _largest)
                continue;
            var p = Math.Exp(LogMass[i]);
            PinnedPrimitives.Subtract(Block(i), Block(_largest), _work);
            for (var j = 0; j < score.Length; j++)
            {
                score[j] += (counts[i] - trials * p) * _work[j];
                _center[j] += p * _work[j];
            }
        }
        for (var i = 0; i < Eta.Length; i++)
        {
            PinnedPrimitives.Subtract(Block(i), Block(_largest), _work);
            PinnedPrimitives.Subtract(_work, _center, _work);
            Add(_work, 0, trials * Math.Exp(LogMass[i]), score, information);
        }
    }

    private static void Add(ReadOnlySpan<double> row, double residual, double weight, Span<double> score, Span<double> information)
    {
        for (var j = 0; j < row.Length; j++)
        {
            if (row[j] == 0)
                continue;
            score[j] += residual * row[j];
            var factor = weight * row[j];
            for (var h = 0; h <= j; h++)
                information[j * row.Length + h] += factor * row[h];
        }
    }

    internal double Contrast(int first, int second, Span<double> gradient)
    {
        if (!model.Cumulative)
        {
            PinnedPrimitives.Subtract(Block(first), Block(second), gradient);
            return Eta[first] - Eta[second];
        }
        gradient.Clear();
        AddLogGradient(first, 1, gradient);
        AddLogGradient(second, -1, gradient);
        return first <= second ? OrderedContrast(first, second) : -OrderedContrast(second, first);
    }

    private double OrderedContrast(int first, int second)
    {
        // When two masses vanish together, difference their leading linear
        // terms by summing gaps. The rounded log masses can be identical.
        var difference = _logFactors[first] - _logFactors[second];
        if (second < Eta.Length - 1 && Eta[second] <= 0)
            return difference - PinnedPrimitives.Sum(_gaps.AsSpan(first + 1, second - first));
        if (first > 0 && Eta[first - 1] >= 0)
            return difference + PinnedPrimitives.Sum(_gaps.AsSpan(first, second - first));
        return LogMass[first] - LogMass[second];
    }

    private void AddLogGradient(int category, double sign, Span<double> gradient)
    {
        var upper = category < Eta.Length - 1;
        var lower = category > 0;
        var slope = _gapSlopes[category];
        var upperWeight = upper ? Sigmoid(-Eta[category]) : 0;
        var lowerWeight = lower ? Sigmoid(Eta[category - 1]) : 0;
        for (var j = 0; j < gradient.Length; j++)
        {
            var u = upper ? Block(category)[j] : 0;
            var l = lower ? Block(category - 1)[j] : 0;
            gradient[j] += sign * (upperWeight * u - lowerWeight * l + slope * (u - l));
        }
    }
}
