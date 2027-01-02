// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Counts with extra variation compared with a Poisson distribution of the same positive mean.</summary>
/// <remarks>
/// For example, <c>new NegativeBinomial(mean: 6, precision: 3)</c> has mean 6 and variance 18. A Poisson count with
/// mean 6 has variance 6. Here precision controls the extra variation. PyMC calls it alpha and R calls it size. It is
/// not the reciprocal of the variance.
/// For mean μ and precision r, the variance is μ + μ² / r. As r increases the distribution approaches a
/// <see cref="Poisson"/> with the same mean. Use <see cref="Functions.Exp"/> of a log mean to keep its logarithm
/// in the likelihood even where the mean rounds to zero. A mean of zero gives only zero counts.
/// Each observation can be an exact count or an inclusive <see cref="CountRange"/>.
/// </remarks>
public sealed class NegativeBinomial : CountDistribution
{
    private readonly Expr? _log;

    /// <summary>Specifies the mean and precision, each common to all rows or one per row.</summary>
    /// <remarks>
    /// As with <see cref="Poisson"/>, the likelihood and predictions use the argument of <see cref="Functions.Exp"/>,
    /// <see cref="Functions.Logistic"/>, <see cref="Functions.Phi"/> or <see cref="Functions.InverseCloglog"/>, even
    /// through <see cref="Functions.Gather"/>. The last three also work through a complement such as <c>1 - p</c>.
    /// Other calculations on the result use the rounded mean.
    /// </remarks>
    /// <param name="mean">The expected count, zero or more.</param>
    /// <param name="precision">The positive precision. Smaller values give more variation.</param>
    /// <exception cref="ArgumentNullException">An input is a null expression.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A number is not finite, a constant mean is negative or a constant precision is not positive.
    /// </exception>
    public NegativeBinomial(DistributionInput mean, DistributionInput precision)
        : base(mean.Named(nameof(mean)), precision.Named(nameof(precision)))
    {
        DistributionInputs.CheckNotNegative(Inputs[0], nameof(mean));
        DistributionInputs.CheckPositive(Inputs[1], nameof(precision));
        (Inputs[0], _log) = ResolveMean(Inputs[0]);
    }

    internal override string Name => "NegativeBinomial";
    internal override Expr Mean => Inputs[0];
    internal override string InputName => "mean or precision";

    internal override Expr LogTerms(PoissonResponse counts, int[]? upper = null, string? parameter = null)
    {
        var data = new double[checked(2 * counts.Count)];
        for (var i = 0; i < counts.Count; i++)
        {
            var k = counts.Counts[i];
            data[i] = k;
            data[counts.Count + i] = NegativeBinomialKernels.FactorialTerm(k);
        }

        return LogTerms(_log is null ? Operation.NegativeBinomial : Operation.NegativeBinomialLog, _log ?? Mean, Inputs[1],
            data, upper);
    }

    /// <summary>Returns the terms of some rows, with the calculation that suits their counts.</summary>
    /// <param name="operation">Whether the mean is on the log scale.</param>
    /// <param name="mean">The mean or its logarithm.</param>
    /// <param name="precision">The precision.</param>
    /// <param name="data">The count of each row, or its lower limit, and then the factorial terms.</param>
    /// <param name="upper">The upper limits, or null if every count is exact.</param>
    internal static Expr LogTerms(Operation operation, Expr mean, Expr precision, double[] data, int[]? upper)
    {
        var rows = data.Length / 2;
        return new Expr(operation, rows, mean, precision, data, indices: upper)
        {
            Repeated = operation == Operation.NegativeBinomialLog && mean.Length == rows && precision.Length == 1 && upper is null
                ? RepeatedCounts.Find(Array.ConvertAll(data[..rows], count => (int)count)) : null,
        };
    }

    internal override bool Accepts(ReadOnlySpan<double> inputs) => inputs[0] >= 0 && inputs[1] > 0;

    internal override int Draw(ReadOnlySpan<double> inputs, IRandomSource rng)
    {
        if (inputs[0] == 0)
        {
            return 0;
        }

        // A Poisson rate with a gamma distribution of shape r and mean μ gives this count distribution.
        var rate = Math.Exp(Math.Log(inputs[0]) + Gamma.DrawLog(inputs[1], inputs[1], rng));
        if (rate > int.MaxValue)
        {
            throw new OverflowException("The sampled Poisson rate is too large for a negative binomial count.");
        }

        return rng.NextPoisson(rate);
    }
}

internal static partial class NegativeBinomialKernels
{
    // log(k!) - k log(k) + k, independent of the parameters.
    internal static double FactorialTerm(double k) => k == 0 ? 0 : GammaFunctions.LogGammaRemainder(k) + Math.Log(k);

    // At count k the two powers in the mass function are k and r. Combine each with the corresponding
    // log gamma term as in BetaDensity. Their expected values are (k+r)μ/(μ+r) and (k+r)r/(μ+r).
    // These differ from k and r by the same amount with opposite signs.
    internal static void Evaluate(bool log, ReadOnlySpan<double> counts, ReadOnlySpan<double> terms, ReadOnlySpan<int> upper,
        ReadOnlySpan<double> means, ReadOnlySpan<double> precisions, Span<double> output,
        ReadOnlySpan<double> upstream = default, Span<double> dm = default, Span<double> dr = default)
    {
        // Not known until a row needs it.
        var remainder = double.NaN;
        for (var i = 0; i < counts.Length; i++)
        {
            if (!upstream.IsEmpty && upstream[i] == 0)
            {
                continue;
            }

            var j = means.Length == 1 ? 0 : i;
            var h = precisions.Length == 1 ? 0 : i;
            var m = log ? Math.Exp(means[j]) : means[j];
            var r = precisions[h];
            var k = counts[i];
            if (!(m >= 0 && r > 0))
            {
                output[i] = double.NaN;
                continue;
            }

            var logMean = log ? means[j] : Math.Log(m);
            var p = m > r ? (r / m) / (1 + (r / m)) : 1 / (1 + (m / r));
            var weight = upstream.IsEmpty ? 0 : upstream[i];
            double meanChange, precisionSlope;
            if (!upper.IsEmpty && upper[i] != k)
            {
                var range = Range(k, upper[i], m, logMean, r, p, log, !dr.IsEmpty, weight);
                if (upstream.IsEmpty)
                {
                    output[i] = range.Value;
                    continue;
                }

                meanChange = range.MeanChange;
                precisionSlope = range.Precision;
            }
            else
            {
                var (excess, ratio) = Deviations(k, m, logMean, r, p);
                if (upstream.IsEmpty)
                {
                    if (k != 0 && (double.IsNaN(remainder) || precisions.Length != 1))
                    {
                        remainder = GammaFunctions.LogGammaRemainder(r);
                    }

                    output[i] = LogMass(k, terms[i], m, logMean, r, remainder, excess, ratio);
                    continue;
                }

                meanChange = !log && k == 0 ? -weight * p : MeanChange(weight, -excess, m, log);
                precisionSlope = dr.IsEmpty ? 0 : PrecisionSlope(k, m, r, excess, ratio);
            }

            if (!dm.IsEmpty)
            {
                dm[j] += meanChange;
            }

            if (!dr.IsEmpty)
            {
                dr[h] += weight * precisionSlope;
            }
        }
    }

    private static double MeanChange(double weight, double logSlope, double mean, bool log) =>
        log ? weight * logSlope : VectorKernels.WeightedRatio(weight, logSlope, mean);

    private static (double Excess, double Ratio) Deviations(double k, double m, double logMean, double r, double p)
    {
        var total = k + r;
        // When μ dwarfs r, p can underflow while μ p is close to r.
        var excess = m > r && m > 2 * k ? ((1 - (k / m)) / (1 + (r / m))) * r : (m - k) * p;
        var ratio = Math.Abs(excess) <= 0.5 * r ? GammaFunctions.LogOnePlus(-excess / r)
            : double.IsFinite(m + r) ? BetaDensity.LogRatio(m + r, k - m, total)
            : Math.Log(total) - logMean - GammaFunctions.LogOnePlus(r / m);

        return (excess, ratio);
    }

    // The remainder is LogGammaRemainder(r), which a count of zero does not read.
    private static double LogMass(double k, double term, double m, double logMean, double r, double remainder, double excess,
        double ratio)
    {
        if (k == 0)
        {
            // Here log P(0) = -r log(1 + μ/r). The ratio can underflow even when μ fits.
            return m / r < 1e-16 ? -m : r * ratio;
        }

        // Take the difference of two logs only when at least one is small. For instance, if
        // r dominates both k and μ, the two log(1 + r/x) terms would almost cancel.
        var countRatio = Math.Abs(excess) <= 0.5 * k ? GammaFunctions.LogOnePlus(excess / k)
            : r >= k && r >= m ? LogMeanRatio(m, logMean, k) + ratio
            : GammaFunctions.LogOnePlus(r / k) - (double.IsFinite(r / m)
                ? GammaFunctions.LogOnePlus(r / m) : Math.Log(r) - logMean);
        return GammaFunctions.LogGammaRemainder(k + r) - remainder - term
            - BetaDensity.Misfit(k, excess, countRatio) - BetaDensity.Misfit(r, -excess, ratio);
    }

    private static double PrecisionSlope(double k, double m, double r, double excess, double ratio)
    {
        // ψ(r+k) - ψ(r) - log(1 + μ/r) + (μ-k)/(μ+r).
        if (k == 1 && m <= r)
        {
            // ψ(r+1) - ψ(r) = 1/r. Combine it with the last term before a tiny μ rounds out of μ-1.
            var q = (m / r) / (1 + (m / r));
            return (q / r) - GammaFunctions.Deviance(-q, 1 - q);
        }

        var relative = -excess / r;
        var difference = Math.Abs(relative) <= 0.5 ? -GammaFunctions.Deviance(relative, 1 + relative)
            : ratio - relative;
        var correction = k == 0 ? 0 : GammaFunctions.DigammaErrorDifference(r, k);
        return difference + correction;
    }

    private static double LogMeanRatio(double mean, double logMean, double count) =>
        double.IsNormal(mean / count) ? Math.Log(mean / count) : logMean - Math.Log(count);
}
