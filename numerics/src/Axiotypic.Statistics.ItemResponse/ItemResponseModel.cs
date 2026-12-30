// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Runtime.InteropServices;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Finds the values of items from the answers of many people.</summary>
/// <remarks>
/// <para>
/// The fit looks for the values that make the answers most likely. It does not know the ability of any person, so it averages
/// over a normal curve with a mean of 0 and a standard deviation of 1. This is called marginal maximum likelihood.
/// </para>
/// <para>
/// People do not have to answer the same items. A score on the first items can decide which items come next, as long as the
/// answers to those first items are in the fit too. Without them the difficulties can be far off.
/// </para>
/// </remarks>
public static class ItemResponseModel
{
    /// <summary>Fits a model to the answers.</summary>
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
    /// <exception cref="ArgumentOutOfRangeException">
    /// The model is not known, or the number of threads is neither positive nor −1.
    /// </exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static ItemFitResult Fit(ItemResponses responses, ItemModel model, int maxDegreeOfParallelism = 1,
        CancellationToken cancellationToken = default) =>
        FitWith(ItemFitSettings.Default, responses, model, maxDegreeOfParallelism, cancellationToken);

    internal static ItemFitResult FitWith(ItemFitSettings settings, ItemResponses responses, ItemModel model,
        int maxDegreeOfParallelism, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(responses);
        if (model is not (ItemModel.Rasch or ItemModel.TwoParameter))
        {
            throw new ArgumentOutOfRangeException(nameof(model), model, "The model is not known.");
        }

        ReplicateLoop.ValidateWorkers(maxDegreeOfParallelism);
        cancellationToken.ThrowIfCancellationRequested();

        var unresolved = new UnresolvedItem?[responses.Items.Count];
        var data = FitData.Create(responses, GetPlaces(unresolved));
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
        while (true)
        {
            if (kept.Length < GetFewestItems(model))
            {
                return Fail(ItemFitError.TooFewItems);
            }

            if (kept.Length < data.ItemCount)
            {
                data = FitData.Create(responses, kept);
            }

            var fitter = new ItemFitter(data, model, start, settings, maxDegreeOfParallelism, cancellationToken);
            if (fitter.Run() is { } error)
            {
                return Fail(error);
            }

            if (fitter.ItemToSetAside < 0)
            {
                return new ItemFitResult.Fitted(new ItemFit(model, Describe(fitter), GetUnresolved(), fitter.LogLikelihood,
                    data.PersonCount, fitter.NodeCount, data.CountLinkedSets()));
            }

            // The other items have moved towards their values, so start the next fit from there.
            SetAside(kept[fitter.ItemToSetAside], fitter.Reason);
            kept = [.. kept[..fitter.ItemToSetAside], .. kept[(fitter.ItemToSetAside + 1)..]];
            start = fitter.Values.Without(fitter.ItemToSetAside);
        }

        void SetAside(int item, UnresolvedReason reason) => unresolved[item] =
            new UnresolvedItem(responses.Items[item], reason, answerCounts[item], yesCounts[item]);

        ItemFitResult.Failure Fail(ItemFitError error) => new(error, model, GetUnresolved());

        ImmutableArray<UnresolvedItem> GetUnresolved() => [.. unresolved.OfType<UnresolvedItem>()];

        ImmutableArray<FittedItem> Describe(ItemFitter fitter)
        {
            var errors = fitter.GetErrors();
            var items = new FittedItem[kept.Length];
            for (var i = 0; i < items.Length; i++)
            {
                var slope = fitter.Values.Slopes[i];
                items[i] = new FittedItem(responses.Items[kept[i]], slope, -fitter.Values.Intercepts[i] / slope,
                    errors[i].Discrimination, errors[i].Difficulty, answerCounts[kept[i]], yesCounts[kept[i]]);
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

    private static int[] GetPlaces(UnresolvedItem?[] unresolved) =>
        [.. Enumerable.Range(0, unresolved.Length).Where(item => unresolved[item] is null)];
}
