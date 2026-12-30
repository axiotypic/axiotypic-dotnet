// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>A normal curve for each group, on a scale where ability has a mean of 0 and a standard deviation of 1 over everyone.</summary>
/// <remarks>
/// <para>
/// The answers do not settle the scale. If every group and every item moves in the same way, the likelihood stays the same. So
/// a step keeps the largest group where it is and moves the others beside it. Then the scale is reset.
/// </para>
/// <para>
/// The two functions of a free curve are <c>z</c> and <c>(z² − 1) / √2</c>, where <c>z</c> is the distance from the mean in
/// standard deviations of the group. Their variances are 1 and they are not correlated.
/// </para>
/// </remarks>
internal sealed class NormalCurves : AbilityCurves
{
    /// <summary>
    /// The smallest standard deviation of a group. The best one can be zero if the people in a group give very similar
    /// answers. A fit that comes down to this value is on its way there, and each step would need more nodes than the last.
    /// </summary>
    private const double SmallestDeviation = 0.05;

    private static readonly double s_root = Math.Sqrt(2);

    private readonly double[] _means;
    private readonly double[] _deviations;
    private readonly int _fixed;

    /// <param name="means">The mean of each curve.</param>
    /// <param name="deviations">The standard deviation of each curve.</param>
    /// <param name="fixedCurve">The curve that stays where it is during a step.</param>
    internal NormalCurves(double[] means, double[] deviations, int fixedCurve)
    {
        _means = means;
        _deviations = deviations;
        _fixed = fixedCurve;
    }

    internal ReadOnlySpan<double> Means => _means;

    internal ReadOnlySpan<double> Deviations => _deviations;

    internal override int Count => _means.Length;

    internal override int FreeCount => _means.Length - 1;

    internal override double Range
    {
        get
        {
            var range = MarginalLikelihood.Range;
            for (var curve = 0; curve < _means.Length; curve++)
            {
                range = Math.Max(range, Math.Abs(_means[curve]) + MarginalLikelihood.Range * _deviations[curve]);
            }

            return range;
        }
    }

    internal override ItemFitError Unresolved => ItemFitError.UnresolvedGroup;

    /// <summary>Creates a curve for each group, all with a mean of 0 and a standard deviation of 1.</summary>
    internal static NormalCurves Create(FitData data)
    {
        var deviations = new double[data.GroupCounts.Length];
        Array.Fill(deviations, 1);
        return new NormalCurves(new double[deviations.Length], deviations, Array.IndexOf(data.GroupCounts, data.GroupCounts.Max()));
    }

    internal override bool AreWithinLimits(out int curve)
    {
        for (curve = 0; curve < _means.Length; curve++)
        {
            if (!(Math.Abs(_means[curve]) <= AbilityPrior.MaximumMean &&
                _deviations[curve] is >= SmallestDeviation and <= AbilityPrior.MaximumDeviation))
            {
                return false;
            }
        }

        curve = -1;
        return true;
    }

    internal override int GetFreePlace(int curve) => curve == _fixed ? -1 : curve < _fixed ? curve : curve - 1;

    internal override int GetFreeCurve(int place) => place < _fixed ? place : place + 1;

    internal override void WriteLogDensity(int curve, ReadOnlySpan<double> abilities, Span<double> log)
    {
        var (mean, deviation) = (_means[curve], _deviations[curve]);
        var constant = 0.5 * Math.Log(2 * Math.PI) + Math.Log(deviation);
        for (var node = 0; node < log.Length; node++)
        {
            var distance = (abilities[node] - mean) / deviation;
            log[node] = -constant - 0.5 * distance * distance;
        }
    }

    internal override void WriteDerivatives(int curve, ReadOnlySpan<double> abilities, Span<double> first, Span<double> second)
    {
        for (var node = 0; node < abilities.Length; node++)
        {
            var distance = (abilities[node] - _means[curve]) / _deviations[curve];
            first[node] = distance;
            second[node] = (distance * distance - 1) / s_root;
        }
    }

    internal override (double First, double Cross, double Second) GetInformation(int curve) => (1, 0, 1);

    internal override (AbilityCurves Curves, ItemValues Items, double Change) Improve(FitData data, MarginalLikelihood likelihood,
        ItemValues items)
    {
        // Each group takes the mean and the spread of its people, given their answers.
        var means = new double[Count];
        var deviations = new double[Count];
        for (var person = 0; person < data.PersonCount; person++)
        {
            means[data.Groups[person]] += likelihood.Means[person];
        }

        for (var curve = 0; curve < means.Length; curve++)
        {
            means[curve] /= data.GroupCounts[curve];
        }

        for (var person = 0; person < data.PersonCount; person++)
        {
            var group = data.Groups[person];
            var distance = likelihood.Means[person] - means[group];
            deviations[group] += likelihood.Variances[person] + distance * distance;
        }

        for (var curve = 0; curve < means.Length; curve++)
        {
            deviations[curve] = Math.Sqrt(deviations[curve] / data.GroupCounts[curve]);
        }

        var (curves, scaled) = Reset(data, means, deviations, items);
        var change = 0.0;
        for (var curve = 0; curve < means.Length; curve++)
        {
            change = Math.Max(change, Math.Abs(curves._means[curve] - _means[curve]));
            change = Math.Max(change, Math.Abs(curves._deviations[curve] - _deviations[curve]));
        }

        return (curves, scaled, change);
    }

    internal override (AbilityCurves Curves, ItemValues Items) Move(FitData data, ReadOnlySpan<double> move, double share,
        ItemValues items)
    {
        if (FreeCount == 0)
        {
            return (this, items);
        }

        double[] means = [.. _means];
        double[] deviations = [.. _deviations];
        for (var place = 0; place < FreeCount; place++)
        {
            var curve = GetFreeCurve(place);
            means[curve] += share * move[2 * place] * _deviations[curve];
            deviations[curve] *= Math.Exp(share * move[2 * place + 1] / s_root);
        }

        return Reset(data, means, deviations, items);
    }

    internal override AbilityCurves Reverse() => new NormalCurves([.. _means.Select(mean => -mean)], _deviations, _fixed);

    internal override ItemValues Standardize(ItemValues items) => items;

    internal override AbilityPrior CreatePrior(FitData data) => Count == 1
        ? AbilityPrior.StandardNormal
        : AbilityPrior.Mixture(data.GroupCounts.Select(count => (double)count), _means, _deviations);

    /// <summary>Moves the zero and the unit of ability, so that everyone together has a mean of 0 and a deviation of 1.</summary>
    private (NormalCurves Curves, ItemValues Items) Reset(FitData data, double[] means, double[] deviations, ItemValues items)
    {
        var center = 0.0;
        for (var curve = 0; curve < means.Length; curve++)
        {
            center += data.GroupCounts[curve] * means[curve];
        }

        center /= data.PersonCount;
        var squares = 0.0;
        for (var curve = 0; curve < means.Length; curve++)
        {
            var distance = means[curve] - center;
            squares += data.GroupCounts[curve] * (deviations[curve] * deviations[curve] + distance * distance);
        }

        var spread = Math.Sqrt(squares / data.PersonCount);
        var scaled = new ItemValues([.. items.Slopes.Select(slope => slope * spread)],
            [.. items.Intercepts.Select((intercept, item) => intercept + center * items.Slopes[item])]);
        return means.Length == 1 ? (this, scaled) : (
            new NormalCurves([.. means.Select(mean => (mean - center) / spread)],
                [.. deviations.Select(deviation => deviation / spread)], _fixed), scaled);
    }
}
