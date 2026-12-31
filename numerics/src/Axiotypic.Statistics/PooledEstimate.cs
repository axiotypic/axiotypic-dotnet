// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>Combines the estimates of one effect from several studies, and measures how much the studies differ.</summary>
/// <remarks>
/// Each study gives an estimate on the same scale, such as a mean difference or a log odds ratio, and its standard
/// error. The studies must be independent. Pooling cannot correct a bias that the studies share, or make up for studies
/// that were never published.
/// </remarks>
public static class PooledEstimate
{
    // Far enough below the largest double that no sum over the studies can overflow.
    private const double LargestDistance = 1e300;

    /// <summary>Pools the estimates by the random-effects method of DerSimonian and Laird (1986).</summary>
    /// <remarks>
    /// The method assumes that the true effect differs between studies, around an average that it estimates. It first
    /// estimates the standard deviation of the true effects from how far the estimates lie apart. It then weights each
    /// study by one over the sum of its squared standard error and the square of that standard deviation. If the studies
    /// differ no more than chance explains, the standard deviation is 0 and the most precise studies get the most weight.
    /// See https://doi.org/10.1016/0197-2456(86)90046-2.
    /// </remarks>
    /// <param name="estimates">The estimate of each study. For a ratio, use its logarithm.</param>
    /// <param name="standardErrors">The standard error of each estimate, in the same order.</param>
    /// <exception cref="ArgumentException">There are fewer than two studies, or the spans differ in length.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// An estimate is missing or infinite. A standard error is missing, infinite or not above 0. An estimate is more than
    /// 1e300 from the most precise one.
    /// </exception>
    /// <example>
    /// <code>
    /// using Axiotypic.Statistics;
    ///
    /// // The same difference, measured by four studies.
    /// var pooled = PooledEstimate.DerSimonianLaird(
    ///     estimates: [2.0, 3.0, 7.0, 4.0], standardErrors: [1.0, 1.0, 1.0, 1.0]);
    /// var average = pooled.Estimate; // 4
    /// var spread = pooled.BetweenStudyStandardDeviation; // About 1.91
    /// var (lower, upper) = pooled.GetHartungKnappInterval(); // About 0.56 to 7.44
    /// </code>
    /// </example>
    public static PooledEstimateResult DerSimonianLaird(
        ReadOnlySpan<double> estimates, ReadOnlySpan<double> standardErrors)
    {
        Validate(estimates, standardErrors);

        // Measure each estimate from the most precise one. Equal estimates then give exactly their common value.
        var (first, second) = FindMostPrecise(standardErrors);
        var origin = estimates[first];
        for (var i = 0; i < estimates.Length; i++)
        {
            if (Math.Abs(estimates[i] - origin) > LargestDistance)
            {
                throw new ArgumentOutOfRangeException(nameof(estimates), estimates[i],
                    $"The estimate at index {i} is too far from the one at index {first}.");
            }
        }

        var (q, inconsistency, deviation) = MeasureSpread(estimates, standardErrors, first, second);

        // The smallest total error scales the weights, so that no weight is above one and one of them is one.
        var smallest = double.Hypot(standardErrors[first], deviation);
        var total = 0.0;
        foreach (var error in standardErrors)
            total += Square(smallest / double.Hypot(error, deviation));

        var shift = 0.0;
        for (var i = 0; i < estimates.Length; i++)
            shift += Square(smallest / double.Hypot(standardErrors[i], deviation)) / total * (estimates[i] - origin);

        // The method of Hartung and Knapp measures the scatter with the same weights. Dividing by the largest term keeps the
        // squares within range.
        var terms = new double[estimates.Length];
        var largest = 0.0;
        for (var i = 0; i < estimates.Length; i++)
        {
            terms[i] = smallest / double.Hypot(standardErrors[i], deviation) * (estimates[i] - origin - shift);
            largest = Math.Max(largest, Math.Abs(terms[i]));
        }

        var scatter = 0.0;
        if (largest > 0)
        {
            foreach (var term in terms)
                scatter += Square(term / largest);
        }

        var degreesOfFreedom = estimates.Length - 1;
        return new PooledEstimateResult
        {
            Estimate = origin + shift,
            StandardError = smallest / Math.Sqrt(total),
            HartungKnappStandardError = largest * Math.Sqrt(scatter / degreesOfFreedom / total),
            DegreesOfFreedom = degreesOfFreedom,
            Q = q,
            ISquared = inconsistency,
            BetweenStudyStandardDeviation = deviation,
        };
    }

    // With weights w = 1 / error², Q is the sum of w times the squared distance from the weighted mean. The variance
    // between studies is (Q − n + 1) / C, where C is Σw − Σw² / Σw. Written like that, C cancels when one study has nearly
    // all the weight, and the weights can overflow. Here they are relative to the second largest, so C is at least a half.
    private static (double Q, double Inconsistency, double Deviation) MeasureSpread(
        ReadOnlySpan<double> estimates, ReadOnlySpan<double> standardErrors, int first, int second)
    {
        var origin = estimates[first];
        var unit = standardErrors[second];
        var others = 0.0;
        var moment = 0.0;
        for (var i = 0; i < estimates.Length; i++)
        {
            if (i == first)
                continue;

            var weight = Square(unit / standardErrors[i]);
            others += weight;
            moment += weight * (estimates[i] - origin);
        }

        // The second largest weight over the largest is the square of this. If that rounds to zero, the first study alone
        // sets the mean.
        var ratio = standardErrors[first] / unit;
        var total = 1 + (Square(ratio) * others);
        var mean = Square(ratio) * moment / total;
        var c = others / total;

        // The distance from the mean of each study in its own standard errors, times the unit. None is longer than the
        // distance itself.
        var distances = new double[estimates.Length];
        distances[first] = ratio * moment / total;
        for (var i = 0; i < estimates.Length; i++)
        {
            if (i == first)
                continue;

            var relative = unit / standardErrors[i];
            distances[i] = relative * (estimates[i] - origin - mean);
            c += Square(relative) * (total - Square(ratio * relative)) / total;
        }

        var largest = 0.0;
        foreach (var distance in distances)
            largest = Math.Max(largest, Math.Abs(distance));
        if (largest == 0)
            return (0, 0, 0);

        var scatter = 0.0;
        foreach (var distance in distances)
            scatter += Square(distance / largest);

        var q = scatter * Square(largest / unit);
        var excess = scatter - ((estimates.Length - 1) * Square(unit / largest));
        return excess > 0 ? (q, excess / scatter, largest * Math.Sqrt(excess / c)) : (q, 0, 0);
    }

    private static (int First, int Second) FindMostPrecise(ReadOnlySpan<double> standardErrors)
    {
        var (first, second) = standardErrors[1] < standardErrors[0] ? (1, 0) : (0, 1);
        for (var i = 2; i < standardErrors.Length; i++)
        {
            if (standardErrors[i] < standardErrors[first])
                (first, second) = (i, first);
            else if (standardErrors[i] < standardErrors[second])
                second = i;
        }

        return (first, second);
    }

    private static double Square(double value) => value * value;

    private static void Validate(ReadOnlySpan<double> estimates, ReadOnlySpan<double> standardErrors)
    {
        if (estimates.Length < 2)
            throw new ArgumentException("There must be at least two studies.", nameof(estimates));
        if (standardErrors.Length != estimates.Length)
            throw new ArgumentException("There must be one standard error for each estimate.", nameof(standardErrors));

        for (var i = 0; i < estimates.Length; i++)
        {
            if (!double.IsFinite(estimates[i]))
            {
                throw new ArgumentOutOfRangeException(nameof(estimates), estimates[i],
                    $"The estimate at index {i} must be finite.");
            }

            if (!(standardErrors[i] > 0 && double.IsFinite(standardErrors[i])))
            {
                throw new ArgumentOutOfRangeException(nameof(standardErrors), standardErrors[i],
                    $"The standard error at index {i} must be positive and finite.");
            }
        }
    }
}
