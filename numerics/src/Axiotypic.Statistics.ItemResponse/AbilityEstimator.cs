// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Works out the value and the error of each score from a likelihood and a prior.</summary>
internal static class AbilityEstimator
{
    // A normal curve that has fallen by this much is 9 standard deviations from its peak.
    private const double LogDensityRange = 40;

    // The largest value of p(1 − p)(1 − 2p) is one over this.
    private static readonly double s_momentRatio = 6 * Math.Sqrt(3);

    /// <summary>Scores one person.</summary>
    /// <param name="likelihood">The person's answers.</param>
    /// <param name="prior">The prior, which only the first two methods use.</param>
    /// <param name="method">A known method.</param>
    /// <param name="cancellationToken">Stops the calculation.</param>
    /// <returns>The score and its error, or NaN for both if there is no finite score.</returns>
    public static (double Value, double Error) Estimate(
        AbilityLikelihood likelihood, AbilityPrior prior, ScoreMethod method, CancellationToken cancellationToken)
    {
        return method switch
        {
            ScoreMethod.PosteriorMean => GetPosteriorMean(likelihood, prior, nodesPerError: 2, cancellationToken),
            ScoreMethod.PosteriorMode => GetPosteriorMode(likelihood, prior, cancellationToken),
            ScoreMethod.WeightedLikelihood => GetWeightedLikelihood(likelihood, cancellationToken),
            _ => GetMaximumLikelihood(likelihood),
        };
    }

    /// <summary>Gets the mean and the standard deviation of the posterior.</summary>
    /// <remarks>
    /// Each curve of the prior times the likelihood has one peak. The sum goes outward from that peak in equal steps, which
    /// is very accurate for a smooth curve that falls to zero on both sides.
    /// </remarks>
    /// <param name="likelihood">The person's answers.</param>
    /// <param name="prior">The prior.</param>
    /// <param name="nodesPerError">
    /// How many steps to take for each standard error, for the smallest error that these items and this curve can give.
    /// </param>
    /// <param name="cancellationToken">Stops the calculation.</param>
    internal static (double Value, double Error) GetPosteriorMean(
        AbilityLikelihood likelihood, AbilityPrior prior, int nodesPerError, CancellationToken cancellationToken)
    {
        if (likelihood.Count == 0)
        {
            return (prior.Mean, prior.StandardDeviation);
        }

        if (prior.Bend is { } bend)
        {
            return IntegrateBent(likelihood, bend, prior.Means[0], prior.Deviations[0], nodesPerError, cancellationToken);
        }

        var curves = new (double LogWeight, double Mean, double Variance)[prior.Weights.Length];
        var largest = double.NegativeInfinity;
        for (var i = 0; i < curves.Length; i++)
        {
            curves[i] = Integrate(likelihood, prior.LogWeights[i], prior.Means[i], prior.Deviations[i], nodesPerError,
                cancellationToken);
            largest = Math.Max(largest, curves[i].LogWeight);
        }

        var (total, mean) = (0.0, 0.0);
        foreach (var curve in curves)
        {
            var weight = Math.Exp(curve.LogWeight - largest);
            total += weight;
            mean += weight * curve.Mean;
        }

        mean /= total;
        var variance = 0.0;
        foreach (var curve in curves)
        {
            var distance = curve.Mean - mean;
            variance += Math.Exp(curve.LogWeight - largest) / total * (curve.Variance + distance * distance);
        }

        return (mean, Math.Sqrt(variance));
    }

    /// <summary>Splits the posterior into abilities with a weight each. The weights add up to one.</summary>
    /// <param name="likelihood">The person's answers.</param>
    /// <param name="prior">The prior.</param>
    /// <param name="nodesPerError">The number of steps per typical error. The default score takes 2.</param>
    /// <param name="cancellationToken">Stops the calculation.</param>
    internal static (double Ability, double Weight)[] GetPosterior(
        AbilityLikelihood likelihood, AbilityPrior prior, int nodesPerError, CancellationToken cancellationToken)
    {
        List<(double Ability, double Log)> nodes;
        if (prior.Bend is { } bend)
        {
            var (start, _, steps) = GetBentNodes(likelihood, bend, prior.Means[0], prior.Deviations[0], nodesPerError,
                cancellationToken);
            nodes = [.. steps.Select(node => (start + node.Offset, node.Log))];
        }
        else
        {
            nodes = [];
            for (var curve = 0; curve < prior.Weights.Length; curve++)
            {
                AddNodes(nodes, likelihood, prior.LogWeights[curve], prior.Means[curve], prior.Deviations[curve], nodesPerError,
                    cancellationToken);
            }
        }

        var highest = nodes.Max(node => node.Log);
        var total = nodes.Sum(node => Math.Exp(node.Log - highest));
        return [.. nodes.Select(node => (node.Ability, Math.Exp(node.Log - highest) / total))];
    }

    /// <summary>Gets the highest point of the posterior, and an error from its second derivative there.</summary>
    internal static (double Value, double Error) GetPosteriorMode(
        AbilityLikelihood likelihood, AbilityPrior prior, CancellationToken cancellationToken)
    {
        if (prior.Bend is { } bend)
        {
            return GetBentMode(likelihood, bend, prior.Means[0], prior.Deviations[0], cancellationToken);
        }

        var modes = new double[prior.Weights.Length];
        if (modes.Length == 1)
        {
            var mode = GetCurveMode(likelihood, prior.Means[0], prior.Deviations[0]);
            return (mode, 1 / Math.Sqrt(GetCurveInformation(likelihood, prior.Deviations[0], mode)));
        }

        // The posterior is a sum with one term for each curve of the prior, and each term has one peak. At the highest
        // point of the sum, some term is at least the highest term over the number of terms. Only look there.
        var logWeights = prior.LogWeights.ToArray();
        var means = prior.Means.ToArray();
        var deviations = prior.Deviations.ToArray();
        var highest = double.NegativeInfinity;
        for (var i = 0; i < modes.Length; i++)
        {
            modes[i] = GetCurveMode(likelihood, means[i], deviations[i]);
            highest = Math.Max(highest, GetTerm(i, modes[i]));
        }

        var floor = highest - Math.Log(modes.Length);
        var smallest = deviations.Min();
        var sharpest = 1 / (smallest * smallest);
        var flattest = 1 / (deviations.Max() * deviations.Max());
        var step = 0.5 / Math.Sqrt(likelihood.SumOfSquares / 4 + sharpest);
        var search = new PeakSearch(Evaluate, cancellationToken);
        for (var i = 0; i < modes.Length; i++)
        {
            if (GetTerm(i, modes[i]) >= floor)
            {
                var curve = i;
                search.Walk(modes[i], direction: -1, (ability, _) => GetTerm(curve, ability) < floor);
                search.Walk(modes[i], direction: 1, (ability, _) => GetTerm(curve, ability) < floor);
            }
        }

        var peak = search.GetHighest();
        return (peak, 1 / Math.Sqrt(GetPosteriorInformation(peak)));

        // The logarithm of one term, without the constant that all terms share.
        double GetTerm(int i, double ability) => GetLogPrior(i, ability) + likelihood.GetLogLikelihood(ability);

        double GetLogPrior(int i, double ability)
        {
            var distance = (ability - means[i]) / deviations[i];
            return logWeights[i] - Math.Log(deviations[i]) - distance * distance / 2;
        }

        PeakSearch.Point Evaluate(double ability)
        {
            var (value, slope, curvature) = GetPrior(ability);
            var information = likelihood.GetInformation(ability);
            var length = Math.Max(step, likelihood.GetStep(information, 1, sharpest));
            return new(value + likelihood.GetLogLikelihood(ability), slope + likelihood.GetSlope(ability),
                curvature - information, length,
                likelihood.GetLargestThirdDerivative(information) + GetLargestThirdDerivative(ability, length));
        }

        // The third derivative of the logarithm of a sum of curves is the third central moment of their slopes, minus three
        // times the covariance of their slopes and precisions. The ranges of the two over the step limit both.
        double GetLargestThirdDerivative(double ability, double length)
        {
            var (low, high) = (double.PositiveInfinity, double.NegativeInfinity);
            for (var i = 0; i < means.Length; i++)
            {
                var slope = (means[i] - ability) / (deviations[i] * deviations[i]);
                (low, high) = (Math.Min(low, slope), Math.Max(high, slope));
            }

            var precisions = sharpest - flattest;
            return GetLargestMoment(high - low + length * precisions, precisions);
        }

        // The logarithm of the prior and its first two derivatives.
        (double Value, double Slope, double Curvature) GetPrior(double ability)
        {
            var nearest = double.NegativeInfinity;
            for (var i = 0; i < means.Length; i++)
            {
                nearest = Math.Max(nearest, GetLogPrior(i, ability));
            }

            var (total, first, second) = (0.0, 0.0, 0.0);
            for (var i = 0; i < means.Length; i++)
            {
                var part = Math.Exp(GetLogPrior(i, ability) - nearest);
                var precision = 1 / (deviations[i] * deviations[i]);
                var slope = (means[i] - ability) * precision;
                total += part;
                first += part * slope;
                second += part * (slope * slope - precision);
            }

            first /= total;
            return (nearest + Math.Log(total), first, second / total - first * first);
        }

        // A mix of curves can be flat at its highest point, where rounding could give a negative value.
        double GetPosteriorInformation(double ability) =>
            Math.Max(likelihood.GetInformation(ability) - GetPrior(ability).Curvature, 0);
    }

    /// <summary>Gets the highest point of the posterior for a bent curve, which can have two peaks.</summary>
    private static (double Value, double Error) GetBentMode(AbilityLikelihood likelihood, BentNormal bend, double location,
        double scale, CancellationToken cancellationToken)
    {
        var sharpest = bend.LargestCurvature / (scale * scale);
        var thirdDerivative = bend.LargestThirdDerivative / (scale * scale * scale);
        var step = 0.5 / Math.Sqrt(likelihood.SumOfSquares / 4 + sharpest);
        var search = new PeakSearch(Evaluate, cancellationToken);
        var start = GetCurveMode(likelihood, location, scale);
        search.Walk(start, direction: -1, (ability, best) => IsFinished(ability, best, -1));
        search.Walk(start, direction: 1, (ability, best) => IsFinished(ability, best, 1));
        var peak = search.GetHighest();

        // The curve can be flat at its highest point, where rounding could give a negative value.
        return (peak, 1 / Math.Sqrt(Math.Max(-Evaluate(peak).SecondDerivative, 0)));

        PeakSearch.Point Evaluate(double ability)
        {
            var distance = (ability - location) / scale;
            var (value, slope, curvature) = bend.GetBendDerivatives(distance);
            var information = likelihood.GetInformation(ability);
            return new(likelihood.GetLogLikelihood(ability) + value - distance * distance / 2,
                likelihood.GetSlope(ability) + (slope - distance) / scale,
                (curvature - 1) / (scale * scale) - information,
                Math.Max(step, likelihood.GetStep(information, 1, sharpest)),
                likelihood.GetLargestThirdDerivative(information) + thirdDerivative);
        }

        bool IsFinished(double ability, double best, int direction) =>
            GetBentLogDensity(likelihood, bend, location, scale, ability) < best - PeakSearch.Rise &&
            OnlyFalls(likelihood, bend, location, scale, ability, direction);
    }

    /// <summary>
    /// Gets the highest point of the likelihood times the square root of the information, and an error from the
    /// information there.
    /// </summary>
    internal static (double Value, double Error) GetWeightedLikelihood(
        AbilityLikelihood likelihood, CancellationToken cancellationToken)
    {
        if (likelihood.Count == 0)
        {
            return (double.NaN, double.NaN);
        }

        // The likelihood alone has one peak, but items that lie far apart give the information several. Each item takes at
        // most a quarter of its squared discrimination from the second derivative, and half the logarithm of the information
        // takes at most a quarter of the largest one. Half of one over the square root of that total is the shortest step.
        var step = 1 / Math.Sqrt(likelihood.SumOfSquares + likelihood.Steepest * likelihood.Steepest);

        // The information is a sum with one term for each item. The logarithm of a term has a slope from −a to a, a second
        // derivative from −a²/2 to 0, and a third derivative of at most 2a³ / (6√3).
        var steepest = likelihood.Steepest;
        var largestChange = GetLargestMoment(2 * steepest, steepest * steepest / 2)
            + 2 * steepest * steepest * steepest / s_momentRatio;
        var search = new PeakSearch(Evaluate, cancellationToken);

        // If the answers are all the same, the highest point is near or beyond the last item in the direction they point.
        var start = likelihood.HasPeak ? GetPeak(likelihood)
            : likelihood.YesCount > 0 ? likelihood.Hardest : likelihood.Easiest;
        search.Walk(start, direction: -1, (ability, best) => IsFinished(ability, best, -1));
        search.Walk(start, direction: 1, (ability, best) => IsFinished(ability, best, 1));
        var peak = search.GetHighest();
        return (peak, GetError(likelihood, peak));

        PeakSearch.Point Evaluate(double ability)
        {
            // At most, the likelihood takes the information from the second derivative and half its logarithm takes the
            // information of the strongest item. Together that is less than twice the information.
            var (logInformation, slope, curvature) = likelihood.GetLogInformation(ability);
            var information = Math.Exp(logInformation);
            return new(likelihood.GetLogLikelihood(ability) + logInformation / 2, likelihood.GetSlope(ability) + slope / 2,
                curvature / 2 - information, Math.Max(step, likelihood.GetStep(information, 2, 0)),
                likelihood.GetLargestThirdDerivative(information) + largestChange / 2);
        }

        bool IsFinished(double ability, double best, int direction)
        {
            // Going away from its peak, the likelihood only falls. If the answers are all the same it can also rise
            // toward one, whose logarithm is zero.
            var rises = !likelihood.HasPeak && (direction > 0) == (likelihood.YesCount > 0);
            var bound = (rises ? 0 : likelihood.GetLogLikelihood(ability))
                + likelihood.GetLogInformation(ability, direction).Value / 2;
            return bound < best - PeakSearch.Rise;
        }
    }

    /// <summary>Gets the highest point of the likelihood, and an error from the information there.</summary>
    internal static (double Value, double Error) GetMaximumLikelihood(AbilityLikelihood likelihood)
    {
        if (!likelihood.HasPeak)
        {
            return (double.NaN, double.NaN);
        }

        var peak = GetPeak(likelihood);
        return (peak, GetError(likelihood, peak));
    }

    private static double GetPeak(AbilityLikelihood likelihood)
    {
        var (lower, upper) = likelihood.GetPeakRange();
        return PeakSearch.SolveFalling(likelihood.GetLogSlopeRatio, lower, upper);
    }

    // The largest third central moment of a value with a given range, plus three times its largest covariance with another.
    private static double GetLargestMoment(double range, double otherRange) =>
        range * range * range / s_momentRatio + 3 * range * otherRange / 4;

    // The logarithm gives a finite error where the information itself would round to zero.
    private static double GetError(AbilityLikelihood likelihood, double ability) =>
        Math.Exp(-likelihood.GetLogInformation(ability).Value / 2);

    private static double GetCurveMode(AbilityLikelihood likelihood, double mean, double deviation)
    {
        var variance = deviation * deviation;

        // The slope of the likelihood falls as ability rises, so its value at the mean limits how far the mode can move.
        var end = mean + variance * likelihood.GetSlope(mean);
        return PeakSearch.SolveFalling(ability => likelihood.GetSlope(ability) - (ability - mean) / variance,
            Math.Min(mean, end), Math.Max(mean, end));
    }

    /// <summary>Gets the logarithm of a bent curve times the likelihood, without a constant.</summary>
    private static double GetBentLogDensity(AbilityLikelihood likelihood, BentNormal bend, double location, double scale,
        double ability)
    {
        var distance = (ability - location) / scale;
        return likelihood.GetLogLikelihood(ability) + bend.GetBend(distance) - distance * distance / 2;
    }

    /// <summary>
    /// Says whether a bent curve times the likelihood only falls from here on. The part without the bend is concave, so its
    /// slope only gets steeper. It is enough that it already falls faster than the bend can rise.
    /// </summary>
    private static bool OnlyFalls(AbilityLikelihood likelihood, BentNormal bend, double location, double scale, double ability,
        int direction) =>
        direction * (likelihood.GetSlope(ability) - (ability - location) / (scale * scale)) + bend.LargestSlope / scale <= 0;

    /// <summary>Adds up a bent curve times the likelihood, and returns its mean and standard deviation.</summary>
    private static (double Value, double Error) IntegrateBent(AbilityLikelihood likelihood, BentNormal bend, double location,
        double scale, int nodesPerError, CancellationToken cancellationToken)
    {
        var (start, highest, nodes) = GetBentNodes(likelihood, bend, location, scale, nodesPerError, cancellationToken);
        var (total, first, second) = (0.0, 0.0, 0.0);
        foreach (var (offset, log) in nodes)
        {
            var density = Math.Exp(log - highest);
            total += density;
            first += density * offset;
            second += density * offset * offset;
        }

        var center = first / total;
        return (start + center, Math.Sqrt(second / total - center * center));
    }

    /// <summary>Takes equal steps over a bent curve times the likelihood, and gets the logarithm at each.</summary>
    private static (double Start, double Highest, List<(double Offset, double Log)> Nodes) GetBentNodes(
        AbilityLikelihood likelihood, BentNormal bend, double location, double scale, int nodesPerError,
        CancellationToken cancellationToken)
    {
        // Neither the curve, a single steep item nor the bend can change faster than this step can follow. The bend has its
        // nearest pole at π / 2 from the real line, like an item with a discrimination of 2.
        var sharpest = Math.Max(Math.Sqrt(likelihood.SumOfSquares / 4 + bend.LargestCurvature / (scale * scale)),
            Math.Max(likelihood.Steepest, 2 / scale));
        var step = 1 / (nodesPerError * sharpest);
        var start = GetCurveMode(likelihood, location, scale);
        var highest = GetBentLogDensity(likelihood, bend, location, scale, start);
        var nodes = new List<(double Offset, double Log)> { (0, highest) };
        foreach (var direction in (ReadOnlySpan<int>)[-1, 1])
        {
            for (var i = 1L; ; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var offset = direction * (i * step);
                var log = GetBentLogDensity(likelihood, bend, location, scale, start + offset);
                if (highest - log > LogDensityRange && OnlyFalls(likelihood, bend, location, scale, start + offset, direction))
                {
                    break;
                }

                highest = Math.Max(highest, log);
                nodes.Add((offset, log));
            }
        }

        return (start, highest, nodes);
    }

    /// <summary>Takes equal steps over one normal curve times the likelihood, and adds the logarithm of each step's share.</summary>
    private static void AddNodes(List<(double Ability, double Log)> nodes, AbilityLikelihood likelihood, double logWeight,
        double mean, double deviation, int nodesPerError, CancellationToken cancellationToken)
    {
        var step = GetStep(likelihood, deviation, nodesPerError);
        var logScale = logWeight + Math.Log(step / deviation);
        var mode = GetCurveMode(likelihood, mean, deviation);
        var peak = GetLogDensity(mode);
        nodes.Add((mode, logScale + peak));
        foreach (var direction in (ReadOnlySpan<int>)[-1, 1])
        {
            for (var i = 1L; ; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var ability = mode + direction * (i * step);
                var log = GetLogDensity(ability);
                if (peak - log > LogDensityRange)
                {
                    break;
                }

                nodes.Add((ability, logScale + log));
            }
        }

        double GetLogDensity(double ability)
        {
            var distance = (ability - mean) / deviation;
            return likelihood.GetLogLikelihood(ability) - distance * distance / 2;
        }
    }

    /// <summary>Gets a step so short that neither the curve nor a single steep item changes much over it.</summary>
    private static double GetStep(AbilityLikelihood likelihood, double deviation, int nodesPerError) => 1 / (nodesPerError *
        Math.Max(Math.Sqrt(likelihood.SumOfSquares / 4 + 1 / (deviation * deviation)), likelihood.Steepest));

    private static double GetCurveInformation(AbilityLikelihood likelihood, double deviation, double ability) =>
        likelihood.GetInformation(ability) + 1 / (deviation * deviation);

    /// <summary>Adds up one curve of the prior times the likelihood.</summary>
    private static (double LogWeight, double Mean, double Variance) Integrate(AbilityLikelihood likelihood, double logWeight,
        double mean, double deviation, int nodesPerError, CancellationToken cancellationToken)
    {
        var mode = GetCurveMode(likelihood, mean, deviation);
        var peak = GetLogDensity(mode);

        var step = GetStep(likelihood, deviation, nodesPerError);
        var (total, first, second) = (1.0, 0.0, 0.0);
        foreach (var direction in (ReadOnlySpan<int>)[-1, 1])
        {
            for (var i = 1L; ; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var offset = direction * (i * step);
                var fall = peak - GetLogDensity(mode + offset);
                if (fall > LogDensityRange)
                {
                    break;
                }

                var density = Math.Exp(-fall);
                total += density;
                first += density * offset;
                second += density * offset * offset;
            }
        }

        var center = first / total;
        return (logWeight - Math.Log(deviation) + peak + Math.Log(total * step), mode + center,
            second / total - center * center);

        double GetLogDensity(double ability)
        {
            var distance = (ability - mean) / deviation;
            return likelihood.GetLogLikelihood(ability) - distance * distance / 2;
        }
    }
}
