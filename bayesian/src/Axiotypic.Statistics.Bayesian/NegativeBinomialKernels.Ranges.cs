// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Bayesian;

internal static partial class NegativeBinomialKernels
{
    private static (double Value, double MeanChange, double Precision) Range(double lo, double hi,
        double m, double logMean, double r, double p, bool log, bool precisionActive, double upstream)
    {
        if (m == 0 && lo == 0)
        {
            // Both zero and one are included, so even the right derivative vanishes.
            return (0, 0, 0);
        }

        // q = μ/(μ+r). Form r q separately since q can round to zero at large precision.
        var q = m > r ? 1 / (1 + (r / m)) : (m / r) / (1 + (m / r));
        var rq = m > r ? r * q : m * p;
        // When almost all the mass is included, sum the omitted upper tail to retain its small
        // probability and derivatives. Require geometric decay beyond the mean.
        var complement = lo == 0 && m <= hi && (p >= 0.1 || hi * p >= 1);
        if (complement)
        {
            lo = hi + 1;
            hi = double.PositiveInfinity;
        }

        var mode = r <= 1 ? lo : Math.Clamp(Math.Floor(m * ((r - 1) / r)), lo, hi);
        var (excess, ratio) = Deviations(mode, m, logMean, r, p);
        var remainder = GammaFunctions.LogGammaRemainder(r);
        var peak = LogMass(mode, FactorialTerm(mode), m, logMean, r, remainder, excess, ratio);
        var others = new CompensatedSum(0);
        var moment = new CompensatedSum(0);
        var slope = new CompensatedSum(precisionActive ? PrecisionSlope(mode, m, r, excess, ratio) : 0);

        // P(k+1) / P(k) = (k q + r q) / (k+1). Start at weight one and walk away from the
        // largest mass in either direction. Even if that mass underflows, the ratios are bounded.
        // As for Poisson ranges, a relative weight below 1e-36 is negligible even in the first moment.
        Walk(lo, -1);
        Walk(hi, 1);

        var total = 1 + others.Value;
        if (complement)
        {
            // For small counts multiply directly. Exponentiating the rounded log of a very small
            // probability would lose digits. The derivative in log μ telescopes to -lo P(lo).
            var mass = Math.Exp(peak);
            var scaledMass = log ? mass : mass / m;
            if (lo <= 32)
            {
                // P(1) / μ = p P(0). Divide before multiplying so that the mean derivative
                // can still fit even if the omitted probability rounds to zero.
                scaledMass = Math.Exp(-r * GammaFunctions.LogOnePlus(m / r)) * (log ? rq : p);
                for (var k = 1; k < lo; k++)
                {
                    scaledMass *= ((k * q) + rq) / (k + 1);
                }

                mass = log ? scaledMass : m * scaledMass;
            }

            var tail = mass * total;
            return (GammaFunctions.LogOnePlus(-tail), upstream * (-scaledMass * lo / (1 - tail)),
                -mass * slope.Value / (1 - tail));
        }

        // The log mean score is (k - μ) p. Center at the mode to keep differences smaller than one count.
        var change = (p * (moment.Value / total)) - excess;
        return (Math.Min(0, peak + GammaFunctions.LogOnePlus(others.Value)), MeanChange(upstream, change, m, log),
            slope.Value / total);

        void Walk(double end, int direction)
        {
            var weight = 1.0;
            var k = mode;
            // With a very small precision, every positive mass can be tiny relative to P(0)
            // while its precision derivative is appreciable. Scale the cutoff by P(1) / P(0).
            var cutoff = 1e-36 * (mode == 0 ? Math.Min(1, rq) : 1);
            while (k != end && weight > cutoff)
            {
                // A dispersed count can have billions of appreciable masses. Sum long, smooth
                // stretches in blocks. Keep the direct recurrence near zero and in steep tails.
                var width = Math.Min(Math.Abs(end - k), k / 4);
                if (width >= 512 && Math.Abs(k - mode) % 512 == 0 && k != mode)
                {
                    var step = Math.ScaleB(1, Math.ILogB(width)) * direction;
                    while (Math.Abs(step) >= 512 && Weight(k + step) < weight / 4)
                    {
                        step /= 2;
                    }

                    if (Math.Abs(step) >= 512)
                    {
                        Block(k, step);
                        k += step;
                        weight = Weight(k);
                        continue;
                    }
                }

                weight *= direction == 1 ? ((k * q) + rq) / (k + 1) : k / (((k - 1) * q) + rq);
                k += direction;
                Add(k, weight);
            }
        }

        double Weight(double k)
        {
            var (difference, logRatio) = Deviations(k, m, logMean, r, p);
            return Math.Exp(LogMass(k, FactorialTerm(k), m, logMean, r, remainder, difference, logRatio) - peak);
        }

        // Romberg extrapolation (https://dlmf.nist.gov/3.5#iii) to unit spacing instead of
        // zero spacing. Interpolate the trapezoid sum in the squared spacing, then adjust the
        // endpoints to exclude the starting count and include the last one. Eight levels cancel
        // terms through degree 14 on a block where the mass varies by at most a factor of four.
        void Block(double start, double step)
        {
            const int Panels = 128;
            Span<double> coefficients = stackalloc double[Panels + 1];
            coefficients.Clear();
            for (var n = 1; n <= Panels; n *= 2)
            {
                var spacing = step / n;
                var coefficient = Math.Abs(spacing);
                for (var j = 1; j <= Panels; j *= 2)
                {
                    if (j != n)
                    {
                        var square = (step / j) * (step / j);
                        coefficient *= (1 - square) / ((spacing * spacing) - square);
                    }
                }

                for (var i = 0; i <= Panels; i += Panels / n)
                {
                    coefficients[i] += coefficient;
                }
            }

            coefficients[0] = (coefficients[0] - 1) / 2;
            coefficients[Panels] = (coefficients[Panels] + 1) / 2;
            for (var i = 0; i <= Panels; i++)
            {
                var k = start + (i * (step / Panels));
                Add(k, coefficients[i] * Weight(k));
            }
        }

        void Add(double k, double w)
        {
            others.Add(w);
            moment.Add((k - mode) * w);
            if (precisionActive && w != 0)
            {
                var (difference, logRatio) = Deviations(k, m, logMean, r, p);
                slope.Add(w * PrecisionSlope(k, m, r, difference, logRatio));
            }
        }
    }
}
