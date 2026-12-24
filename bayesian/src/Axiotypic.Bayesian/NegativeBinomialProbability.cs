// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

/// <summary>
/// The log probability of a negative binomial count from the logarithm of the mean and the overdispersion, and its
/// derivatives. The data hold each count, its logarithm and the part of the result that depends on the count alone.
/// </summary>
/// <remarks>
/// With mean m, overdispersion k and shape s = 1 / k, the formula has ln Γ(y + s) - ln Γ(s) and y ln(s). As k falls to
/// zero these grow without limit and cancel. This follows Loader (2000), Fast and accurate computation of binomial
/// probabilities. It subtracts O ln(O / E) - O + E for the count y and for the shape s, where the expected values E have
/// the ratio m to s and the same sum as y and s. Neither is negative. Each expected value differs from its O by
/// (m - y) / (1 + k m), and the difference vanishes for the shape as k does.
/// </remarks>
internal sealed class NegativeBinomialProbability : RowFunction
{
    // Beyond this, 1 + x rounds to x, so ln(1 + x) is ln(x). The product x itself can overflow.
    private const double LargestProduct = 1e17;

    // Beyond this logarithm, the mean is close to the largest double.
    private const double LargestLogMean = 700;

    // Below this, the first two terms of a series are exact to rounding.
    private const double SmallestForDivision = 1e-9;

    private static readonly NegativeBinomialProbability s_instance = new();

    private NegativeBinomialProbability()
    {
    }

    internal static Expr Of(ReadOnlySpan<int> counts, Expr logMean, Expr overdispersion)
    {
        var rows = counts.Length;
        var data = new double[checked(3 * rows)];
        for (var i = 0; i < rows; i++)
        {
            double y = counts[i];
            data[i] = y;
            if (y > 0)
            {
                data[rows + i] = Math.Log(y);
                // This is ln(y!) - y ln(y) + y.
                data[(2 * rows) + i] = GammaFunctions.LogGammaRemainder(y) + data[rows + i];
            }
        }

        return s_instance.Of(rows, logMean, overdispersion, data);
    }

    internal override void Evaluate(Expr node, int first, ReadOnlySpan<double> x, ReadOnlySpan<double> y,
        Span<double> output)
    {
        var shapeError = 0.0;
        for (var i = 0; i < output.Length; i++)
        {
            var k = y[y.Length == 1 ? 0 : i];
            if (k is not (>= 0 and < double.PositiveInfinity))
            {
                output[i] = double.NaN;
                continue;
            }

            var row = new Row(node, first + i, x[x.Length == 1 ? 0 : i], k);
            if (row.Count == 0)
            {
                output[i] = row.ZeroCount();
                continue;
            }

            if (y.Length != 1 || shapeError == 0)
            {
                shapeError = GammaFunctions.StirlingError(1 / k);
            }

            // What is left of both log gamma values after Stirling's formula.
            var remainder = GammaFunctions.StirlingError(row.Count + (1 / k)) - shapeError - (0.5 * row.LogCountSpread);
            output[i] = remainder - node.Data![(2 * node.Length) + first + i] - (row.CountMisfit() + row.ShapeMisfit());
        }
    }

    internal override void AddDerivatives(Expr node, int first, ReadOnlySpan<double> upstream, ReadOnlySpan<double> x,
        ReadOnlySpan<double> y, Span<double> dx, Span<double> dy)
    {
        for (var i = 0; i < upstream.Length; i++)
        {
            var k = y[y.Length == 1 ? 0 : i];
            var row = new Row(node, first + i, x[x.Length == 1 ? 0 : i], k);
            if (!dx.IsEmpty)
            {
                dx[x.Length == 1 ? 0 : i] -= upstream[i] * row.Excess;
            }

            if (dy.IsEmpty)
            {
                continue;
            }

            // The digamma values cancel for a count of zero. Otherwise take their first terms by algebra.
            var slope = row.ShapeMisfitOverK();
            if (row.Count > 0)
            {
                var spread = 1 + (k * row.Count);
                slope -= (0.5 / ((1 / row.Count) + k))
                    + (ScaledDigammaError(1 / k) - (ScaledDigammaError(row.Count + (1 / k)) / spread / spread));
            }

            dy[y.Length == 1 ? 0 : i] += upstream[i] * slope;
        }
    }

    /// <summary>Gets <c>z² (ln(z) - ψ(z)) - z / 2</c>, which stays between 0 and 1/12.</summary>
    private static double ScaledDigammaError(double z)
    {
        if (z < 12)
        {
            return z * ((z * GammaFunctions.DigammaError(z)) - 0.5);
        }

        // DLMF 5.11.2, https://dlmf.nist.gov/5.11.E2.
        var s = 1 / z / z;
        var series = 1.0 / 12;
        series = (691.0 / 32_760) - (s * series);
        series = (1.0 / 132) - (s * series);
        series = (1.0 / 240) - (s * series);
        series = (1.0 / 252) - (s * series);
        series = (1.0 / 120) - (s * series);
        return (1.0 / 12) - (s * series);
    }

    private readonly struct Row
    {
        private readonly double _logMean;
        private readonly double _k;
        private readonly double _logCount;
        private readonly double _product;
        private readonly double _logSpread;

        internal Row(Expr node, int row, double logMean, double k)
        {
            Count = node.Data![row];
            _logMean = logMean;
            _k = k;
            _logCount = node.Data[node.Length + row];
            var mean = Math.Exp(logMean);
            _product = logMean <= LargestLogMean ? k * mean : Math.Exp(logMean + Math.Log(k));
            var spread = 1 + _product;
            Excess = logMean <= LargestLogMean ? (mean - Count) / spread
                : (1 / (Math.Exp(-logMean) + k)) - (Count / spread);
            _logSpread = LogOnePlus(_product, logMean);
            LogCountSpread = LogOnePlus(k * Count, _logCount);
        }

        internal double Count { get; }

        /// <summary>Gets <c>(m - y) / (1 + k m)</c>.</summary>
        internal double Excess { get; }

        /// <summary>Gets <c>ln(1 + k y)</c>.</summary>
        internal double LogCountSpread { get; }

        // The expected shape less the shape, relative to the shape. More than this, and the logarithms do not cancel.
        private bool IsShapeNear => Math.Abs(_k * Excess) <= 0.5;

        /// <summary>Gets the log probability of a count of zero, <c>-ln(1 + k m) / k</c>.</summary>
        internal double ZeroCount() => _product < SmallestForDivision
            ? -Math.Exp(_logMean) * (1 - (0.5 * _product))
            : -_logSpread / _k;

        internal double CountMisfit()
        {
            var mu = Excess / Count;
            return Math.Abs(mu) <= 0.5
                ? Count * GammaFunctions.Deviance(mu, 1 + mu)
                : Excess - (Count * (_logMean + LogCountSpread - _logSpread - _logCount));
        }

        internal double ShapeMisfit() => IsShapeNear
            ? HalfSquareRatio() * (_k * Excess) * Excess
            : -Excess - ((LogCountSpread - _logSpread) / _k);

        /// <summary>Gets <see cref="ShapeMisfit"/> over k, which has a limit as k falls to zero.</summary>
        internal double ShapeMisfitOverK() => IsShapeNear ? HalfSquareRatio() * Excess * Excess : ShapeMisfit() / _k;

        /// <summary>Gets <c>(δ - ln(1 + δ)) / δ²</c>, where δ is <c>-k (m - y) / (1 + k m)</c>.</summary>
        private double HalfSquareRatio()
        {
            var delta = -_k * Excess;
            return Math.Abs(delta) < SmallestForDivision ? 0.5 - (delta / 3)
                : GammaFunctions.Deviance(delta, 1 + delta) / delta / delta;
        }

        // Gets ln(1 + k v) from the product and ln(v).
        private double LogOnePlus(double product, double logarithm) => product <= LargestProduct
            ? GammaFunctions.LogOnePlus(product)
            : logarithm + Math.Log(_k);
    }
}
