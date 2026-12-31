// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Categorical;

public static partial class Selection
{
    /// <summary>Computes the common upper deviance for deleting terms of one order (Christensen, §6.4).</summary>
    /// <remarks>Supply consecutive all-order fits. With family size one the given upper probability applies
    /// directly. A family of size k uses 1 − (1 − probability)ᵏ.
    /// Callers can instead specify their own absolute cutoffs in <see cref="Aitkin"/>.</remarks>
    /// <exception cref="ArgumentException">The fits are not nested, the probability is outside (0, 1),
    /// or the family size is nonpositive.</exception>
    public static double AitkinCutoff(TableFit lower, TableFit upper, double probability, int familySize = 1)
    {
        if (probability is not (> 0 and < 1))
            throw new ArgumentOutOfRangeException(nameof(probability));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(familySize);
        var test = TableComparison.Nested(lower, upper, NestedStatistic.LikelihoodRatio);
        var distribution = new ChiSquaredDistribution(test.DegreesOfFreedom);
        if (familySize == 1)
            return upper.Deviance + distribution.UpperQuantile(probability);

        // Evaluate the smaller tail directly. The other tail can round to one.
        var logLower = familySize * GammaFunctions.LogOnePlus(-probability);
        var increment = logLower < Math.Log(0.5)
            ? distribution.Quantile(Math.Exp(logLower))
            : distribution.UpperQuantile(GammaFunctions.OneMinusExpNegative(-logLower));
        return upper.Deviance + increment;
    }

    /// <summary>Finds the minimal adequate hierarchies by branching on each removable interaction of one order at a time.</summary>
    /// <param name="candidates">The largest starting model and terms that cannot be removed.</param>
    /// <param name="cutoffs">An absolute deviance ceiling for each optional order. Search proceeds from highest to lowest.</param>
    /// <param name="options">Fit controls, comparison statistic for the trace and budgets. Only deviance determines adequacy.</param>
    /// <param name="cancellationToken">Cancellation stops the search without returning a partial result.</param>
    /// <exception cref="ArgumentException">A ceiling is missing, negative or nonfinite, or a control is invalid.</exception>
    public static SearchTrace Aitkin(CandidateSet candidates, IReadOnlyDictionary<int, double> cutoffs,
        SelectionOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(cutoffs);
        options ??= new();
        options.Validate();
        var terms = candidates.Largest.Terms;
        var orders = Enumerable.Range(1, terms.Count - 1).Where(i => (candidates.Minimum & CandidateSet.Bit(i)).IsZero)
            .GroupBy(i => terms[i].Axes.Count).OrderByDescending(g => g.Key).ToArray();
        var thresholds = new double[orders.Length];
        for (var i = 0; i < orders.Length; i++)
        {
            if (!cutoffs.TryGetValue(orders[i].Key, out var value) || !double.IsFinite(value) || value < 0)
                throw new ArgumentException($"Expected a finite nonnegative ceiling for order {orders[i].Key}.", nameof(cutoffs));
            thresholds[i] = value;
        }

        var search = new ModelSearch(candidates, options, cancellationToken);
        search.Charge();
        search.Start = search.Fit(candidates.Full, out var reason);
        if (search.Start is null)
        {
            search.Stop = reason;
            return search.Finish([]);
        }

        if (thresholds.Length > 0 && search.Start.Deviance > thresholds[0])
        {
            search.Stop = "The starting model exceeds the highest-order deviance ceiling.";
            return search.Finish([]);
        }

        // Every path to a subset removes the same number of terms. Process each subset only once,
        // but charge and record every attempt, including paths that reach a known subset.
        var frontier = new List<(BigInteger Mask, TableFit Fit, int Parent)> { (candidates.Full, search.Start, -1) };
        for (var order = 0; order < orders.Length; order++)
        {
            var queue = new Queue<(BigInteger Mask, TableFit Fit, int Parent)>(frontier);
            var visited = frontier.Select(branch => branch.Mask).ToHashSet();
            // Only a leaf checked through the last order can be reported if a budget runs out.
            frontier.Clear();
            var lastOrder = order == orders.Length - 1;
            var cutoff = thresholds[order];
            while (queue.TryDequeue(out var branch))
            {
                var (mask, current, parent) = branch;
                var minimal = true;
                foreach (var i in orders[order])
                {
                    var bit = CandidateSet.Bit(i);
                    if ((mask & bit).IsZero)
                        continue;
                    if (!search.Charge())
                        return lastOrder ? Finish() : search.Finish([]);
                    var move = new SearchMove(parent, terms[i], false, "") { Cutoff = cutoff };
                    if (!candidates.CanChange(mask, i, false))
                    {
                        search.Moves.Add(move with { Reason = "Required by a retained interaction." });
                        continue;
                    }

                    var next = mask ^ bit;
                    var fit = search.Fit(next, out reason);
                    if (search.Stop is not null)
                    {
                        search.Moves.Add(move with { Reason = reason });
                        return lastOrder ? Finish() : search.Finish([]);
                    }

                    var test = fit is null ? null : search.Compare(fit, current, out reason);
                    move = move with { Criterion = fit?.Deviance, Test = test };
                    if (fit is null)
                    {
                        // A failed fit leaves the deletion undecided. Only verified leaves
                        // can pass to the next order or appear in the result.
                        minimal = false;
                        move = move with { Reason = reason };
                    }
                    else if (fit.Deviance > cutoff)
                        move = move with { Reason = "Deviance exceeds the order cutoff." };
                    else
                    {
                        minimal = false;
                        if (visited.Add(next))
                        {
                            queue.Enqueue((next, fit, search.Moves.Count));
                            move = move with { Accepted = true, Reason = "Adequate branch." };
                        }
                        else
                            move = move with { Reason = "This adequate branch was already visited." };
                    }

                    // An aliased deletion has no test, but its regular fit still has a deviance.
                    if (fit is not null && test is null)
                        move = move with { Reason = $"{move.Reason} {reason}" };
                    search.Moves.Add(move);
                }

                if (minimal)
                    frontier.Add(branch);
            }
        }

        return Finish();

        SearchTrace Finish()
        {
            var minimal = frontier.Where(branch => !frontier.Any(other =>
                other.Mask != branch.Mask && (other.Mask & branch.Mask) == other.Mask));
            return search.Finish(minimal.OrderBy(branch => branch.Mask).Select(branch => branch.Fit));
        }
    }
}
