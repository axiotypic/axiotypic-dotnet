// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>What a <see cref="CompleteIndicator"/> does with a row that lacks the level of some factor.</summary>
public enum MissingLevelHandling
{
    /// <summary>Refuse the data.</summary>
    Refuse = 0,

    /// <summary>Leave out the whole row. The rest can differ from all the data if the level is not missing by chance.</summary>
    OmitRow = 1,

    /// <summary>Give the factor one more category, for the rows that lack its level. A factor with every level known gets
    /// none.</summary>
    AddCategory = 2,
}
