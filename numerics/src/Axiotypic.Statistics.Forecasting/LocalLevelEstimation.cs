// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.Optimization;

namespace Axiotypic.Statistics.Forecasting;

/// <summary>The maximum likelihood setting and the filter evaluated there.</summary>
internal sealed record LocalLevelEstimate(double Gain, double LevelVariance, double MeasurementVariance,
    LocalLevelModel Model, int Evaluations)
{
    internal bool AtBoundary => LevelVariance == 0 || MeasurementVariance == 0;
}

/// <summary>Estimates the two variances with an unknown starting level.</summary>
internal sealed class LocalLevelEstimation
{
    private readonly record struct Candidate(double Gain, double Noise, double Scale, double LogLikelihood, double Score,
        double TinyComponent = 0, int ComponentExponent = 0);

    // A nonzero root may be much closer to an endpoint than one unit in the
    // last place of the gain. Refine the distance to the nearer endpoint.
    private static readonly ScalarSolverOptions s_options = new() { AbsoluteTolerance = 0, RelativeTolerance = 1e-14 };
    private readonly Dictionary<(double Gain, double Noise), Candidate> _samples = [];
    private readonly double[] _values;
    private readonly LocalLevelScore _precise;
    private readonly int _maxEvaluations;
    private int _evaluations;

    private LocalLevelEstimation(ReadOnlySpan<double> history, int exponent, int maxEvaluations)
    {
        _maxEvaluations = maxEvaluations;
        _precise = new LocalLevelScore(history);
        _values = new double[history.Length];
        // Scale before evaluating any residual squares. Retain the original
        // readings for the final fit so a translation never rounds them twice.
        for (var i = 0; i < history.Length; i++)
        {
            _values[i] = Math.ScaleB(history[i], -exponent);
        }
    }

    internal static LocalLevelEstimate Fit(ReadOnlySpan<double> history, int maxEvaluations = 1024)
    {
        History.ThrowIfInfinite(history, nameof(history));
        var count = 0;
        var minimum = double.PositiveInfinity;
        var maximum = double.NegativeInfinity;
        foreach (var value in history)
        {
            if (!double.IsNaN(value))
            {
                count++;
                minimum = Math.Min(minimum, value);
                maximum = Math.Max(maximum, value);
            }
        }

        if (count < 3)
        {
            throw new ArgumentException("Estimating both variances needs at least three observed values.", nameof(history));
        }

        if (minimum == maximum)
        {
            throw new InvalidOperationException("A constant history has no positive maximum likelihood scale.");
        }

        // Tie decisions use the normalized log likelihood. Base the unit
        // on the spread so an exact translation cannot change that unit.
        var range = maximum - minimum;
        var exponent = double.IsFinite(range) ? Math.ILogB(range) : 1024;
        var search = new LocalLevelEstimation(history, exponent, maxEvaluations);
        var best = search.FindMaximum();
        var q = Restore(best, best.Gain * best.Gain, exponent);
        var r = Restore(best, best.Noise, exponent);
        var root = Math.Sqrt(q);
        var gain = 2 * root / (root + double.Hypot(root, 2 * Math.Sqrt(r)));
        var model = new LocalLevelForecaster(q, r, initialLevel: null, initialVariance: 0).Filter(history);
        return new LocalLevelEstimate(gain, q, r, model, search._evaluations);
    }

    private static double Restore(Candidate best, double component, int exponent)
    {
        var power = 2 * exponent;
        if (component == 0)
        {
            component = best.TinyComponent;
            power += best.ComponentExponent;
        }

        // A subnormal can round to a different positive variance. Check the
        // round trip in the units in which the likelihood was maximized.
        var value = best.Scale * component;
        var variance = Math.ScaleB(value, power);
        if (!double.IsFinite(variance) || (component > 0 && variance == 0) ||
            Math.Abs(Math.ScaleB(variance, -power) - value) > 1e-12 * value)
        {
            throw new OverflowException("The estimated variance cannot be represented with sufficient precision.");
        }

        return variance;
    }

    private void CountEvaluation()
    {
        if (++_evaluations > _maxEvaluations)
        {
            throw new InvalidOperationException("The variance search exhausted its evaluation budget.");
        }
    }

    private Candidate Evaluate(double gain, double noise)
    {
        if (_samples.TryGetValue((gain, noise), out var cached))
        {
            return cached;
        }

        CountEvaluation();
        var profile = LocalLevelProfile.Evaluate(_values, gain, noise, _precise);
        var sample = new Candidate(gain, noise, profile.Scale, profile.LogLikelihood, profile.Score);
        if (!double.IsFinite(sample.LogLikelihood) || !double.IsFinite(sample.Score))
        {
            throw new ArithmeticException("The variance profile or its derivative is not finite.");
        }

        _samples.Add((gain, noise), sample);
        return sample;
    }

    private Candidate FindMaximum()
    {
        var candidates = new List<Candidate>();
        var left = Evaluate(0, 1);
        var right = Evaluate(1, 0);
        if (left.Score <= 0)
        {
            candidates.Add(left);
        }

        if (right.Score >= 0)
        {
            candidates.Add(right);
        }

        // Refine the union of the scans before solving each bracket once.
        Scan(64);
        Scan(128);
        var samples = _samples.Values.OrderBy(x => x.Gain).ToArray();
        // Eight local halvings give 256 subintervals near an unresolved
        // crossing while leaving room in the evaluation budget for Brent.
        for (var pass = 0; pass < 8; pass++)
        {
            samples = Refine(samples);
        }

        for (var i = 1; i < samples.Length; i++)
        {
            var previous = samples[i - 1];
            var current = samples[i];
            if (previous.Score > 0 && current.Score <= 0)
            {
                candidates.Add(Solve(previous, current));
            }
        }

        var best = candidates.MaxBy(x => x.LogLikelihood);
        var tolerance = 1e-13 * Math.Max(1, Math.Abs(best.LogLikelihood));
        foreach (var other in candidates)
        {
            if (best.LogLikelihood - other.LogLikelihood <= tolerance && Math.Abs(best.Gain - other.Gain) > 1e-10)
            {
                throw new InvalidOperationException("The data do not distinguish competing variance estimates.");
            }
        }

        foreach (var sample in _samples.Values)
        {
            if (sample.LogLikelihood > best.LogLikelihood + tolerance)
            {
                throw new InvalidOperationException("The variance search could not resolve the largest likelihood.");
            }
        }

        return best;
    }

    private void Scan(int intervals)
    {
        Evaluate(0.5, 0.5);
        for (var i = 1; i < intervals / 2; i++)
        {
            var sine = double.SinPi(0.5 * i / intervals);
            var distance = sine * sine;
            Evaluate(distance, 1 - distance);
            Evaluate(1 - distance, distance);
        }
    }

    // Three crossings can look like one and two can leave the same sign at
    // both ends. Subdivide on both sides of crossings and turns in the score,
    // including the intervals adjacent to the one-sided boundary scores.
    private Candidate[] Refine(Candidate[] samples)
    {
        var refined = new List<Candidate>(samples.Length);
        for (var i = 0; i < samples.Length - 1; i++)
        {
            var left = samples[i];
            var right = samples[i + 1];
            refined.Add(left);
            if (NeedsRefinement(i) || NeedsRefinement(i + 1))
            {
                if (left.Gain >= 0.5)
                {
                    var noise = (left.Noise + right.Noise) / 2;
                    refined.Add(Evaluate(1 - noise, noise));
                }
                else
                {
                    var gain = (left.Gain + right.Gain) / 2;
                    refined.Add(Evaluate(gain, 1 - gain));
                }
            }
        }

        refined.Add(samples[^1]);
        return [.. refined];

        bool NeedsRefinement(int index)
        {
            if (index == 0 || index == samples.Length - 1)
            {
                return true;
            }

            var before = samples[index - 1].Score;
            var center = samples[index].Score;
            var after = samples[index + 1].Score;
            return Math.Sign(before) != Math.Sign(center) || Math.Sign(center) != Math.Sign(after) ||
                (before < center) != (center < after);
        }
    }

    private Candidate Solve(Candidate left, Candidate right)
    {
        var useNoise = left.Gain >= 0.5;
        var endpoint = useNoise ? right : left;
        if ((useNoise ? endpoint.Noise : endpoint.Gain) == 0 && endpoint.Score != 0 &&
            Math.Abs(endpoint.Score) < Math.ScaleB(1, -128) && TryTinyComponent(endpoint, useNoise, out var tiny))
        {
            return tiny;
        }

        // Solve in the smaller variance. This avoids a vanishing derivative
        // with respect to gain near a constant level.
        Candidate Sample(double x) => useNoise ? Evaluate(1 - x, x) : Evaluate(Math.Sqrt(x), 1 - Math.Sqrt(x));
        var lower = useNoise ? right.Noise : left.Gain * left.Gain;
        var upper = useNoise ? left.Noise : right.Gain * right.Gain;
        var root = RootFinding.Brent(x => Sample(x).Score, lower, upper, s_options);
        if (!root.Converged)
        {
            throw new InvalidOperationException("The variance score search did not converge.");
        }

        return Sample(root.X);
    }

    private bool TryTinyComponent(Candidate endpoint, bool useNoise, out Candidate solution)
    {
        // Below 2^-128 the change to the dominant scale and likelihood is
        // negligible even for the longest calendar. The other variance
        // can still be representable in the original units. Locate its
        // exponent, then its significand, using only exact score signs.
        bool BeforeRoot(double value, int exponent)
        {
            CountEvaluation();
            var score = useNoise ? _precise.Evaluate(1, value, 0, exponent) : _precise.Evaluate(value, 1, exponent, 0);
            return Math.Sign(score) == Math.Sign(endpoint.Score);
        }

        var high = -128;
        if (BeforeRoot(1, high))
        {
            solution = default;
            return false;
        }

        // Even the ratio of the smallest and largest doubles exceeds 2^-2098.
        var low = -2098;
        if (!BeforeRoot(1, low))
        {
            throw new OverflowException("The smaller variance is outside the range of a double.");
        }

        while (high - low > 1)
        {
            var middle = low + (high - low) / 2;
            if (BeforeRoot(1, middle))
            {
                low = middle;
            }
            else
            {
                high = middle;
            }
        }

        var lower = 1.0;
        var upper = 2.0;
        while (Math.BitIncrement(lower) < upper)
        {
            var middle = (lower + upper) / 2;
            if (BeforeRoot(middle, low))
            {
                lower = middle;
            }
            else
            {
                upper = middle;
            }
        }

        solution = endpoint with { TinyComponent = upper, ComponentExponent = low };
        return true;
    }
}
