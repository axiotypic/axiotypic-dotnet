// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The result of <see cref="Model.CheckDerivatives"/>.</summary>
public sealed class DerivativeCheck
{
    internal DerivativeCheck(int positions, DerivativeComparison[] comparisons)
    {
        Positions = positions;
        Comparisons = Array.AsReadOnly(comparisons);
    }

    /// <summary>Gets whether the derivatives of every input passed. See <see cref="DerivativeComparison.Passed"/>.</summary>
    public bool Passed => Comparisons.All(comparison => comparison.Passed);

    /// <summary>Gets the number of positions that the check drew from the prior.</summary>
    public int Positions { get; }

    /// <summary>Gets one comparison for each input that depends on a parameter, in the order of the functions and inputs.</summary>
    public IReadOnlyList<DerivativeComparison> Comparisons { get; }

    /// <summary>Lists the comparisons, one on each line, in the invariant culture.</summary>
    /// <returns>The text. Lines are separated by <c>\n</c>.</returns>
    public override string ToString() => string.Join('\n', Comparisons);
}
