// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Tests whether an item works in the same way in two groups.</summary>
/// <remarks>
/// <para>
/// An item that works in its own way in each group is two items, each with the answers of one group. So the test fits the
/// answers twice: once with one item, and once with two. Twice the difference between the logarithms of the likelihoods follows a
/// chi-squared distribution if the item works in the same way in both groups. It has one degree of freedom for each value that
/// the second item adds.
/// </para>
/// <para>
/// In both fits each group has its own normal curve of ability. Only the items that the groups share say how far apart the two
/// curves are.
/// </para>
/// </remarks>
internal sealed class ItemGroupTest
{
    private readonly ItemFit _fit;
    private readonly FittedAnswers _answers;
    private readonly FitData _data;

    // The answers to item i of the first group are at place i, and those of the second group at i plus the number of items.
    private readonly FitData _parts;
    private readonly int _workers;
    private readonly CancellationToken _cancellationToken;

    private ItemGroupTest(ItemFit fit, FittedAnswers answers, int workers, CancellationToken cancellationToken)
    {
        _fit = fit;
        _answers = answers;
        _data = answers.Data;
        _workers = workers;
        _cancellationToken = cancellationToken;
        var count = _data.ItemCount;
        _parts = _data.Rearrange([[.. Enumerable.Range(0, count)], [.. Enumerable.Range(count, count)]], 2 * count);
    }

    /// <summary>Tests the items of a fit with two groups.</summary>
    /// <param name="fit">The fit.</param>
    /// <param name="answers">The answers behind it.</param>
    /// <param name="isLink">
    /// Whether each item of <paramref name="answers"/> is taken to work in the same way in both groups, or null to test each item
    /// with all the others as links.
    /// </param>
    /// <param name="workers">The most threads at once, or −1 for no limit.</param>
    /// <param name="cancellationToken">Stops the test.</param>
    /// <returns>A check for each item that is not a link, in the order of <see cref="ItemFit.Items"/>.</returns>
    internal static ImmutableArray<ItemGroupCheck> Run(ItemFit fit, FittedAnswers answers, bool[]? isLink, int workers,
        CancellationToken cancellationToken)
    {
        var test = new ItemGroupTest(fit, answers, workers, cancellationToken);
        int[] tested = [.. Enumerable.Range(0, answers.Data.ItemCount).Where(item => isLink is null || !isLink[item])];
        var evidence = isLink is null ? test.SplitEach(tested) : test.JoinEach(tested, isLink);
        return [.. tested.Zip(evidence).OrderBy(pair => answers.Places[pair.First])
            .Select(pair => test.Describe(pair.First, pair.Second))];
    }

    /// <summary>Compares the fit with a fit in which one item is split, for each item.</summary>
    private Evidence?[] SplitEach(int[] tested)
    {
        var count = _data.ItemCount;
        var values = _answers.Values;
        return RunEach(tested, item =>
        {
            if (!HasEnough(item) || !HasEnough(count + item))
            {
                return null;
            }

            int[][] places = [[.. Enumerable.Range(0, count)], [.. Enumerable.Range(0, count)]];
            places[1][item] = count;
            var start = new ItemValues([.. values.Slopes, values.Slopes[item]], [.. values.Intercepts, values.Intercepts[item]]);
            return Fit(places, start, _answers.Curves, workers: 1) is { } split && IsSettled(split)
                ? Compare(split, item, count, _fit.LogLikelihood)
                : null;
        });
    }

    /// <summary>
    /// Compares a fit in which every item but the links is split with a fit in which one of them is joined, for each of them.
    /// </summary>
    private Evidence?[] JoinEach(int[] tested, bool[] isLink)
    {
        if (SplitAllButLinks(isLink) is not var (split, places))
        {
            return new Evidence?[tested.Length];
        }

        return RunEach(tested, item =>
        {
            var (first, second) = (places[0][item], places[1][item]);
            return first >= 0 && second >= 0 &&
                Fit(Replace(places, second, first), split.Values.Without(second), split.Curves, workers: 1) is { } joined &&
                IsSettled(joined)
                ? Compare(split, first, second, joined.LogLikelihood)
                : null;
        });
    }

    /// <summary>Fits the links together with a part for each group of every other item.</summary>
    /// <returns>The fit, and the place of each item in it for each group. A part that it cannot place is at −1.</returns>
    private (ItemFitter Fitter, int[][] Places)? SplitAllButLinks(bool[] isLink)
    {
        var (slopes, intercepts) = (new List<double>(), new List<double>());
        int[][] places = [new int[isLink.Length], new int[isLink.Length]];
        for (var item = 0; item < isLink.Length; item++)
        {
            places[0][item] = isLink[item] || HasEnough(item) ? Add(item) : -1;
            places[1][item] = isLink[item] ? places[0][item] : HasEnough(isLink.Length + item) ? Add(item) : -1;
        }

        var start = new ItemValues([.. slopes], [.. intercepts]);
        while (Fit(places, start, _answers.Curves, _workers) is { } fitter)
        {
            if (IsSettled(fitter))
            {
                return (fitter, places);
            }

            start = fitter.Values.Without(fitter.ItemToSetAside);
            places = Replace(places, fitter.ItemToSetAside, -1);
        }

        return null;

        int Add(int item)
        {
            slopes.Add(_answers.Values.Slopes[item]);
            intercepts.Add(_answers.Values.Intercepts[item]);
            return slopes.Count - 1;
        }
    }

    /// <summary>Puts the answers at one place to another, and closes the gap.</summary>
    /// <param name="places">The places.</param>
    /// <param name="from">The place to empty.</param>
    /// <param name="to">A lower place, or −1 to leave the answers out.</param>
    private static int[][] Replace(int[][] places, int from, int to) =>
        [.. places.Select(row => row.Select(place => place == from ? to : place > from ? place - 1 : place).ToArray())];

    private Evidence?[] RunEach(int[] tested, Func<int, Evidence?> test)
    {
        var evidence = new Evidence?[tested.Length];
        ReplicateLoop.Run(tested.Length, _workers, () => evidence, (place, results) => results[place] = test(tested[place]),
            finish: null, progress: null, _cancellationToken);
        return evidence;
    }

    private bool HasEnough(int part)
    {
        var yes = _parts.YesCounts[part];
        return Math.Min(yes, _parts.GetAnswerCount(part) - yes) >= ItemFitSettings.Default.FewestAnswers;
    }

    private ItemFitter? Fit(int[][] places, ItemValues start, AbilityCurves curves, int workers)
    {
        var data = _data.Rearrange(places, start.Count);

        // A fit of groups without a link has a flat likelihood, so it can only fail.
        if (start.Count < ItemResponseModel.GetFewestItems(_fit.Model) || !data.AreGroupsLinked(out _))
        {
            return null;
        }

        var fitter = new ItemFitter(data, _fit.Model, start, curves, ItemFitSettings.Default, workers, _cancellationToken);
        return fitter.Run() is null ? fitter : null;
    }

    /// <summary>
    /// Whether a fit found the best values. A discrimination below 0 can be the best one. A bank cannot hold it, but it says how
    /// the item works in a group.
    /// </summary>
    private static bool IsSettled(ItemFitter fitter) =>
        fitter.ItemToSetAside < 0 || fitter.Reason == UnresolvedReason.NoPositiveDiscrimination;

    /// <summary>Compares two parts of an item.</summary>
    /// <param name="split">The fit with both parts.</param>
    /// <param name="first">The place of the part of the first group.</param>
    /// <param name="second">The place of the part of the second group.</param>
    /// <param name="joined">The logarithm of the likelihood if they are one item.</param>
    private Evidence Compare(ItemFitter split, int first, int second, double joined)
    {
        var (slopes, intercepts) = (split.Values.Slopes, split.Values.Intercepts);
        var (discriminationError, difficultyError) = split.GetDifferenceErrors(first, second);
        var hasDifficulties = ItemFitter.HasDifficulty(slopes[first], intercepts[first]) &&
            ItemFitter.HasDifficulty(slopes[second], intercepts[second]);

        var likelihood = split.Likelihood;
        var nodes = likelihood.NodeCount;
        var firstCounts = likelihood.ExpectedCounts.AsSpan(first * nodes, nodes);
        var secondCounts = likelihood.ExpectedCounts.AsSpan(second * nodes, nodes);
        var (sum, people) = (0.0, 0.0);
        for (var node = 0; node < nodes; node++)
        {
            var count = firstCounts[node] + secondCounts[node];
            people += count;
            sum += count * (Math.Exp(likelihood.GetLogChances(second, answer: true)[node]) -
                Math.Exp(likelihood.GetLogChances(first, answer: true)[node]));
        }

        // Rounding can put the likelihood with more values a little below the other one.
        var statistic = 2 * Math.Max(0, split.LogLikelihood - joined);
        return new Evidence(
            hasDifficulties ? intercepts[first] / slopes[first] - intercepts[second] / slopes[second] : double.NaN,
            hasDifficulties ? difficultyError : double.NaN,
            slopes[second] - slopes[first],
            discriminationError,
            sum / people,
            new ChiSquaredDistribution(_fit.Model == ItemModel.Rasch ? 1 : 2).UpperProbability(statistic));
    }

    private ItemGroupCheck Describe(int item, Evidence? evidence) => new(_answers.Names[item], _fit.Groups[0].Name,
        _fit.Groups[1].Name, _parts.GetAnswerCount(item), _parts.GetAnswerCount(_data.ItemCount + item),
        evidence ?? new Evidence(double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN));

    /// <summary>What the two fits say about an item. Each difference is the second group minus the first.</summary>
    /// <remarks>
    /// This is a struct because the compiler of .NET 11.0.1 can crash while it optimizes a lambda that stores an object in an array
    /// of the type argument of <see cref="ReplicateLoop.Run{TWorker}"/>.
    /// </remarks>
    internal readonly record struct Evidence(double Difficulty, double DifficultyError, double Discrimination, double DiscriminationError,
        double Chance, double PValue);
}
