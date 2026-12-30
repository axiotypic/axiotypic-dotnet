// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>What a study observed in the rows that have every category of a profile and at least one trial.</summary>
/// <remarks>
/// <para>
/// For example, if group B has trials at ages 10 and 14, a profile for B at age 12 is within
/// range even if nobody in B was 12. A row with zero trials cannot extend that range.
/// </para>
/// Each numeric input is compared with its own range. With two or more numeric inputs, a combination that no row comes
/// near can still pass.
/// </remarks>
public sealed class ProfileSupport
{
    internal ProfileSupport(Profile profile, int rowCount, ObservedRange[] ranges)
    {
        Profile = profile;
        RowCount = rowCount;
        Ranges = ImmutableCollectionsMarshal.AsImmutableArray(ranges);
    }

    /// <summary>Gets the profile.</summary>
    public Profile Profile { get; }

    /// <summary>Gets the number of rows that have every category of the profile and at least one trial.</summary>
    public int RowCount { get; }

    /// <summary>Gets the range of each numeric input in those rows. It is empty if there are no such rows.</summary>
    public IReadOnlyList<ObservedRange> Ranges { get; }

    /// <summary>Gets whether there are such rows and every value of the profile lies in its range.</summary>
    public bool IsObserved => RowCount > 0 && Ranges.All(range => range.IsObserved);
}
