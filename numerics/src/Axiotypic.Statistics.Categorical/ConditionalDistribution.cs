// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>A finite list of outcomes with a probability for each. An outcome is a vector of whole numbers.</summary>
/// <remarks>
/// From <see cref="ExactConditional.Enumerate"/> an outcome is a table, with one count for each cell in full table order. The
/// outcomes are in lexicographic order: the first number decides, then the second, and so on.
/// </remarks>
public sealed class ConditionalDistribution
{
    private readonly long[][] _outcomes;
    private readonly double[] _probabilities;

    /// <summary>Keeps the outcomes without copying them.</summary>
    internal ConditionalDistribution(long[][] outcomes, Mass[] masses, int? observed)
    {
        _outcomes = outcomes;
        ObservedIndex = observed;
        var total = default(Mass);
        foreach (var mass in masses)
            total += mass;
        _probabilities = Array.ConvertAll(masses, mass => mass.Over(total));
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
}
