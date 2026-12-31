// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Frozen;

namespace Axiotypic.Sql.EntityFrameworkCore.Testing;

/// <summary>What a comparison accepts.</summary>
/// <remarks>Options retain the supplied collections. Each comparison copies them before it reads the DACPAC.</remarks>
public sealed record SqlProjectComparisonOptions
{
    /// <summary>
    /// Read-only options that fail on every detected difference. Use a <c>with</c> expression to accept known differences.
    /// The comparison still examines only the objects and attributes described by <see cref="SqlProjectComparison"/>.
    /// </summary>
    public static SqlProjectComparisonOptions Strict { get; } = new() { ReportedRules = FrozenSet<ModelDifferenceRule>.Empty };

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

    internal static SqlProjectComparisonOptions Snapshot(SqlProjectComparisonOptions? options)
    {
        if (options is null)
        {
            return new SqlProjectComparisonOptions();
        }

        if (options.KnownDifferences is null || options.ReportedRules is null)
        {
            throw new ArgumentException("KnownDifferences and ReportedRules must both have a value. Use an empty collection for none.", nameof(options));
        }

        var known = options.KnownDifferences.ToArray();
        for (var i = 0; i < known.Length; i++)
        {
            if (known[i] is null)
            {
                throw new ArgumentException($"KnownDifferences[{i}] is null.", nameof(options));
            }
        }

        var reported = options.ReportedRules.ToHashSet();
        foreach (var rule in reported)
        {
            if (!Enum.IsDefined(rule))
            {
                throw new ArgumentException($"ReportedRules contains an unknown rule ({rule}).", nameof(options));
            }
        }

        return options with { KnownDifferences = known, ReportedRules = reported };
    }
}
