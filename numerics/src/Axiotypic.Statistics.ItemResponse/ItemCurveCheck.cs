// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Runtime.InteropServices;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Checks the shape of the curve of each item.</summary>
/// <remarks>
/// <para>
/// This is a score test. Add <c>s · ability²</c> to the log odds of a yes, where the model says that <c>s</c> is 0. The first
/// derivative of the log likelihood for <c>s</c> then shows whether another value would fit better, without fitting it. A
/// Rasch fit has one discrimination for all the items, so there the test adds <c>r · ability</c> too.
/// </para>
/// <para>
/// The usual ways to find the variance of that derivative gave too many or too few false alarms in a trial. The derivative
/// for a value of one item is also the derivative of the chance of the answers to that item, given all the other answers of
/// each person. So take the expected square of each person's part over the two answers that they could have given, with the
/// other answers fixed. With <c>o</c> as the odds against the answer that a person gave, and <c>e</c> as their part of the
/// derivative, that is <c>e² / o</c>.
/// </para>
/// <para>
/// The values of the item come from the same answers. A part of the derivative that they explain has no variance left, so take
/// it out. The values of the other items matter only in a short test. <see cref="JointInformation"/> finds their part.
/// </para>
/// </remarks>
internal static class ItemCurveCheck
{
    // Fewer expected people than this in a range of ability are the rounding of the sum over the range.
    private const double FewestPeople = 1e-6;

    // Halve the distance between the nodes up to this many times for a steep curve. In simulations with 100 people and 5 items,
    // nearly every curve that needed more got steeper without end.
    private const int MostRefinements = 3;

    // The levels of an item without a best curve.
    private static readonly ImmutableArray<ItemCheckLevel> s_unsettledLevels =
    [
        .. Enumerable.Range(0, AbilityRanges.Count).Select(AbilityRanges.GetBounds)
            .Select(bounds => new ItemCheckLevel(bounds.Lower, bounds.Upper, double.NaN, double.NaN, double.NaN)),
    ];

    internal static ItemChecks Run(ItemFit fit, FittedAnswers answers, int workers, CancellationToken cancellationToken)
    {
        var results = new Result[answers.Data.ItemCount];
        var ranges = new AbilityRanges(answers);
        ReplicateLoop.Run(results.Length, workers, () => new ItemCurveSearch(answers),
            (item, search) => results[item] = Check(answers, ranges, item, search), finish: null, progress: null, cancellationToken);

        // The best curve can need nodes closer together than the model does. The p-value does not use that curve.
        var steep = Enumerable.Range(0, results.Length).Where(item => results[item].IsTooSteep).ToArray();
        var finer = answers;
        for (var i = 0; i < MostRefinements && steep.Length > 0; i++)
        {
            finer = finer.Refine(workers, cancellationToken);
            var (used, usedRanges, items, again) = (finer, new AbilityRanges(finer), steep, new Result[steep.Length]);
            ReplicateLoop.Run(items.Length, workers, () => new ItemCurveSearch(used),
                (place, search) => again[place] = Check(used, usedRanges, items[place], search), finish: null, progress: null,
                cancellationToken);
            for (var place = 0; place < items.Length; place++)
            {
                var (item, better) = (items[place], again[place]);
                results[item] = results[item] with { Gap = better.Gap, Levels = better.Levels, IsTooSteep = better.IsTooSteep };
            }

            steep = [.. steep.Where(item => results[item].IsTooSteep)];
        }

        // The items share the derivative for the common discrimination, which the fit brought to 0.
        var shared = fit.Model == ItemModel.Rasch ? results.Sum(result => result.Information[4]) : double.NaN;
        var shares = JointInformation.FindShares(answers, fit.Model == ItemModel.Rasch,
            [.. results.Select(result => result.LongInformation)], workers, cancellationToken);
        var checks = new ItemCheck[results.Length];
        for (var item = 0; item < checks.Length; item++)
        {
            var place = answers.Places[item];
            var fitted = fit.Items[place];
            var pValue = Test(results[item], shared, shares?[item] ?? JointInformation.Share.All);
            checks[place] = new ItemCheck(fitted.Name, fitted.AnswerCount, results[item].Gap, pValue, results[item].Levels);
        }

        return new ItemChecks(ImmutableCollectionsMarshal.AsImmutableArray(checks));
    }

    private static Result Check(FittedAnswers answers, AbilityRanges ranges, int item, ItemCurveSearch search)
    {
        var model = search.Start(item);
        var isSettled = search.Improve(model);
        var isTooSteep = isSettled && answers.Likelihood.IsTooCoarseFor(search.Best.GetSteepness(answers.Likelihood.LargestAbility));
        var (gap, levels) = isSettled && !isTooSteep ? Measure(ranges, search) : (double.NaN, s_unsettledLevels);

        // Take out what the intercept explains.
        var information = model.Information;
        var slopeBefore = information[4];
        if (!ItemCurveSearch.TryTakeOut(information, 0, information[0], model.Derivatives))
        {
            Array.Fill(information, double.NaN);
        }

        return new Result(model.Derivatives[1], model.Derivatives[2], information, slopeBefore, model.LongInformation, gap, levels,
            isTooSteep);
    }

    /// <summary>Gets the gap and the shares by range of ability from the best curve.</summary>
    private static (double Gap, ImmutableArray<ItemCheckLevel> Levels) Measure(AbilityRanges ranges, ItemCurveSearch search)
    {
        search.CountPeople();
        var counts = new double[search.YesCounts.Length];
        PinnedPrimitives.Add(search.YesCounts, search.NoCounts, counts);
        return (GetGap(counts, search), GetLevels(ranges, counts, search));
    }

    private static double Test(Result result, double shared, JointInformation.Share share)
    {
        var information = result.Information;
        var alone = JointInformation.Variance.Create(information, shared);
        if (double.IsNaN(shared))
        {
            var variance = share.Apply(alone).Square;
            return information[4] > ItemCurveSearch.Rounding * result.SlopeBefore && variance > ItemCurveSearch.Rounding * information[8]
                ? new ChiSquaredDistribution(1).UpperProbability(result.Second * result.Second / variance)
                : double.NaN;
        }

        var (slope, both, square) = share.Apply(alone);
        var determinant = slope * square - both * both;
        if (!(slope > ItemCurveSearch.Rounding * information[4] && determinant > ItemCurveSearch.Rounding * slope * square))
        {
            return double.NaN;
        }

        var statistic = (result.First * result.First * square - 2 * result.First * result.Second * both +
            result.Second * result.Second * slope) / determinant;
        return new ChiSquaredDistribution(2).UpperProbability(statistic);
    }

    private static double GetGap(ReadOnlySpan<double> counts, ItemCurveSearch search)
    {
        var (squares, people) = (0.0, 0.0);
        for (var node = 0; node < counts.Length; node++)
        {
            var distance = search.YesChances[node] - search.ModelChances[node];
            squares += counts[node] * distance * distance;
            people += counts[node];
        }

        return Math.Sqrt(squares / people);
    }

    private static ImmutableArray<ItemCheckLevel> GetLevels(AbilityRanges ranges, ReadOnlySpan<double> counts, ItemCurveSearch search)
    {
        var expected = new double[counts.Length];
        PinnedPrimitives.Multiply(counts, search.ModelChances, expected);
        var levels = ImmutableArray.CreateBuilder<ItemCheckLevel>(AbilityRanges.Count);
        for (var range = 0; range < AbilityRanges.Count; range++)
        {
            var (lower, upper) = AbilityRanges.GetBounds(range);
            var weights = ranges.GetWeights(range);
            var people = PinnedPrimitives.Dot(weights, counts);
            var hasPeople = people >= FewestPeople;
            levels.Add(new ItemCheckLevel(lower, upper, hasPeople ? people : 0, GetShare(search.YesCounts), GetShare(expected)));

            double GetShare(ReadOnlySpan<double> yes) =>
                hasPeople ? Math.Clamp(PinnedPrimitives.Dot(ranges.GetWeights(range), yes) / people, 0, 1) : double.NaN;
        }

        return levels.MoveToImmutable();
    }

    /// <param name="First">The derivative for a discrimination of the item's own.</param>
    /// <param name="Second">The derivative for the square of ability.</param>
    /// <param name="Information">
    /// The variances and covariances of the derivatives, after the part that the intercept explains.
    /// </param>
    /// <param name="SlopeBefore">The variance of <paramref name="First"/> before that.</param>
    /// <param name="LongInformation">The part of the variances from people with many answers, with nothing taken out.</param>
    /// <param name="Gap">The typical distance between the curve of the model and the best one.</param>
    /// <param name="Levels">The shares by range of ability.</param>
    /// <param name="IsTooSteep">Whether the best curve needs nodes closer together, so that the gap and the shares are NaN.</param>
    private sealed record Result(double First, double Second, double[] Information, double SlopeBefore, double[] LongInformation,
        double Gap, ImmutableArray<ItemCheckLevel> Levels, bool IsTooSteep);
}
