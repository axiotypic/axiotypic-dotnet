// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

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

    internal override bool AreWithinLimits() =>
        _means.All(mean => Math.Abs(mean) <= AbilityPrior.MaximumMean) &&
        _deviations.All(deviation => deviation is >= SmallestDeviation and <= AbilityPrior.MaximumDeviation);

    internal override (int Curve, double Share) FindLeastSettled(FitData data, MarginalLikelihood likelihood)
    {
        // Known abilities would give an information of 1 for each person and each function. Not knowing them takes away the
        // variances and the covariance of the two functions over the nodes of the person.
        var spreads = new (double First, double Cross, double Second)[Count];
        var functions = new (double[] First, double[] Second)[Count];
        for (var curve = 0; curve < functions.Length; curve++)
        {
            functions[curve] = (new double[likelihood.NodeCount], new double[likelihood.NodeCount]);
            WriteDerivatives(curve, likelihood.Abilities, functions[curve].First, functions[curve].Second);
        }

        for (var person = 0; person < data.PersonCount; person++)
        {
            var curve = data.Groups[person];
            var weights = likelihood.GetWeights(person);
            var first = functions[curve].First.AsSpan(likelihood.GetFirstNode(person), weights.Length);
            var second = functions[curve].Second.AsSpan(likelihood.GetFirstNode(person), weights.Length);
            var (firstMean, secondMean) = (TensorPrimitives.Dot(weights, first), TensorPrimitives.Dot(weights, second));
            for (var node = 0; node < weights.Length; node++)
            {
                var (x, y) = (first[node] - firstMean, second[node] - secondMean);
                spreads[curve].First += weights[node] * x * x;
                spreads[curve].Cross += weights[node] * x * y;
                spreads[curve].Second += weights[node] * y * y;
            }
        }

        // The smallest eigenvalue of what is left for the average person.
        var shares = spreads.Select((spread, curve) =>
        {
            var people = data.GroupCounts[curve];
            var (first, cross, second) = (1 - spread.First / people, spread.Cross / people, 1 - spread.Second / people);
            return (first + second) / 2 - Math.Sqrt((first - second) * (first - second) / 4 + cross * cross);
        }).ToArray();
        var least = Array.IndexOf(shares, shares.Min());
        return (least, shares[least]);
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

    /// <inheritdoc/>
    /// <remarks>
    /// If two parts of the scale have only one group in common, one of them can turn around the mean of that group while the
    /// other stays. If they have two groups in common, directly or through other parts, they must turn together. So leave out
    /// each group in turn, and join the sets that the other groups still link every time.
    /// </remarks>
    internal override void LinkDirections(FitData data, LinkedSets sets)
    {
        if (Count == 1)
        {
            return;
        }

        var answered = GetGroupsOfSets(data, sets);
        var parts = answered.Select(pair => pair.Set).Distinct().ToDictionary(set => set, _ => new List<int>());
        for (var without = 0; without < Count; without++)
        {
            var linked = new LinkedSets(data.ItemCount + Count);
            foreach (var (set, group) in answered)
            {
                if (group != without)
                {
                    linked.Link(set, data.ItemCount + group);
                }
            }

            foreach (var (set, places) in parts)
            {
                places.Add(linked.Find(set));
            }
        }

        foreach (var together in parts.GroupBy(part => string.Join(' ', part.Value), part => part.Key))
        {
            foreach (var set in together)
            {
                sets.Link(together.First(), set);
            }
        }
    }

    internal override (AbilityCurves Curves, ItemValues Items) Turn(FitData data, ItemValues items, LinkedSets sets,
        bool[] isReversed)
    {
        // Within a part, ability θ becomes θ + shift or −θ + shift. Two parts must put the group that they have in common in
        // the same place. So keep one group where it is, and go from there to its parts, to their other groups, and so on.
        var answered = GetGroupsOfSets(data, sets);
        var means = new double[Count];
        var shifts = new double[data.ItemCount];
        Array.Fill(means, double.NaN);
        Array.Fill(shifts, double.NaN);
        means[_fixed] = _means[_fixed];
        for (var isDone = false; !isDone;)
        {
            isDone = true;
            foreach (var (set, group) in answered)
            {
                var turned = isReversed[set] ? -_means[group] : _means[group];
                if (double.IsNaN(shifts[set]) && !double.IsNaN(means[group]))
                {
                    shifts[set] = means[group] - turned;
                    isDone = false;
                }
                else if (double.IsNaN(means[group]) && !double.IsNaN(shifts[set]))
                {
                    means[group] = turned + shifts[set];
                    isDone = false;
                }
            }
        }

        double[] slopes = [.. items.Slopes.Select((slope, item) => isReversed[sets.Find(item)] ? -slope : slope)];
        return Reset(data, means, _deviations, new ItemValues(slopes,
            [.. items.Intercepts.Select((intercept, item) => intercept - slopes[item] * shifts[sets.Find(item)])]));
    }

    internal override ItemValues Standardize(ItemValues items) => items;

    internal override AbilityPrior CreatePrior(FitData data) => Count == 1
        ? AbilityPrior.StandardNormal
        : AbilityPrior.Mixture(data.GroupCounts.Select(count => (double)count), _means, _deviations);

    /// <summary>Gets each pair of a set of items and a group that answered it.</summary>
    private static (int Set, int Group)[] GetGroupsOfSets(FitData data, LinkedSets sets) =>
    [
        .. Enumerable.Range(0, data.PersonCount)
            .Select(person => (Set: sets.Find(data.PersonItems[data.PersonStarts[person]]), Group: data.Groups[person]))
            .Distinct(),
    ];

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
