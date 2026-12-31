// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>A finite list of outcomes with a probability for each. An outcome is a vector of whole numbers.</summary>
/// <remarks>
/// From <see cref="ExactConditional.Enumerate"/> an outcome is a table, with one count for each cell in full table order. From
/// <see cref="GroupBy"/> it is the values of some statistics. The outcomes are in lexicographic order: the first number
/// decides, then the second, and so on.
/// </remarks>
public sealed class ConditionalDistribution
{
    private readonly long[][] _outcomes;
    private readonly double[] _probabilities;
    private readonly Mass[] _masses;
    private readonly Mass _total;
    private readonly double _relativeError;

    /// <summary>Keeps the arrays without copying them.</summary>
    internal ConditionalDistribution(long[][] outcomes, Mass[] masses, double relativeError, int? observed)
    {
        _outcomes = outcomes;
        _masses = masses;
        _relativeError = relativeError;
        ObservedIndex = observed;
        foreach (var mass in masses)
            _total += mass;
        _probabilities = Array.ConvertAll(masses, mass => mass.Over(_total));
    }

    /// <summary>Gets the number of outcomes.</summary>
    public int Count => _outcomes.Length;

    /// <summary>Gets the number of whole numbers in each outcome.</summary>
    public int OutcomeLength => _outcomes[0].Length;

    /// <summary>Gets the probability of each outcome, if the null hypothesis is true.</summary>
    public ReadOnlySpan<double> Probabilities => _probabilities;

    /// <summary>Gets the position of the observed outcome, or null if there is no observed table.</summary>
    public int? ObservedIndex { get; }

    /// <summary>Gets one outcome.</summary>
    /// <exception cref="ArgumentOutOfRangeException">There is no such outcome.</exception>
    public ReadOnlySpan<long> Outcome(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
        return _outcomes[index];
    }

    /// <summary>Computes some statistics of each outcome, and adds up the probabilities of outcomes with the same values.</summary>
    /// <param name="statistics">One or more statistics, with a weight for each number in an outcome.</param>
    /// <returns>The distribution of the statistics. An outcome has one number for each of them.</returns>
    /// <remarks>
    /// Two outcomes are in one group only if every statistic is exactly the same. Without an offset the sums have no rounding,
    /// so groups that tie have equal probabilities.
    /// </remarks>
    /// <exception cref="ArgumentException">The statistics take another number of values than an outcome has.</exception>
    /// <exception cref="OverflowException">A statistic does not fit in Int64.</exception>
    public ConditionalDistribution GroupBy(IntegerStatistics statistics)
    {
        ArgumentNullException.ThrowIfNull(statistics);
        if (statistics.CellCount != OutcomeLength)
        {
            throw new ArgumentException(
                $"The statistics take {statistics.CellCount} values. An outcome has {OutcomeLength}.", nameof(statistics));
        }

        var groups = new OutcomeGroups();
        var values = new long[statistics.Count];
        for (var i = 0; i < Count; i++)
        {
            Evaluate(i);
            groups.Add(values, _masses[i]);
        }

        if (ObservedIndex is { } observed)
            Evaluate(observed);
        return groups.ToDistribution(ObservedIndex is null ? null : values, _relativeError);

        void Evaluate(int index)
        {
            for (var i = 0; i < values.Length; i++)
            {
                var weights = statistics.Coefficients(i);
                values[i] = 0;
                for (var j = 0; j < weights.Length; j++)
                    values[i] = checked(values[i] + (weights[j] * _outcomes[index][j]));
            }
        }
    }

    /// <summary>Tests whether the observed outcome is unusual.</summary>
    /// <param name="tail">
    /// The outcomes to treat as extreme. <see cref="ExactTail.ProbabilityOrder"/> works for every distribution. The others need
    /// outcomes of one number.
    /// </param>
    /// <remarks>
    /// The order applies to these outcomes. After <see cref="GroupBy"/> it compares the probabilities of whole groups, which can
    /// give another p-value than the tables themselves.
    /// </remarks>
    /// <exception cref="ArgumentException">The tail needs outcomes of one number, and these have more.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The tail is unknown.</exception>
    /// <exception cref="InvalidOperationException">There is no observed table.</exception>
    public ConditionalTest Test(ExactTail tail)
    {
        CheckTail(tail, OutcomeLength, nameof(tail));
        if (ObservedIndex is not { } observed)
            throw new InvalidOperationException("A test needs an observed table, and this distribution came from margins alone.");

        Mass extreme = default, unresolved = default, lower = default, upper = default;
        for (var i = 0; i < Count; i++)
        {
            if (tail != ExactTail.ProbabilityOrder)
            {
                // The outcomes are in increasing order.
                if (i <= observed)
                    lower += _masses[i];
                if (i >= observed)
                    upper += _masses[i];
                continue;
            }

            int? order = i == observed ? 0 : Mass.Compare(_masses[i], _masses[observed], _relativeError);
            if (order is null)
                unresolved += _masses[i];
            if (order is null or <= 0)
                extreme += _masses[i];
        }

        var pValue = tail switch
        {
            ExactTail.Lower => lower.Over(_total),
            ExactTail.Upper => upper.Over(_total),
            ExactTail.Doubled => Math.Min(1, 2 * Math.Min(lower.Over(_total), upper.Over(_total))),
            _ => extreme.Over(_total),
        };
        return new ConditionalTest(pValue, _probabilities[observed], unresolved.Over(_total), Count)
        {
            Tail = tail,
            IntegerStatistic = OutcomeLength == 1 ? _outcomes[observed][0] : null,
        };
    }

    /// <summary>Refuses an unknown tail, or one that needs a single number when there are more.</summary>
    internal static void CheckTail(ExactTail tail, int length, string parameter)
    {
        if (tail is < ExactTail.Lower or > ExactTail.ProbabilityOrder)
            throw new ArgumentOutOfRangeException(parameter, tail, "The tail is unknown.");
        if (tail != ExactTail.ProbabilityOrder && length != 1)
            throw new ArgumentException($"This tail needs one number to order the outcomes, not {length}.", parameter);
    }
}
