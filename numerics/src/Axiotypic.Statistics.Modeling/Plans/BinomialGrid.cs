// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>The expected combinations of group and numeric value, with a common trial count per combination.</summary>
/// <remarks>
/// <para>
/// Two groups and three ages require six rows. With ten trials per pair, the study must
/// supply sixty trials in all. The six row totals must also be correct individually.
/// </para>
/// Write the grid from the protocol, before you look at the data. A grid that is made from the data under test cannot
/// show that a row is absent. A grid never changes.
/// </remarks>
public sealed class BinomialGrid
{
    private BinomialGrid(string[] groups, double[] values, int trialsPerCell)
    {
        Groups = ImmutableCollectionsMarshal.AsImmutableArray(groups);
        Values = ImmutableCollectionsMarshal.AsImmutableArray(values);
        TrialsPerCell = trialsPerCell;
    }

    /// <summary>Gets the groups in the order given.</summary>
    public IReadOnlyList<string> Groups { get; }

    /// <summary>Gets the values of the number in the order given, such as ages or doses.</summary>
    public IReadOnlyList<double> Values { get; }

    /// <summary>Gets the number of trials in every cell.</summary>
    public int TrialsPerCell { get; }

    /// <summary>Copies the groups and values of a planned grid.</summary>
    /// <param name="groups">One or more different groups. Case matters.</param>
    /// <param name="values">One or more different finite numbers, such as ages or doses, in the unit that the plan declares. A
    /// column of 32-bit floats holds the nearest value to 0.1, and the check compares each number in that form.</param>
    /// <param name="trialsPerCell">The number of trials planned for each pair, which is more than zero.</param>
    /// <exception cref="ArgumentException">A list is empty or has a repeated value, a group is blank or is not valid text,
    /// or a value is not finite.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The number of trials is not positive.</exception>
    public static BinomialGrid Create(string[] groups, double[] values, int trialsPerCell)
    {
        ArgumentNullException.ThrowIfNull(groups);
        ArgumentNullException.ThrowIfNull(values);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(trialsPerCell);
        var ownGroups = groups.ToArray();
        var ownValues = values.ToArray();
        foreach (var group in ownGroups)
        {
            PlanText.Require(group, nameof(groups));
        }

        if (ownGroups.Length == 0 || ownGroups.Distinct(StringComparer.Ordinal).Count() != ownGroups.Length)
        {
            throw new ArgumentException("Supply one or more different groups.", nameof(groups));
        }

        // The values can come from a file, which could list many that share the default hash of a double.
        if (ownValues.Length == 0 || !ownValues.All(double.IsFinite) ||
            ownValues.Distinct(SeededEqualityComparer<double>.Instance).Count() != ownValues.Length)
        {
            throw new ArgumentException("Supply one or more different finite values.", nameof(values));
        }

        return new BinomialGrid(ownGroups, ownValues, trialsPerCell);
    }
}
