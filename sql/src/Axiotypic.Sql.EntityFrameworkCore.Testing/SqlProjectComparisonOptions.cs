// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.EntityFrameworkCore.Testing;

/// <summary>What a comparison accepts.</summary>
/// <remarks>Options retain the supplied collections. A comparison records its results when it is created.</remarks>
public sealed record SqlProjectComparisonOptions
{
    /// <summary>The differences accepted for now.</summary>
    public IReadOnlyList<KnownDifference> KnownDifferences { get; init; } = [];

    /// <summary>
    /// The rules whose differences are reported but do not fail the comparison. By default they are
    /// <see cref="ModelDifferenceRule.DeleteBehavior"/>, <see cref="ModelDifferenceRule.UnmodeledForeignKey"/>,
    /// <see cref="ModelDifferenceRule.FixedLength"/> and <see cref="ModelDifferenceRule.UnmappedRequiredColumn"/>.
    /// </summary>
    public IReadOnlySet<ModelDifferenceRule> ReportedRules { get; init; } = new HashSet<ModelDifferenceRule>
    {
        ModelDifferenceRule.DeleteBehavior,
        ModelDifferenceRule.UnmodeledForeignKey,
        ModelDifferenceRule.FixedLength,
        ModelDifferenceRule.UnmappedRequiredColumn,
    };
}
