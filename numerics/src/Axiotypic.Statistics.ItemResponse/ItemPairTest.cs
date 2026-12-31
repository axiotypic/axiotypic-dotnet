// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Checks whether the answers to each pair of items are more alike than ability explains.</summary>
/// <remarks>
/// <para>
/// This is a score test. Let the log odds ratio of two answers be <c>s</c> at every ability, where the model says that it is 0.
/// The first derivative of the log likelihood for <c>s</c> then shows whether another value would fit better, without fitting it.
/// </para>
/// <para>
/// That derivative is also the derivative of the chance of the two answers, given all the other answers of each person. So take
/// the expected square of each person's part over the four combinations of answers, with the other answers fixed. The values of the
/// two items come from the same answers, so take out the part that they explain. In a short test the other values matter too, and
/// <see cref="PairShares"/> finds their part.
/// </para>
/// </remarks>
internal static class ItemPairTest
{
    // With fewer people expected in one of the four combinations, the p-values were not reliable in a trial.
    private const double FewestPeople = 2;

    // Where one item repeated another in simulations, the average size from the sums was up to 20% too low with less than this
    // share of the evidence left, and within 10% of the truth with more. The search then finds the size.
    private const double SmallestShareForSums = 0.75;

    // The search keeps the values of the other items. If they take up more than the rest of this share, they hide a part of the
    // likeness from it too.
    private const double SmallestShareForSearch = 0.85;

    internal static ItemPairChecks Run(ItemFit fit, FittedAnswers answers, int workers, CancellationToken cancellationToken)
    {
        var isShared = fit.Model == ItemModel.Rasch;
        var sums = PairSums.Create(answers, workers, cancellationToken);
        var shares = JointInformation.CreatePairShares(answers, isShared,
            [.. Enumerable.Range(0, answers.Data.ItemCount).Select(item => GetInformation(sums.LongOwn, item))], workers,
            cancellationToken);
        var items = answers.Data.ItemCount;
        var checks = new ItemPairCheck[ItemPairChecks.CountPairs(items)];
        ReplicateLoop.Run(items, workers, () => new ItemPairSearch(answers, isShared), (first, search) =>
        {
            var left = shares?.Find(first, (row, second) => sums.GetLong(row, first, second));
            for (var second = first + 1; second < items; second++)
            {
                // A search can take a second if a million people answered.
                cancellationToken.ThrowIfCancellationRequested();
                var (one, other) = (answers.Places[first], answers.Places[second]);
                var (lower, upper) = (Math.Min(one, other), Math.Max(one, other));
                var (size, pValue) = Test(sums, first, second, isShared, left?[second - first - 1] ?? 1, search);
                checks[ItemPairChecks.GetPlace(lower, upper, items)] = new ItemPairCheck(fit.Items[lower].Name, fit.Items[upper].Name,
                    (int)sums.Get(PairKernel.People, first, second), size, pValue);
            }
        }, finish: null, progress: null, cancellationToken);
        return new ItemPairChecks(ImmutableCollectionsMarshal.AsImmutableArray(checks), [.. fit.Items.Select(item => item.Name)]);
    }

    private static (double Size, double PValue) Test(PairSums sums, int first, int second, bool isShared, double share,
        ItemPairSearch search)
    {
        for (var cell = 0; cell < 4; cell++)
        {
            if (sums.Get(PairKernel.Cells + cell, first, second) < FewestPeople)
            {
                return (double.NaN, double.NaN);
            }
        }

        var square = sums.Get(0, first, second);
        var variance = share * GetVariance(sums, first, second, isShared);
        var score = sums.Get(PairKernel.Score, first, second);
        var pValue = variance > 0 ? new ChiSquaredDistribution(1).UpperProbability(score * score / variance) : double.NaN;
        var size = variance >= SmallestShareForSums * square
            ? sums.Get(PairKernel.Excess, first, second) /
                Math.Sqrt(sums.Get(PairKernel.FirstSpread, first, second) * sums.Get(PairKernel.SecondSpread, first, second))
            : share >= SmallestShareForSearch && variance > 0 ? search.FindCorrelation(first, second) : double.NaN;

        // With few people, chance can take the estimate past the largest correlation.
        return (Math.Clamp(size, -1, 1), pValue);
    }

    /// <summary>Gets the variance of the derivative after the part that the values of the two items explain.</summary>
    private static double GetVariance(PairSums sums, int first, int second, bool isShared)
    {
        const int Size = 5;
        Span<double> matrix = stackalloc double[Size * Size];
        var row = 0;
        for (var i = 0; i < Size; i++)
        {
            for (var j = i; j < Size; j++)
            {
                matrix[i * Size + j] = matrix[j * Size + i] = sums.Get(row++, first, second);
            }
        }

        // The people who answered only one of the items also say something about its values.
        AddOwn(matrix, 1, first, PairKernel.FirstOwn);
        AddOwn(matrix, 3, second, PairKernel.SecondOwn);
        if (!isShared)
        {
            return PairShares.TakeOutOthers(matrix, Size);
        }

        // A Rasch fit has no slopes of its own for an item.
        return PairShares.TakeOutOthers(
        [
            matrix[0], matrix[1], matrix[3],
            matrix[1], matrix[Size + 1], matrix[Size + 3],
            matrix[3], matrix[Size + 3], matrix[3 * Size + 3],
        ], 3);

        void AddOwn(Span<double> values, int at, int item, int own)
        {
            var intercept = Get(0);
            var both = Get(1);
            values[at * Size + at] += intercept;
            values[at * Size + at + 1] += both;
            values[(at + 1) * Size + at] += both;
            values[(at + 1) * Size + at + 1] += Get(2);

            double Get(int which) => sums.Own[item * PairTable.OwnRows + which] - sums.Get(own + which, first, second);
        }
    }

    /// <summary>Gets the information about the three functions of ability for an item, without the square of ability.</summary>
    private static double[] GetInformation(double[] own, int item)
    {
        var part = own.AsSpan(item * PairTable.OwnRows, PairTable.OwnRows);
        return [part[0], part[1], 0, part[1], part[2], 0, 0, 0, 0];
    }
}
