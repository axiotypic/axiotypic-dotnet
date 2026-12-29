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

            // Start from the terms of the Gaussian density, then add the rows.
            var deviation = 1 / Math.Sqrt(curvature);
            for (var k = 0; k < order; k++)
            {
                var step = deviation * _nodes[k];
                _losses[k] = step * (mode + 0.5 * step);
                _slopes[k] = mode + step;
            }

            for (var r = 0; r < rows.Length; r++)
            {
                var i = rows[r];
                var center = eta[i] + _loadings[i] * mode;
                var atMode = CountRow.Compare(_response, i, center).LogLikelihood;
                for (var k = 0; k < order; k++)
                {
                    var (score, value) = CountRow.Compare(_response, i, center + _loadings[i] * (deviation * _nodes[k]));
                    _losses[k] += atMode - value;
                    _slopes[k] -= _loadings[i] * score;
                    _scores[r * order + k] = score;
                }
            }

            var sum = 0.0;
            for (var k = 0; k < order; k++)
            {
                _losses[k] = _weights[k] * Math.Exp(-_losses[k]);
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
