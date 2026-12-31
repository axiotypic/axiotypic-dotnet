// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.InteropServices;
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

    // The number of nodes grows with the change of the linear predictor over the range. The check gives no answer if a group needs
    // more nodes than this, or if all rows together need more evaluations than the larger of the two other limits.
    private const int MostNodes = 100_000;
    private const long MostEvaluations = 10_000_000;
    private const long MostEvaluationsPerRow = 1000;

    // A node with a smaller share of the integral cannot change the derivatives.
    private const double SmallestShare = 1e-20;

    private static readonly GaussLegendreRule s_rule = GaussLegendreRule.Create(NodesPerInterval);

    private readonly RegressionSpec _spec;
    private readonly int[][] _groups;
    private readonly double[] _loadings;
    private readonly double[] _columns;
    private readonly double[] _peaks;
    private readonly double[] _eta;
    private readonly double[] _gradient;
    private readonly double[] _information;
    private readonly double[] _groupMean;
    private readonly List<(double Step, double Weight)> _nodes = [];
    private double[] _logs = [];
    private double[] _rowScores = [];
    private double[] _groupScores = [];
    private long _evaluations;

    // The population design has orthonormal columns, so the units and the location of a predictor do not matter.
    private LaplaceCheck(RegressionSpec spec, PopulationColumns population, FittedGroupEffects effects, double deviation)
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
        _columns = new double[n * p];
        for (var j = 0; j < p; j++)
        {
            var column = population[j];
            for (var i = 0; i < n; i++)
            {
                _columns[i * p + j] = column[i];
            }
        }

        _groupMean = new double[p];
    }

    /// <summary>Whether a smaller standard deviation is more likely, or null if the search for the coefficients fails or needs too much
    /// work.</summary>
    internal static bool? PrefersSmallerDeviation(MixedModelFit fit)
    {
        var effects = fit.Varying[0];

        // The variance can underflow where the standard deviation does not.
        var deviation = Math.Abs(fit.Factors[0]);
        if (deviation == 0)
        {
            return false;
        }

        var population = new PopulationColumns(fit.Specification.Design, dimension: 0);
        var check = new LaplaceCheck(fit.Specification, population, effects, deviation);
        var coefficients = population.Rotate(fit.Coefficients.AsReadOnlySpan());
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
            if (_information.AsSpan().ContainsAnyExceptInRange(double.MinValue, double.MaxValue)
                || !CholeskyFactorization.TryCreate(new ReadOnlyTensorSpan<double>(_information, [p, p]), out var factor))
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
            _eta[i] = _spec.OffsetAt(i) + PinnedPrimitives.Dot(Columns(i), coefficients);
        }

        Array.Clear(_gradient);
        Array.Clear(_information);
        _evaluations = 0;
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
        var p = _gradient.Length;
        if (!PlaceNodes(width, LongestInterval / (deviation * rows.Max(i => Math.Abs(_loadings[i]))))
            || (_evaluations += (long)_nodes.Count * rows.Length) > Math.Max(MostEvaluations, MostEvaluationsPerRow * _eta.Length))
        {
            return double.NaN;
        }

        var count = _nodes.Count;
        if (_logs.Length < count)
        {
            _logs = new double[count];
            _rowScores = new double[count];
            _groupScores = new double[count * p];
        }

        // Every value is relative to the one at the peak, and the peak is relative to a model with a parameter for each row. So
        // large counts leave no large constant, which could hide the difference between two likelihoods.
        var top = -0.5 * peak * peak;
        for (var k = 0; k < count; k++)
        {
            _logs[k] = -_nodes[k].Step * (peak + 0.5 * _nodes[k].Step);
        }

        foreach (var i in rows)
        {
            var loading = deviation * _loadings[i];
            var center = _eta[i] + loading * peak;
            top -= 0.5 * CountRow.Evaluate(_spec.Response, i, center).Deviance;
            AddLogLikelihoods(i, center, loading, count);
        }

        var sum = 0.0;
        for (var k = 0; k < count; k++)
        {
            _logs[k] = _nodes[k].Weight * Math.Exp(_logs[k]);
            sum += _logs[k];
        }

        // Keep the share of each node that matters. A Poisson mean can overflow at the others.
        var kept = 0;
        for (var k = 0; k < count; k++)
        {
            var share = _logs[k] / sum;
            if (share > SmallestShare)
            {
                (_logs[kept], _nodes[kept]) = (share, _nodes[k]);
                kept++;
            }
        }

        // The second derivatives are the variance of the score of the group, less the mean information of its rows.
        Array.Clear(_groupScores, 0, kept * p);
        foreach (var i in rows)
        {
            var x = Columns(i);
            var loading = deviation * _loadings[i];
            var mean = AddScores(i, _eta[i] + loading * peak, loading, kept);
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
            var scores = _groupScores.AsSpan(j * kept, kept);
            var weighted = _rowScores.AsSpan(0, kept);
            PinnedPrimitives.Multiply<double>(scores, _logs.AsSpan(0, kept), weighted);
            _groupMean[j] = PinnedPrimitives.Sum<double>(weighted);
            _gradient[j] += _groupMean[j];
            for (var l = 0; l <= j; l++)
            {
                _information[j * p + l] -= PinnedPrimitives.Dot<double>(weighted, _groupScores.AsSpan(l * kept, kept)) - _groupMean[j] * _groupMean[l];
            }
        }

        return top + Math.Log(sum);
    }

    private void AddLogLikelihoods(int row, double center, double loading, int count)
    {
        var response = _spec.Response;
        var nodes = CollectionsMarshal.AsSpan(_nodes)[..count];
        var logs = _logs.AsSpan(0, count);
        var atPeak = Compare(response, row, center).LogLikelihood;
        for (var k = 0; k < nodes.Length; k++)
        {
            logs[k] += Compare(response, row, center + loading * nodes[k].Step).LogLikelihood - atPeak;
        }
    }

    // Adds the scores of the row at each node to those of the group. Returns the mean information of the row.
    private double AddScores(int row, double center, double loading, int count)
    {
        var response = _spec.Response;
        var nodes = CollectionsMarshal.AsSpan(_nodes)[..count];
        var shares = _logs.AsSpan(0, count);
        var scores = _rowScores.AsSpan(0, count);
        var mean = 0.0;
        for (var k = 0; k < nodes.Length; k++)
        {
            scores[k] = Compare(response, row, center + loading * nodes[k].Step).Score;
            mean += shares[k] * Information(row, scores[k]);
        }

        var x = Columns(row);
        for (var j = 0; j < x.Length; j++)
        {
            var sum = _groupScores.AsSpan(j * count, count);
            PinnedPrimitives.MultiplyAdd<double>(scores, x[j], sum, sum);
        }

        return mean;
    }

    private ReadOnlySpan<double> Columns(int row) => _columns.AsSpan(row * _gradient.Length, _gradient.Length);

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

    // The intervals start at the peak, where the integrand is largest, and double in length up to the longest one. Returns false if
    // they need too many nodes.
    private bool PlaceNodes(double width, double longest)
    {
        _nodes.Clear();
        if (2 * NodesPerInterval * Range / longest > MostNodes)
        {
            return false;
        }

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

        return true;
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
                var score = Compare(_spec.Response, i, _eta[i] + loading * u).Score;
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

    // The score and the row log likelihood, less a constant. For Poisson counts the constant differs from that of
    // CountRow.LogKernel. Use this only to compare values of eta. It costs much less than CountRow.Evaluate.
    private static (double Score, double LogLikelihood) Compare(Response response, int index, double eta)
    {
        if (response is PoissonResponse poisson)
        {
            var count = poisson.Counts[index];
            var mean = Math.Exp(eta);
            return (count - mean, count * eta - mean);
        }

        var binomial = (BinomialResponse)response;
        var (p, q, logP, logQ) = CountRow.Probabilities(eta);
        var y = binomial.Successes[index];
        var failures = binomial.Trials[index] - y;
        return (y * q - failures * p, y * logP + failures * logQ);
    }
}
