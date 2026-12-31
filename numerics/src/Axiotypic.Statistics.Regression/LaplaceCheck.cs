// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Integration;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

// Checks the standard deviation s of a Laplace fit against the likelihood without the approximation. The model has one
// deviation u with a standard normal distribution for each group, and the linear predictor of a row is
//
//     offset + x'b + s z u.
//
// The check finds the best coefficients b for s and for a smaller value, and compares the two likelihoods. For a fixed s the
// log likelihood is concave in b, because it is the log of an integral of a log-concave function (Prékopa 1973). So Newton's
// method finds the only peak.
internal sealed class LaplaceCheck
{
    // An estimate is too large if a value this many times smaller is more likely.
    private const double Factor = 1.25;

    // The integrand falls at least as fast as a normal density on both sides of its peak. Beyond this distance, less than 1e-14
    // of the integral is left.
    private const double Range = 8;

    // The probability or the mean of a row changes within a few units of its linear predictor. An interval covers at most this
    // many units, so that the rule can follow each change.
    private const double LongestInterval = 8;

    private const int NodesPerInterval = 12;

    private static readonly GaussLegendreRule s_rule = GaussLegendreRule.Create(NodesPerInterval);

    private readonly RegressionSpec _spec;
    private readonly int[][] _groups;
    private readonly double[] _loadings;
    private readonly double[] _peaks;
    private readonly double[] _eta;
    private readonly double[] _gradient;
    private readonly double[] _information;
    private readonly double[] _groupScore;
    private readonly double[] _groupMean;
    private readonly double[] _groupProducts;
    private readonly List<(double Step, double Weight)> _nodes = [];
    private double[] _logs = [];
    private double[] _scores = [];

    private LaplaceCheck(RegressionSpec spec, FittedGroupEffects effects, double deviation)
    {
        var block = effects.Block;
        _spec = spec;
        var (n, p) = (spec.Response.Count, spec.Design.ColumnCount);
        var codes = block.Groups.Codes.ToArray();
        _groups = [.. Enumerable.Range(0, n).GroupBy(i => codes[i]).Select(rows => rows.ToArray())];
        _loadings = [.. Enumerable.Range(0, n).Select(i => block.Design[i, 0])];
        _peaks = [.. _groups.Select(rows => effects.Modes[codes[rows[0]], 0] / deviation)];
        _eta = new double[n];
        _gradient = new double[p];
        _information = new double[p * p];
        _groupScore = new double[p];
        _groupMean = new double[p];
        _groupProducts = new double[p * p];
    }

    /// <summary>Whether a smaller standard deviation is more likely, or null if the search for the coefficients fails.</summary>
    internal static bool? PrefersSmallerDeviation(MixedModelFit fit)
    {
        var effects = fit.Varying[0];
        var deviation = Math.Sqrt(effects.Covariance[0, 0]);
        if (deviation == 0)
        {
            return false;
        }

        var check = new LaplaceCheck(fit.Specification, effects, deviation);
        var coefficients = fit.Coefficients.AsReadOnlySpan().ToArray();
        return check.Maximize(coefficients, deviation) is { } here && check.Maximize(coefficients, deviation / Factor) is { } smaller
            ? smaller - here > 1e-6 : null;
    }

    // Moves the coefficients to the peak for this standard deviation, and returns the log likelihood there, less a constant.
    private double? Maximize(double[] coefficients, double deviation)
    {
        var p = coefficients.Length;
        var next = new double[p];
        var value = Evaluate(coefficients, deviation);
        for (var iteration = 0; iteration < 100 && double.IsFinite(value); iteration++)
        {
            if (!CholeskyFactorization.TryCreate(new ReadOnlyTensorSpan<double>(_information, [p, p]), out var factor))
            {
                return null;
            }

            var step = factor.Solve(_gradient);
            var slope = PinnedPrimitives.Dot(step, _gradient);
            if (slope < 1e-6)
            {
                // The peak is higher by about half of this.
                return value;
            }

            var length = 1.0;
            while (true)
            {
                PinnedPrimitives.MultiplyAdd(step, length, coefficients, next);
                var other = Evaluate(next, deviation);
                if (other >= value + 1e-4 * length * slope)
                {
                    value = other;
                    next.CopyTo(coefficients, 0);
                    break;
                }

                length /= 2;
                if (length < 1e-9)
                {
                    return null;
                }
            }
        }

        return null;
    }

    // Returns the log likelihood, less a constant. Sets the gradient and the negative of the second derivatives.
    private double Evaluate(double[] coefficients, double deviation)
    {
        var p = coefficients.Length;
        for (var i = 0; i < _eta.Length; i++)
        {
            _eta[i] = _spec.OffsetAt(i) + PinnedPrimitives.Dot(_spec.Design.RowSpan(i), coefficients);
        }

        Array.Clear(_gradient);
        Array.Clear(_information);
        var total = 0.0;
        for (var g = 0; g < _groups.Length; g++)
        {
            total += AddGroup(g, deviation);
            if (!double.IsFinite(total))
            {
                return double.NaN;
            }
        }

        for (var j = 0; j < p; j++)
        {
            for (var k = 0; k < j; k++)
            {
                _information[k * p + j] = _information[j * p + k];
            }
        }

        return total;
    }

    private double AddGroup(int group, double deviation)
    {
        var rows = _groups[group];
        var (peak, width) = FindPeak(rows, deviation, _peaks[group]);
        if (!double.IsFinite(width))
        {
            return double.NaN;
        }

        _peaks[group] = peak;
        PlaceNodes(width, LongestInterval / (deviation * rows.Max(i => Math.Abs(_loadings[i]))));
        var (p, count) = (_gradient.Length, _nodes.Count);
        if (_logs.Length < count || _scores.Length < count * rows.Length)
        {
            _logs = new double[count];
            _scores = new double[count * rows.Length];
        }

        // Every value is relative to the one at the peak, which avoids rounding in large counts.
        var top = -0.5 * peak * peak;
        for (var k = 0; k < count; k++)
        {
            _logs[k] = -_nodes[k].Step * (peak + 0.5 * _nodes[k].Step);
        }

        for (var r = 0; r < rows.Length; r++)
        {
            var i = rows[r];
            var loading = deviation * _loadings[i];
            var center = _eta[i] + loading * peak;
            var atPeak = CountRow.Compare(_spec.Response, i, center).LogLikelihood;
            top += atPeak;
            for (var k = 0; k < count; k++)
            {
                var (score, value) = CountRow.Compare(_spec.Response, i, center + loading * _nodes[k].Step);
                _logs[k] += value - atPeak;
                _scores[r * count + k] = score;
            }
        }

        var sum = 0.0;
        for (var k = 0; k < count; k++)
        {
            _logs[k] = _nodes[k].Weight * Math.Exp(_logs[k]);
            sum += _logs[k];
        }

        // The second derivatives are the variance of the score of the group, less the mean information of its rows.
        Array.Clear(_groupMean);
        Array.Clear(_groupProducts);
        for (var k = 0; k < count; k++)
        {
            var share = _logs[k] / sum;
            if (share == 0)
            {
                // A Poisson mean can overflow at a node that adds nothing to the integral.
                _logs[k] = 0;
                continue;
            }

            _logs[k] = share;
            Array.Clear(_groupScore);
            for (var r = 0; r < rows.Length; r++)
            {
                PinnedPrimitives.MultiplyAdd(_spec.Design.RowSpan(rows[r]), _scores[r * count + k], _groupScore, _groupScore);
            }

            for (var j = 0; j < p; j++)
            {
                _groupMean[j] += share * _groupScore[j];
                for (var l = 0; l <= j; l++)
                {
                    _groupProducts[j * p + l] += share * _groupScore[j] * _groupScore[l];
                }
            }
        }

        for (var r = 0; r < rows.Length; r++)
        {
            var mean = 0.0;
            for (var k = 0; k < count; k++)
            {
                mean += _logs[k] == 0 ? 0 : _logs[k] * Information(rows[r], _scores[r * count + k]);
            }

            var x = _spec.Design.RowSpan(rows[r]);
            for (var j = 0; j < p; j++)
            {
                for (var l = 0; l <= j; l++)
                {
                    _information[j * p + l] += mean * x[j] * x[l];
                }
            }
        }

        for (var j = 0; j < p; j++)
        {
            _gradient[j] += _groupMean[j];
            for (var l = 0; l <= j; l++)
            {
                _information[j * p + l] -= _groupProducts[j * p + l] - _groupMean[j] * _groupMean[l];
            }
        }

        return top + Math.Log(sum);
    }

    // The information of a row about its linear predictor, from its score.
    private double Information(int i, double score)
    {
        if (_spec.Response is PoissonResponse poisson)
        {
            return poisson.Counts[i] - score;
        }

        var binomial = (BinomialResponse)_spec.Response;
        var mean = binomial.Successes[i] - score;
        return mean * (1 - mean / binomial.Trials[i]);
    }

    // The intervals start at the peak, where the integrand is largest, and double in length up to the longest one.
    private void PlaceNodes(double width, double longest)
    {
        _nodes.Clear();
        var length = Math.Min(width, longest);
        for (var start = 0.0; start < Range; start += length, length = Math.Min(2 * length, longest))
        {
            var half = Math.Min(length, Range - start) / 2;
            for (var k = 0; k < NodesPerInterval; k++)
            {
                var step = start + half * (1 + s_rule.Nodes[k]);
                _nodes.Add((step, half * s_rule.Weights[k]));
                _nodes.Add((-step, half * s_rule.Weights[k]));
            }
        }
    }

    // The slope falls by at least one for each unit of u, so the peak is between a point and that point plus its slope.
    private (double Peak, double Width) FindPeak(int[] rows, double deviation, double u)
    {
        var (low, high) = (double.NegativeInfinity, double.PositiveInfinity);
        while (true)
        {
            var slope = -u;
            var curvature = 1.0;
            foreach (var i in rows)
            {
                var loading = deviation * _loadings[i];
                var score = CountRow.Compare(_spec.Response, i, _eta[i] + loading * u).Score;
                slope += loading * score;
                curvature += loading * loading * Information(i, score);
            }

            (low, high) = slope > 0 ? (u, Math.Min(high, u + slope)) : (Math.Max(low, u + slope), u);
            if (double.IsInfinity(high - low) || double.IsNaN(slope))
            {
                // The mean of a Poisson row overflows at the start.
                return (u, double.NaN);
            }

            var width = 1 / Math.Sqrt(curvature);
            var next = u + slope / curvature;
            if (!(next > low && next < high))
            {
                next = low + (high - low) / 2;
            }

            // The peak only places the nodes, so it does not have to be exact.
            if (Math.Abs(next - u) <= 0.01 * width || next == low || next == high)
            {
                return (u, width);
            }

            u = next;
        }
    }
}
