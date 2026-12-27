// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Modeling;

/// <summary>What every study must supply before a plan can use its rows. A rule does not change after creation.</summary>
public sealed class SampleRule
{
    private SampleRule(string keyColumn, GridColumns? grid) => (KeyColumn, Grid) = (keyColumn, grid);

    /// <summary>Gets the text column that holds a different ID for each row.</summary>
    public string KeyColumn { get; }
    /// <summary>Gets whether each study must match a grid that its request declares.</summary>
    public bool RequiresGrid => Grid is not null;

    internal GridColumns? Grid { get; }

    /// <summary>Requires a value in every column that the plan reads, and a different ID for each row.</summary>
    /// <exception cref="ArgumentException">The name is blank.</exception>
    public static SampleRule RequireComplete(string keyColumn)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(keyColumn);
        return new SampleRule(keyColumn, null);
    }

    /// <summary>Returns a copy that also requires one row for each pair of group and age in a declared grid.</summary>
    /// <remarks>
    /// The plan only says that a grid is needed. Each study can have a different one, so
    /// <see cref="RunRequest.WithExpectedGrid"/> supplies its values.
    /// </remarks>
    /// <param name="groupColumn">The text predictor that names the group.</param>
    /// <param name="ageColumn">The numeric predictor that holds the age.</param>
    /// <param name="trialsColumn">The column that holds the number of trials.</param>
    /// <exception cref="ArgumentException">A name is blank, or two columns have the same name.</exception>
    public SampleRule RequireBinomialGrid(string groupColumn, string ageColumn, string trialsColumn)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(groupColumn);
        ArgumentException.ThrowIfNullOrWhiteSpace(ageColumn);
        ArgumentException.ThrowIfNullOrWhiteSpace(trialsColumn);
        return new HashSet<string>([KeyColumn, groupColumn, ageColumn, trialsColumn], StringComparer.Ordinal).Count == 4
            ? new SampleRule(KeyColumn, new GridColumns(groupColumn, ageColumn, trialsColumn))
            : throw new ArgumentException("The ID, group, age and trials must be four different columns.");
    }

    internal sealed record GridColumns(string Group, string Age, string Trials);
}

/// <summary>The pairs of group and age that a study was designed to have, with the number of trials in each.</summary>
/// <remarks>Take the values from the protocol. A grid read from the data cannot show that a row is missing.</remarks>
public sealed class BinomialGrid
{
    private BinomialGrid(ImmutableArray<string> groups, ImmutableArray<double> ages, int trialsPerCell)
        => (Groups, Ages, TrialsPerCell) = (groups, ages, trialsPerCell);

    /// <summary>Gets the groups in the order given.</summary>
    public IReadOnlyList<string> Groups { get; }
    /// <summary>Gets the ages in the order given, in the unit that the plan declares.</summary>
    public IReadOnlyList<double> Ages { get; }
    /// <summary>Gets the number of trials in each pair of group and age.</summary>
    public int TrialsPerCell { get; }

    /// <summary>Copies the values. The grid is every group at every age.</summary>
    /// <exception cref="ArgumentException">
    /// There are no groups or ages, a group is blank, an age is not finite, or a value is repeated.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">The number of trials is not positive.</exception>
    /// <exception cref="OverflowException">The grid has more pairs than an array can hold.</exception>
    public static BinomialGrid Create(string[] groups, double[] ages, int trialsPerCell)
    {
        ArgumentNullException.ThrowIfNull(groups);
        ArgumentNullException.ThrowIfNull(ages);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(trialsPerCell);

        // Adding zero turns a negative zero into zero, which is the same age.
        var labels = groups.ToImmutableArray();
        ImmutableArray<double> values = [.. ages.Select(age => age + 0.0)];
        if (labels.IsEmpty || labels.Any(string.IsNullOrWhiteSpace) ||
            labels.Distinct(StringComparer.Ordinal).Count() != labels.Length)
        {
            throw new ArgumentException("Supply groups that are different and not blank.", nameof(groups));
        }

        if (values.IsEmpty || !values.All(double.IsFinite) || values.Distinct().Count() != values.Length)
        {
            throw new ArgumentException("Supply ages that are different and finite.", nameof(ages));
        }

        _ = checked(labels.Length * values.Length);
        return new BinomialGrid(labels, values, trialsPerCell);
    }

    // The pairs in the order in which a missing one is reported.
    internal IEnumerable<(string Group, double Age)> Cells() =>
        from label in Groups from age in Ages select (label, age);
}
