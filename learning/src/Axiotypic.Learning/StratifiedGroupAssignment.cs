// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Learning;

/// <summary>The test fold of each row and the group and class counts on both sides of each split.</summary>
public sealed class StratifiedGroupAssignment
{
    internal StratifiedGroupAssignment(int[] assignments, StratifiedGroupCounts[] folds)
    {
        Assignments = assignments;
        FoldAssignments = Array.AsReadOnly(assignments);
        Folds = Array.AsReadOnly(folds);
    }

    internal int[] Assignments { get; }

    /// <summary>Gets each row's test fold in input order, or -1 for a training row in a holdout.</summary>
    public IReadOnlyList<int> FoldAssignments { get; }

    /// <summary>Gets counts in fold order. A holdout has one entry.</summary>
    public IReadOnlyList<StratifiedGroupCounts> Folds { get; }
}
