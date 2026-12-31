// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Numerics.Integration;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

// Integrates the count likelihood of each group over one Gaussian effect by adaptive Gauss-Hermite quadrature. See Liu and
// Pierce (1994), https://doi.org/10.1093/biomet/81.3.624, and Pinheiro and Bates (1995),
// https://doi.org/10.1080/10618600.1995.10474663.
//
// For one group, let g(u) be the negative log of the density of u and the responses together, m its minimum, H = g''(m) and
// s = 1 / sqrt(H). With nodes x and weights w for a standard normal, the negative log of the integral is
//
//     g(m) + log(H) / 2 - log(sum of w exp(x^2 / 2 - g(m + s x) + g(m))).
//
// The first two terms are the Laplace approximation, and one node at zero makes the last term zero.
internal sealed class GroupQuadrature
{
    private readonly Response _response;
    private readonly double[] _nodes;
    private readonly double[] _weights;
    private readonly double[] _loadings;
    private readonly int[][] _rows;
    private readonly MixedDesign _design;
    private readonly double[] _movement;
    private readonly double[] _scale;
    private readonly double[] _scores;
    private readonly double[] _losses;
    private readonly double[] _slopes;

    internal GroupQuadrature(Response response, MixedDesign design, int order)
    {
        _response = response;
        _design = design;
        var rule = GaussHermiteRule.Create(order);
        _nodes = rule.Nodes.ToArray();
        _weights = rule.Weights.ToArray();
        for (var k = 0; k < order; k++)
        {
            _weights[k] *= Math.Exp(0.5 * _nodes[k] * _nodes[k]);
        }

        var n = response.Count;
        _loadings = new double[n];
        Scores = new (double, double)[n];
        _rows = Enumerable.Range(0, n).GroupBy(i => design.GroupCoordinates(i)[0]).OrderBy(g => g.Key)
            .Select(g => g.ToArray()).ToArray();
        _movement = new double[design.Dimension];
        _scale = new double[design.Dimension];
        _scores = new double[checked(order * _rows.Max(r => r.Length))];
        _losses = new double[order];
        _slopes = new double[order];
    }

    // For each row, the mean over the nodes of its score r, and of r (m - u). Each node counts in proportion to its share of
    // the integral.
    internal (double Mean, double Shift)[] Scores { get; }

    // Returns what quadrature adds to the Laplace approximation of the negative log likelihood.
    internal double Correct(ReadOnlySpan<double> eta, ReadOnlySpan<double> modes, ReadOnlySpan<double> weights)
    {
        var total = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        var order = _nodes.Length;
        for (var g = 0; g < _rows.Length; g++)
        {
            var rows = _rows[g];
            var mode = modes[g];
            var curvature = 1.0;
            foreach (var i in rows)
            {
                _loadings[i] = _design.Loading(i);
                curvature += weights[i] * _loadings[i] * _loadings[i];
            }

            // Sum the linear terms separately. Large, opposing scores can cancel at the group mode
            // even when each row is far from its own maximum.
            var slope = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
            slope.Add(mode);
            var deviation = 1 / Math.Sqrt(curvature);
            for (var k = 0; k < order; k++)
            {
                var step = deviation * _nodes[k];
                _losses[k] = 0.5 * step * step;
                _slopes[k] = mode + step;
            }

            for (var r = 0; r < rows.Length; r++)
            {
                var i = rows[r];
                var center = eta[i] + _loadings[i] * mode;
                var row = new QuadratureRow(_response, i, center);
                slope.Add(-_loadings[i] * row.Score);
                for (var k = 0; k < order; k++)
                {
                    var (score, loss) = row.AtStep(_loadings[i] * (deviation * _nodes[k]));
                    _losses[k] += loss;
                    _slopes[k] -= _loadings[i] * score;
                    _scores[r * order + k] = score;
                }
            }

            var sum = 0.0;
            var linear = slope.GetSum() * deviation;
            for (var k = 0; k < order; k++)
            {
                _losses[k] = _weights[k] * Math.Exp(-(_losses[k] + linear * _nodes[k]));
                sum += _losses[k];
            }

            total.Add(-Math.Log(sum));
            var movement = 0.0;
            var stretch = 0.0;
            for (var r = 0; r < rows.Length; r++)
            {
                Scores[rows[r]] = default;
            }

            for (var k = 0; k < order; k++)
            {
                // A Poisson mean can overflow at a node that adds nothing to the integral.
                var share = _losses[k] / sum;
                if (share == 0)
                {
                    continue;
                }

                var step = deviation * _nodes[k];
                movement += share * _slopes[k];
                stretch += share * _slopes[k] * step;
                for (var r = 0; r < rows.Length; r++)
                {
                    var score = share * _scores[r * order + k];
                    var (mean, shift) = Scores[rows[r]];
                    Scores[rows[r]] = (mean + score, shift - score * step);
                }
            }

            _movement[g] = movement;
            _scale[g] = 1 - stretch;
        }

        return total.GetSum();
    }

    // The nodes move with the mode m and with the curvature H. In the derivative of the negative log integral, dm has the
    // factor E[g'(u)] and dH / (2H) has the factor 1 - E[g'(u) (u - m)], where E is the mean over the nodes. They are 0 and 1
    // for the Laplace approximation. Exact integration would make both 0.
    internal void CorrectDerivatives(Span<double> third, Span<double> rowSolutions, Span<double> correction)
    {
        for (var g = 0; g < _rows.Length; g++)
        {
            correction[g] = _scale[g] * correction[g] + _movement[g];
            foreach (var i in _rows[g])
            {
                third[i] *= _scale[g];
                rowSolutions[i] *= _scale[g];
            }
        }
    }
}

// The likelihood at the group mode, reused across the nodes.
internal readonly struct QuadratureRow
{
    // Keep |exp(h) - 1| below 1/2 so that Deviance uses its series.
    private const double SeriesLimit = 0.375;

    private readonly double _center;
    private readonly int _count;
    private readonly int? _trials;
    private readonly double _mean;
    private readonly double _logQ;
    private readonly double _sign;

    internal QuadratureRow(Response response, int index, double center)
    {
        if (response is PoissonResponse poisson)
        {
            _center = center;
            _count = poisson.Counts[index];
            _mean = Math.Exp(center);
            Score = _count - _mean;
            return;
        }

        // Work with the less likely outcome so that p <= 1/2, even in the far tail.
        var binomial = (BinomialResponse)response;
        var n = binomial.Trials[index];
        var y = binomial.Successes[index];
        _trials = n;
        _sign = center > 0 ? -1 : 1;
        _center = -Math.Abs(center);
        _count = center > 0 ? n - y : y;
        var (p, q, _, logQ) = CountRow.Probabilities(_center);
        _mean = p;
        _logQ = logQ;
        Score = _sign * (_count * q - (n - _count) * p);
    }

    internal double Score { get; }

    // At displacement h, return the score and the loss beyond the linear term:
    // log L(center) - log L(center + h) + h Score. For small steps use the series for
    // D(x) = x - log(1 + x). With u = exp(h) - 1, D(u) = u - h.
    internal (double Score, double Loss) AtStep(double step)
    {
        if (_trials is not int n)
        {
            if (Math.Abs(step) <= SeriesLimit)
            {
                var u = GammaFunctions.ExpMinusOne(step);
                return (Score - _mean * u, _mean * GammaFunctions.Deviance(u, 1 + u));
            }

            var mean = Math.Exp(_center + step);
            return (_count - mean, mean - _mean * (1 + step));
        }

        var h = _sign * step;
        if (Math.Abs(h) <= SeriesLimit)
        {
            // log(1 + p u) - p h = p D(u) - D(p u). Both series arguments have magnitude below 1/2.
            var u = GammaFunctions.ExpMinusOne(h);
            var z = _mean * u;
            var loss = _mean * GammaFunctions.Deviance(u, 1 + u) - GammaFunctions.Deviance(z, 1 + z);
            return (Score - _sign * n * (1 - _mean) * z / (1 + z), n * loss);
        }

        var (p, q, _, logQ) = CountRow.Probabilities(_center + h);
        return (_sign * (_count * q - (n - _count) * p), n * (_logQ - logQ - _mean * h));
    }
}
