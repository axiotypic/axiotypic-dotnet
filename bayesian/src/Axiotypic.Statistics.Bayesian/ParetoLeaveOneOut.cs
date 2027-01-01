// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Bayesian;

// Vehtari et al. (2024), Algorithm 1 and Appendix G, https://jmlr.org/papers/v25/19-556.html.
// For LOO the raw importance ratios are reciprocals of the likelihoods. Sorting the column
// puts the largest ratios first and lets us integrate without storing a second set of draws.
internal static class ParetoLeaveOneOut
{
    // Scratch for the profile likelihood, small enough for the stack.
    private const int Chunk = 256;

    // Below this magnitude, rounding exp(x) near one can lose half the digits of x or more.
    internal static double CenteringLimit => Math.Sqrt(DoubleConstants.MachineEpsilon);

    internal static (double Elpd, double ParetoK) Estimate(Span<double> logLikelihood, double efficiency)
    {
        logLikelihood.Sort();
        var n = logLikelihood.Length;
        var minimum = logLikelihood[0];
        var (shape, tail) = FitTail(logLikelihood, efficiency);
        if (double.IsNegativeInfinity(shape))
        {
            return (minimum, shape);
        }

        if (minimum >= -CenteringLimit && logLikelihood[^1] <= CenteringLimit)
        {
            // Average the changes from one with the same weights as the ordinary estimate.
            // Subtracting the logs of two nearly equal sums can erase the entire score.
            var change = new CompensatedSum();
            var mass = new CompensatedSum();
            for (var i = 0; i < n; i++)
            {
                var weight = i < tail.Length ? tail[i] : Math.Exp(minimum - logLikelihood[i]);
                change.Add(weight * BinomialKernels.ExpMinusOne(logLikelihood[i]));
                mass.Add(weight);
            }

            return (VectorFunctions.LogOnePlus(change.Value / mass.Value), shape);
        }

        if (tail.Length == 0)
        {
            return Unsmoothed(logLikelihood);
        }

        var count = tail.Length;
        var denominator = VectorFunctions.SumOfExponentials(minimum, logLikelihood[count..]);

        // Each unchanged weight times its likelihood equals exp(minimum). Accumulate
        // the smoothed terms in log space so even very small likelihoods are usable.
        var numerator = minimum + Math.Log(n - count);
        for (var i = 0; i < count; i++)
        {
            var weight = tail[i];
            denominator += weight;
            var term = logLikelihood[i] + Math.Log(weight);
            numerator = Math.Max(numerator, term) + VectorFunctions.LogOnePlus(Math.Exp(-Math.Abs(term - numerator)));
        }

        return (numerator - Math.Log(denominator), shape);
    }

    internal static double Threshold(int draws) => Math.Min(0.7, 1 - 1 / Math.Log10(draws));

    // Vehtari et al. (2024), Algorithm 1 and Appendix H. The tail contains at most a fifth of the draws.
    internal static int TailSize(int n, double efficiency)
        => (int)Math.Floor(Math.Min(n / 5.0, 3 * Math.Sqrt(n / efficiency)));

    // Predictions or parameters can differ between draws with the same ratio. Share their fitted mass equally
    // so the arbitrary sort order within a tie cannot affect the estimate. LOO itself only needs the total.
    internal static void AverageTies(ReadOnlySpan<double> sorted, Span<double> tail)
    {
        for (var i = 0; i < tail.Length;)
        {
            var end = i + 1;
            var total = tail[i];
            while (end < tail.Length && sorted[i] == sorted[end])
            {
                total += tail[end++];
            }

            if (end > i + 1)
            {
                tail[i..end].Fill(total / (end - i));
            }

            i = end;
        }
    }

    // A common Pareto fit for both LOO and sequential importance sampling. The input
    // is sorted in decreasing ratio order. Tail weights are relative to the raw maximum.
    internal static (double Shape, double[] Tail) FitTail(ReadOnlySpan<double> negativeLogRatios, double efficiency)
    {
        var n = negativeLogRatios.Length;
        var minimum = negativeLogRatios[0];
        if (minimum == negativeLogRatios[^1])
        {
            return (double.NegativeInfinity, []);
        }

        var count = TailSize(n, efficiency);
        var boundary = negativeLogRatios[count];
        while (count > 0 && negativeLogRatios[count - 1] == boundary)
        {
            count--;
        }

        // Scale the ratios so their maximum is one. Use positive excesses in increasing order.
        // The fit needs five observations above the cutoff and at least two different ratios among them.
        if (count < 5 || negativeLogRatios[0] == negativeLogRatios[count - 1])
        {
            return (double.PositiveInfinity, []);
        }

        var excess = new double[count];
        for (var i = 0; i < count; i++)
        {
            var x = negativeLogRatios[count - 1 - i];
            excess[i] = Math.Exp(minimum - x) * -BinomialKernels.ExpMinusOne(x - boundary);
        }

        var (shape, scale) = Fit(excess);
        if (!double.IsFinite(shape) || !(scale > 0) || !double.IsFinite(scale))
        {
            return (double.PositiveInfinity, []);
        }

        var cutoff = Math.Exp(minimum - boundary);
        for (var i = 0; i < count; i++)
        {
            var t = Math.Log(count / (i + 0.5));
            var quantile = shape == 0 ? t : BinomialKernels.ExpMinusOne(shape * t) / shape;
            var weight = Math.Min(1, cutoff + scale * quantile);
            if (!(weight > 0))
            {
                return (double.PositiveInfinity, []);
            }

            excess[i] = weight;
        }

        return (shape, excess);
    }

    private static (double, double) Unsmoothed(ReadOnlySpan<double> sorted)
    {
        var sum = VectorFunctions.SumOfExponentials(sorted[0], sorted);
        return (sorted[0] + Math.Log(sorted.Length / sum), double.PositiveInfinity);
    }

    // Zhang and Stephens (2009), section 4, https://doi.org/10.1198/tech.2009.08017.
    // Integrate the profile likelihood over the empirical prior on theta = -k / sigma.
    private static (double Shape, double Scale) Fit(ReadOnlySpan<double> excess)
    {
        var n = excess.Length;
        var quartile = excess[(n + 2) / 4 - 1];
        if (!(quartile > 0))
        {
            return (double.NaN, double.NaN);
        }

        var points = 30 + (int)Math.Sqrt(n);
        var theta = new double[points];
        var logMass = new double[points];
        var best = double.NegativeInfinity;
        for (var j = 0; j < points; j++)
        {
            var q = (j + 0.5) / points;
            theta[j] = 1 / excess[^1] + (1 - 1 / Math.Sqrt(q)) / (3 * quartile);
            var (k, sigma) = Profile(excess, theta[j]);
            var score = -n * (Math.Log(sigma) + k);
            logMass[j] = double.IsFinite(score) ? score : double.NegativeInfinity;
            best = Math.Max(best, logMass[j]);
        }

        var total = 0.0;
        var moment = 0.0;
        for (var j = 0; j < points; j++)
        {
            var mass = Math.Exp(logMass[j] - best);
            if (mass > 0)
            {
                total += mass;
                moment += mass * theta[j];
            }
        }

        var (shape, scale) = Profile(excess, moment / total);
        return ((n * shape + 5) / (n + 10.0), scale);
    }

    private static (double Shape, double Scale) Profile(ReadOnlySpan<double> excess, double theta)
    {
        if (theta == 0)
        {
            return (0, Axiotypic.Statistics.Stats.Mean<double>(excess));
        }

        // The mean of log(1 − θx) over the excesses.
        Span<double> terms = stackalloc double[Math.Min(Chunk, excess.Length)];
        var sum = 0.0;
        for (var start = 0; start < excess.Length; start += Chunk)
        {
            var chunk = terms[..Math.Min(Chunk, excess.Length - start)];
            PinnedPrimitives.Multiply(excess.Slice(start, chunk.Length), -theta, chunk);
            VectorFunctions.LogOnePlus(chunk, chunk);
            sum += PinnedPrimitives.Sum(chunk);
        }

        var shape = sum / excess.Length;
        return (shape, -shape / theta);
    }
}
