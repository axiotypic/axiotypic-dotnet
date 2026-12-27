// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Modeling;

/// <summary>What every study under a plan must supply before a model can be fitted. A rule never changes.</summary>
public sealed class SampleRule
{
    private SampleRule(string keyColumn) => KeyColumn = keyColumn;

    /// <summary>Gets the column that identifies each row.</summary>
    public string KeyColumn { get; }

    /// <summary>Gets the column of the groups in the grid, or null if the rule needs no grid.</summary>
    public string? GroupColumn { get; private init; }

    /// <summary>Gets the column of the ages in the grid, or null if the rule needs no grid.</summary>
    public string? AgeColumn { get; private init; }

    /// <summary>Gets the column of the trials in the grid, or null if the rule needs no grid.</summary>
    public string? TrialsColumn { get; private init; }

    /// <summary>Requires a value in every column that the plan uses, and a different key for each row, which is not blank.</summary>
    /// <remarks>
    /// This rule cannot find a row that is absent. Add <see cref="RequireBinomialGrid"/> for that. The keys identify rows
    /// within one study. They cannot show that two studies are independent.
    /// </remarks>
    /// <param name="keyColumn">A column of text, whole numbers or Boolean values that the formula does not use.</param>
    /// <exception cref="ArgumentException">The name is blank or is not valid text.</exception>
    public static SampleRule RequireComplete(string keyColumn) => new(PlanText.Require(keyColumn, nameof(keyColumn)));

    /// <summary>Copies the rule and also requires one row for each pair of a group and an age in a planned grid.</summary>
    /// <remarks>Each study has its own grid. Supply it with <see cref="RunRequest.WithExpectedGrid"/>.</remarks>
    /// <param name="groupColumn">A categorical input of the formula with text keys.</param>
    /// <param name="ageColumn">A numeric input of the formula. It does not need to be an age.</param>
    /// <param name="trialsColumn">The column of trials in the formula.</param>
    /// <exception cref="ArgumentException">A name is blank or is not valid text, or two names are the same.</exception>
    public SampleRule RequireBinomialGrid(string groupColumn, string ageColumn, string trialsColumn)
    {
        PlanText.Require(groupColumn, nameof(groupColumn));
        PlanText.Require(ageColumn, nameof(ageColumn));
        PlanText.Require(trialsColumn, nameof(trialsColumn));
        if (ageColumn == groupColumn || trialsColumn == groupColumn || trialsColumn == ageColumn)
        {
            throw new ArgumentException("The grid needs three different columns.", nameof(trialsColumn));
        }

        return new SampleRule(KeyColumn) { GroupColumn = groupColumn, AgeColumn = ageColumn, TrialsColumn = trialsColumn };
    }
}
