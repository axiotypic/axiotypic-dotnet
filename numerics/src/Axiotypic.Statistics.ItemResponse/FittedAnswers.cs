// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>The answers behind a fit, with the weights of the people at the values of that fit.</summary>
/// <remarks>
/// A check needs the answers again, because a fit does not keep them. The number of answers to each item and the likelihood
/// show most changes to them, but not all. In a Rasch fit, two people can swap answers and keep the likelihood.
/// </remarks>
internal sealed class FittedAnswers
{
    // Two sums over the same answers at the same values differ by rounding alone. One changed answer among a million still
    // changes the logarithm of the likelihood by more than this share.
    private const double MostDifference = 1e-9;

    private FittedAnswers(FitData data, ItemValues values, AbilityCurves curves, MarginalLikelihood likelihood, int[] places,
        string[] names)
    {
        Data = data;
        Values = values;
        Curves = curves;
        Likelihood = likelihood;
        Places = places;
        Names = names;
    }

    internal FitData Data { get; }

    /// <summary>The values of the items of <see cref="Data"/>, on the scale of <see cref="Curves"/>.</summary>
    internal ItemValues Values { get; }

    internal AbilityCurves Curves { get; }

    internal MarginalLikelihood Likelihood { get; }

    /// <summary>The place in <see cref="ItemFit.Items"/> of each item of <see cref="Data"/>.</summary>
    internal int[] Places { get; }

    /// <summary>The name of each item of <see cref="Data"/>.</summary>
    internal string[] Names { get; }

    /// <summary>Moves an ability from the scale of the fit to the scale of the nodes.</summary>
    internal double ToGrid(double ability) =>
        Curves is BentCurve { Shape: var shape } ? shape.Mean + shape.Deviation * ability : ability;

    /// <summary>Weighs the people again.</summary>
    /// <exception cref="ArgumentException">The answers or the groups are not the ones that were fitted.</exception>
    internal static FittedAnswers Create(ItemFit fit, ItemResponses responses, IReadOnlyDictionary<string, string>? groups,
        int workers, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(responses);
        ReplicateLoop.ValidateWorkers(workers);
        cancellationToken.ThrowIfCancellationRequested();

        var (kept, places) = FindItems(fit, responses);
        var data = FitData.Create(responses, kept, FindGroups(fit, responses, groups), Math.Max(1, fit.Groups.Count),
            cancellationToken);
        for (var item = 0; item < places.Length; item++)
        {
            var fitted = fit.Items[places[item]];
            if (data.ItemStarts[item + 1] - data.ItemStarts[item] != fitted.AnswerCount || data.YesCounts[item] != fitted.YesCount)
            {
                throw new ArgumentException(
                    $"The answers to the item {MessageText.Describe(fitted.Name)} are not the ones that were fitted.",
                    nameof(responses));
            }
        }

        var (curves, values) = GetCurves(fit, places);

        // Start with nodes half as far apart as in a fit. The curve that describes an item best can be steeper than that of the
        // model.
        var likelihood = new MarginalLikelihood(data, 2 * ItemFitSettings.Default.Half, curves.Range, workers);
        var logLikelihood = likelihood.Evaluate(values, curves, cancellationToken);
        while (likelihood.IsTooCoarse(values.LargestSlope))
        {
            likelihood = new MarginalLikelihood(data, 2 * likelihood.Density, curves.Range, workers, likelihood);
            logLikelihood = likelihood.Evaluate(values, curves, cancellationToken);
        }

        if (!(Math.Abs(logLikelihood - fit.LogLikelihood) <= MostDifference * Math.Abs(fit.LogLikelihood)))
        {
            throw new ArgumentException(fit.Groups.Count > 1
                ? "The answers or the groups are not the ones that were fitted."
                : "The answers are not the ones that were fitted.", nameof(responses));
        }

        likelihood.CountAnswers(cancellationToken);
        return new FittedAnswers(data, values, curves, likelihood, places, [.. places.Select(place => fit.Items[place].Name)]);
    }

    /// <summary>Weighs the people on nodes half as far apart.</summary>
    internal FittedAnswers Refine(int workers, CancellationToken cancellationToken)
    {
        var likelihood = new MarginalLikelihood(Data, 2 * Likelihood.Density, Curves.Range, workers, Likelihood);
        likelihood.Evaluate(Values, Curves, cancellationToken);
        return new FittedAnswers(Data, Values, Curves, likelihood, Places, Names);
    }

    /// <summary>Finds the items of the fit among the answers, in the order of the answers.</summary>
    private static (int[] Kept, int[] Places) FindItems(ItemFit fit, ItemResponses responses)
    {
        var placeOf = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var item = 0; item < fit.Items.Count; item++)
        {
            placeOf.Add(fit.Items[item].Name, item);
        }

        var setAside = fit.Unresolved.Select(item => item.Name).ToHashSet(StringComparer.Ordinal);
        var (kept, places) = (new List<int>(), new List<int>());
        for (var item = 0; item < responses.Items.Count; item++)
        {
            var name = responses.Items[item];
            if (placeOf.TryGetValue(name, out var place))
            {
                kept.Add(item);
                places.Add(place);
            }
            else if (!setAside.Contains(name))
            {
                throw new ArgumentException($"The fit has no item {MessageText.Describe(name)}.", nameof(responses));
            }
        }

        if (kept.Count < fit.Items.Count)
        {
            var missing = fit.Items[Enumerable.Range(0, fit.Items.Count).Except(places).First()].Name;
            throw new ArgumentException($"There are no answers to the item {MessageText.Describe(missing)}.", nameof(responses));
        }

        return ([.. kept], [.. places]);
    }

    /// <summary>Gets the place in <see cref="ItemFit.Groups"/> of each person's group, or null if one curve serves everyone.</summary>
    private static int[]? FindGroups(ItemFit fit, ItemResponses responses, IReadOnlyDictionary<string, string>? groups)
    {
        if (groups is null)
        {
            return fit.Groups.Count <= 1
                ? null
                : throw new ArgumentException("The fit has groups. Pass the group of each person.", nameof(groups));
        }

        if (fit.Groups.Count == 0)
        {
            throw new ArgumentException("The fit has no groups.", nameof(groups));
        }

        var groupOfPerson = ItemResponseModel.ReadGroups(responses, groups, out var names);
        var places = new int[names.Length];
        for (var group = 0; group < names.Length; group++)
        {
            places[group] = fit.Groups.Index().Where(entry => entry.Item.Name == names[group]).Select(entry => entry.Index)
                .DefaultIfEmpty(-1).First();
            if (places[group] < 0)
            {
                throw new ArgumentException($"The fit has no group {MessageText.Describe(names[group])}.", nameof(groups));
            }
        }

        return [.. groupOfPerson.Select(group => places[group])];
    }

    /// <summary>Gets the curves of the fit, and the values of the items on their scale.</summary>
    private static (AbilityCurves Curves, ItemValues Values) GetCurves(ItemFit fit, int[] places)
    {
        double[] slopes = [.. places.Select(place => fit.Items[place].Discrimination)];
        double[] intercepts = [.. places.Select(place => -fit.Items[place].Discrimination * fit.Items[place].Difficulty)];
        if (fit.Bank.Prior.Bend is { } shape)
        {
            // Undo BentCurve.Standardize.
            slopes = [.. slopes.Select(slope => slope / shape.Deviation)];
            return (new BentCurve(shape), new ItemValues(slopes,
                [.. intercepts.Select((intercept, item) => intercept - shape.Mean * slopes[item])]));
        }

        return (fit.Groups.Count > 1
            ? new NormalCurves([.. fit.Groups.Select(group => group.Mean)],
                [.. fit.Groups.Select(group => group.StandardDeviation)], fixedCurve: 0)
            : new NormalCurves([0], [1], fixedCurve: 0), new ItemValues(slopes, intercepts));
    }
}
