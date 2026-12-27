// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace Axiotypic.Modeling;

/// <summary>The rows that a study planned to have: every group at every age, with the same number of trials in each.</summary>
/// <remarks>
/// Write the grid from the protocol, before you look at the data. A grid that is made from the data under test cannot
/// show that a row is absent. A grid never changes.
/// </remarks>
public sealed class BinomialGrid
{
    private BinomialGrid(string[] groups, double[] ages, int trialsPerCell)
    {
        Groups = ImmutableCollectionsMarshal.AsImmutableArray(groups);
        Ages = ImmutableCollectionsMarshal.AsImmutableArray(ages);
        TrialsPerCell = trialsPerCell;
    }

    /// <summary>Gets the groups in the order given.</summary>
    public IReadOnlyList<string> Groups { get; }

    /// <summary>Gets the ages in the order given.</summary>
    public IReadOnlyList<double> Ages { get; }

    /// <summary>Gets the number of trials in every cell.</summary>
    public int TrialsPerCell { get; }

    /// <summary>Copies the groups and ages of a planned grid.</summary>
    /// <param name="groups">One or more different groups. Case matters.</param>
    /// <param name="ages">One or more different finite ages, in the unit that the plan declares.</param>
    /// <param name="trialsPerCell">The number of trials planned for each pair, which is more than zero.</param>
    /// <exception cref="ArgumentException">A list is empty or has a repeated value, a group is blank or is not valid text,
    /// or an age is not finite.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The number of trials is not positive.</exception>
    public static BinomialGrid Create(string[] groups, double[] ages, int trialsPerCell)
    {
        ArgumentNullException.ThrowIfNull(groups);
        ArgumentNullException.ThrowIfNull(ages);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(trialsPerCell);
        var ownGroups = groups.ToArray();
        var ownAges = ages.ToArray();
        foreach (var group in ownGroups)
        {
            PlanText.Require(group, nameof(groups));
        }

        if (ownGroups.Length == 0 || ownGroups.Distinct(StringComparer.Ordinal).Count() != ownGroups.Length)
        {
            throw new ArgumentException("Supply one or more different groups.", nameof(groups));
        }

        if (ownAges.Length == 0 || !ownAges.All(double.IsFinite) || ownAges.Distinct().Count() != ownAges.Length)
        {
            throw new ArgumentException("Supply one or more different finite ages.", nameof(ages));
        }

        return new BinomialGrid(ownGroups, ownAges, trialsPerCell);
    }
}
