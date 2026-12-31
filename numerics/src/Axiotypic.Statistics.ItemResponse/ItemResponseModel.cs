// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Runtime.InteropServices;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Finds the values of items from the answers of many people.</summary>
/// <remarks>
/// <para>
/// The fit looks for the values that make the answers most likely. It does not know the ability of any person, so it averages
/// over a normal curve with a mean of 0 and a standard deviation of 1. This is called marginal maximum likelihood.
/// </para>
/// <para>
/// People do not have to answer the same items, but it matters why they got different ones:
/// </para>
/// <list type="bullet">
/// <item><description>If chance decided, nothing needs to change.</description></item>
/// <item><description>
/// If age, grade or expected ability decided, give the fit a group for each person. Without the groups the difficulties can be
/// far off, and nothing in the result shows it.
/// </description></item>
/// <item><description>
/// If a score on the first items decided, include the answers to those first items. Do not make a group for the people who
/// went on to the same items. Their abilities do not follow a normal curve, and the difficulties can be far off.
/// </description></item>
/// </list>
/// </remarks>
public static class ItemResponseModel
{
    // RS0026 keeps a call from matching two overloads if a later release adds an optional parameter to one of them. The
    // groups are required and no other overload can take them, so the overloads stay distinct.
#pragma warning disable RS0026 // Do not add multiple public overloads with optional parameters
    /// <summary>Fits a model to the answers of people from one population.</summary>
    /// <remarks>
    /// <para>
    /// The fit sets aside an item that the answers cannot place, then starts again without it. <see cref="ItemFit.Unresolved"/>
    /// lists these items with the reasons.
    /// </para>
    /// <para>The result does not depend on the number of threads.</para>
    /// </remarks>
    /// <param name="responses">The answers.</param>
    /// <param name="model">The model. There is no default, because the choice changes what the values mean.</param>
    /// <param name="maxDegreeOfParallelism">The most threads at once, or −1 for no limit.</param>
    /// <param name="cancellationToken">Stops the fit.</param>
    /// <returns>The fit, or the reason why there is none.</returns>
    /// <exception cref="ArgumentException">
    /// More items are left after the first check than the fit can hold: 46,339 for a Rasch fit and 23,170 for a two-parameter
    /// fit. The limit is a little lower with several groups or an estimated shape.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The model is not known, or the number of threads is neither positive nor −1.
    /// </exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static ItemFitResult Fit(ItemResponses responses, ItemModel model, int maxDegreeOfParallelism = 1,
        CancellationToken cancellationToken = default) =>
        FitWith(ItemFitSettings.Default, responses, model, groups: null, AbilityShape.Normal, maxDegreeOfParallelism,
            cancellationToken);

    /// <summary>Fits a model to the answers of people from one population, with a choice of shape for their abilities.</summary>
    /// <remarks>
    /// <para>
    /// With <see cref="AbilityShape.Estimated"/>, the fit first uses a normal curve, and then estimates the shape from there.
    /// If ability is far from normal, this makes the values of the items more accurate. Run both shapes, and look closer if
    /// the items move. The curve can bend in only two ways, so the result can still be off.
    /// </para>
    /// <para>
    /// An item can have no place under a normal curve and have one under the estimated shape, or the other way round. The fit
    /// tries the shape that you ask for before it sets such an item aside.
    /// </para>
    /// <para>
    /// The fit fails with <see cref="ItemFitError.UnresolvedShape"/> if the answers do not settle the shape. This happens with
    /// few items or few people. A fit with an estimated shape gives no standard errors.
    /// </para>
    /// </remarks>
    /// <param name="responses">The answers.</param>
    /// <param name="model">The model. There is no default, because the choice changes what the values mean.</param>
    /// <param name="shape">The shape of the spread of ability.</param>
    /// <param name="maxDegreeOfParallelism">The most threads at once, or −1 for no limit.</param>
    /// <param name="cancellationToken">Stops the fit.</param>
    /// <returns>The fit, or the reason why there is none.</returns>
    /// <exception cref="ArgumentException">More items are left after the first check than the fit can hold.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The model or the shape is not known, or the number of threads is neither positive nor −1.
    /// </exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static ItemFitResult Fit(ItemResponses responses, ItemModel model, AbilityShape shape, int maxDegreeOfParallelism = 1,
        CancellationToken cancellationToken = default) =>
        FitWith(ItemFitSettings.Default, responses, model, groups: null, shape, maxDegreeOfParallelism, cancellationToken);

    /// <summary>Fits a model to the answers of people from several groups, each with its own normal curve of ability.</summary>
    /// <remarks>
    /// <para>
    /// Use groups if something other than the answers, such as age, decided who got which items. <see cref="ItemFit.Groups"/>
    /// holds the mean and the standard deviation of each group. Over everyone, ability still has a mean of 0 and a standard
    /// deviation of 1.
    /// </para>
    /// <para>
    /// The groups need items in common. If a group shares none with the others, directly or through a third group, the fit
    /// fails and names it.
    /// </para>
    /// <para>A fit with more than one group gives no standard errors.</para>
    /// </remarks>
    /// <param name="responses">The answers.</param>
    /// <param name="model">The model. There is no default, because the choice changes what the values mean.</param>
    /// <param name="groups">
    /// The group of each person, by the name of the person. It can hold people who have no answers, and the fit ignores them.
    /// </param>
    /// <param name="maxDegreeOfParallelism">The most threads at once, or −1 for no limit.</param>
    /// <param name="cancellationToken">Stops the fit.</param>
    /// <returns>The fit, or the reason why there is none.</returns>
    /// <exception cref="ArgumentException">A person has no group, or the name of a group is missing or empty.</exception>
    /// <inheritdoc cref="Fit(ItemResponses, ItemModel, int, CancellationToken)" path="/exception"/>
    public static ItemFitResult Fit(ItemResponses responses, ItemModel model, IReadOnlyDictionary<string, string> groups,
        int maxDegreeOfParallelism = 1, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(groups);

        return FitWith(ItemFitSettings.Default, responses, model, groups, AbilityShape.Normal, maxDegreeOfParallelism,
            cancellationToken);
    }
#pragma warning restore RS0026

    internal static ItemFitResult FitWith(ItemFitSettings settings, ItemResponses responses, ItemModel model,
        IReadOnlyDictionary<string, string>? groups, AbilityShape shape, int maxDegreeOfParallelism,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(responses);
        if (model is not (ItemModel.Rasch or ItemModel.TwoParameter))
        {
            throw new ArgumentOutOfRangeException(nameof(model), model, "The model is not known.");
        }

        if (shape is not (AbilityShape.Normal or AbilityShape.Estimated))
        {
            throw new ArgumentOutOfRangeException(nameof(shape), shape, "The shape is not known.");
        }

        ReplicateLoop.ValidateWorkers(maxDegreeOfParallelism);
        var groupNames = Array.Empty<string>();
        var groupOfPerson = groups is null ? null : ReadGroups(responses, groups, out groupNames);
        cancellationToken.ThrowIfCancellationRequested();

        var unresolved = new UnresolvedItem?[responses.Items.Count];
        var data = Arrange(GetPlaces(unresolved));
        var answerCounts = new int[unresolved.Length];
        var yesCounts = data.YesCounts;
        for (var item = 0; item < unresolved.Length; item++)
        {
            answerCounts[item] = data.ItemStarts[item + 1] - data.ItemStarts[item];
            if (Math.Min(yesCounts[item], answerCounts[item] - yesCounts[item]) < settings.FewestAnswers)
            {
                SetAside(item, UnresolvedReason.TooFewAnswers);
            }
        }

        var kept = GetPlaces(unresolved);
        ItemValues? start = null;
        var asideUnderShape = new List<int>();
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (kept.Length < data.ItemCount)
            {
                data = Arrange(kept);
            }

            // Setting an item aside can remove the last link of a group. Look for that before the number of items, because it
            // says more about what to do. If no item is left, there is nothing to link.
            if (kept.Length > 0 && !data.AreGroupsLinked(out var unlinked))
            {
                return Fail(ItemFitError.UnlinkedGroup, unlinked);
            }

            if (kept.Length < GetFewestItems(model))
            {
                return Fail(ItemFitError.TooFewItems);
            }

            if (model == ItemModel.TwoParameter && FindItemsInSmallSets(data) is { Count: > 0 } small)
            {
                foreach (var item in small)
                {
                    SetAside(kept[item], UnresolvedReason.FlatLikelihood);
                    start = start?.Without(item);
                }

                kept = GetPlaces(unresolved);
                continue;
            }

            var most = GetMostItems(model, shape == AbilityShape.Estimated ? 1 : data.GroupCounts.Length - 1);
            if (kept.Length > most)
            {
                throw new ArgumentException(
                    $"The fit would have {kept.Length} items. This model can be fitted to at most {most}.",
                    nameof(responses));
            }

            var fitter = CreateFitter(start, NormalCurves.Create(data));
            var error = fitter.Run();
            if (shape == AbilityShape.Estimated)
            {
                // Start from the normal fit if it settled every item. If it did not, the normal curve can be the cause, so try all
                // the items with the other shape too. If that gives an error, the first result says what to set aside.
                var isSettled = error is null && fitter.ItemToSetAside < 0;
                var bent = CreateFitter(isSettled ? fitter.Values : null, new BentCurve(new BentNormal(0, 0)));
                var bentError = bent.Run();
                if (isSettled || bentError is null)
                {
                    (fitter, error) = (bent, bentError);
                }
            }

            if (error is { } reason)
            {
                if (reason == ItemFitError.UnresolvedShape)
                {
                    // These items had no place under a shape that is not settled, which says nothing about them.
                    asideUnderShape.ForEach(item => unresolved[item] = null);
                }

                return Fail(reason, reason == ItemFitError.UnresolvedGroup ? fitter.FailedCurve : -1);
            }

            if (fitter.ItemToSetAside < 0)
            {
                return new ItemFitResult.Fitted(new ItemFit(model, shape, DescribeItems(fitter), DescribeGroups(fitter), GetUnresolved(),
                    fitter.Curves.CreatePrior(data), HasErrors(fitter), fitter.LogLikelihood, data.PersonCount, fitter.NodeCount,
                    data.LinkItems().Count));
            }

            // The other items have moved towards their values, so start the next fit from there.
            SetAside(kept[fitter.ItemToSetAside], fitter.Reason);
            if (fitter.Curves is BentCurve)
            {
                asideUnderShape.Add(kept[fitter.ItemToSetAside]);
            }

            kept = GetPlaces(unresolved);
            start = fitter.GetStandardValues().Without(fitter.ItemToSetAside);
        }

        ItemFitter CreateFitter(ItemValues? from, AbilityCurves curves) =>
            new(data, model, from, curves, settings, maxDegreeOfParallelism, cancellationToken);

        FitData Arrange(int[] items) => FitData.Create(responses, items, groupOfPerson, Math.Max(1, groupNames.Length),
            cancellationToken);

        void SetAside(int item, UnresolvedReason reason) => unresolved[item] =
            new UnresolvedItem(responses.Items[item], reason, answerCounts[item], yesCounts[item]);

        ItemFitResult.Failure Fail(ItemFitError error, int group = -1) =>
            new(error, model, GetUnresolved(), group < 0 ? null : groupNames[group]);

        ImmutableArray<UnresolvedItem> GetUnresolved() => [.. unresolved.OfType<UnresolvedItem>()];

        // No simulation has shown yet that the errors are right with groups or an estimated shape.
        static bool HasErrors(ItemFitter fitter) => fitter.Curves.FreeCount == 0;

        ImmutableArray<AbilityGroup> DescribeGroups(ItemFitter fitter)
        {
            return fitter.Curves is not NormalCurves curves ? [] : [.. groupNames.Select((name, group) =>
                new AbilityGroup(name, data.GroupCounts[group], curves.Means[group], curves.Deviations[group]))];
        }

        ImmutableArray<FittedItem> DescribeItems(ItemFitter fitter)
        {
            var errors = HasErrors(fitter) ? fitter.GetErrors() : null;
            var values = fitter.GetStandardValues();
            var items = new FittedItem[kept.Length];
            for (var i = 0; i < items.Length; i++)
            {
                var slope = values.Slopes[i];
                items[i] = new FittedItem(responses.Items[kept[i]], slope, -values.Intercepts[i] / slope,
                    errors?[i].Discrimination ?? double.NaN, errors?[i].Difficulty ?? double.NaN, answerCounts[kept[i]], yesCounts[kept[i]]);
            }

            return ImmutableCollectionsMarshal.AsImmutableArray(items);
        }
    }

    /// <summary>Gets the fewest items that a model can be fitted to.</summary>
    /// <remarks>
    /// Two items have four patterns of answers, whose chances add up to 1. That settles three values, which is what a Rasch
    /// fit to two items has. A two-parameter fit has six values for three items, and eight patterns to settle them.
    /// </remarks>
    internal static int GetFewestItems(ItemModel model) => model == ItemModel.Rasch ? 2 : 3;

    /// <summary>Gets the most items that a model can be fitted to.</summary>
    /// <remarks>
    /// The second derivatives are in one array, which holds a square matrix. It has a row for each value: one for each item and
    /// one for the shared discrimination in a Rasch fit, and two for each item in a two-parameter fit. Each free curve of
    /// ability has two rows.
    /// </remarks>
    internal static int GetMostItems(ItemModel model, int freeCurves = 0)
    {
        var rows = (int)Math.Sqrt(Array.MaxLength) - 2 * freeCurves;
        return model == ItemModel.Rasch ? rows - 1 : rows / 2;
    }

    /// <summary>Finds the items that no person links to at least two others, directly or through a chain.</summary>
    /// <remarks>
    /// One item has two patterns of answers and two items have four. Their chances settle one value and three values, but a
    /// two-parameter fit has two values for each item. So the fit cannot settle these items, whatever the answers are. If
    /// people of several groups answered the items, there are more chances and the fit might settle them.
    /// </remarks>
    /// <returns>The items, with the last one first.</returns>
    private static List<int> FindItemsInSmallSets(FitData data)
    {
        var sets = data.LinkItems();
        var sizes = new int[data.ItemCount];
        for (var item = 0; item < sizes.Length; item++)
        {
            sizes[sets.Find(item)]++;
        }

        // The group that answered each set, or −1 if several did.
        var groups = new int?[data.ItemCount];
        for (var person = 0; person < data.PersonCount; person++)
        {
            var set = sets.Find(data.PersonItems[data.PersonStarts[person]]);
            groups[set] = groups[set] is { } group && group != data.Groups[person] ? -1 : data.Groups[person];
        }

        var small = new List<int>();
        for (var item = sizes.Length - 1; item >= 0; item--)
        {
            if (sizes[sets.Find(item)] < GetFewestItems(ItemModel.TwoParameter) && groups[sets.Find(item)] >= 0)
            {
                small.Add(item);
            }
        }

        return small;
    }

    /// <summary>Gets the group of each person as a place in a list of names, in the order in which they first appear.</summary>
    private static int[] ReadGroups(ItemResponses responses, IReadOnlyDictionary<string, string> groups, out string[] names)
    {
        var places = new Dictionary<string, int>(StringComparer.Ordinal);
        var groupOfPerson = new int[responses.People.Count];
        for (var person = 0; person < groupOfPerson.Length; person++)
        {
            var name = responses.People[person];
            if (!groups.TryGetValue(name, out var group))
            {
                throw new ArgumentException($"The person {MessageText.Describe(name)} has no group.", nameof(groups));
            }

            if (string.IsNullOrEmpty(group))
            {
                throw new ArgumentException(
                    $"The name of the group of the person {MessageText.Describe(name)} is missing or empty.", nameof(groups));
            }

            if (!places.TryGetValue(group, out groupOfPerson[person]))
            {
                groupOfPerson[person] = places.Count;
                places.Add(group, places.Count);
            }
        }

        names = [.. places.OrderBy(entry => entry.Value).Select(entry => entry.Key)];
        return groupOfPerson;
    }

    private static int[] GetPlaces(UnresolvedItem?[] unresolved) =>
        [.. Enumerable.Range(0, unresolved.Length).Where(item => unresolved[item] is null)];
}
