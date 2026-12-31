// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>What every study under a plan must supply before a model can be fitted. A rule never changes.</summary>
public sealed class SampleRule
{
    private SampleRule(string keyColumn) => KeyColumn = keyColumn;

    /// <summary>Gets the column that identifies each row.</summary>
    public string KeyColumn { get; }

    /// <summary>Gets the column of the groups in the grid, or null if the rule needs no grid.</summary>
    public string? GroupColumn { get; private init; }

    /// <summary>Gets the column of the number in the grid, such as an age or a dose, or null if the rule needs no grid.</summary>
    public string? ValueColumn { get; private init; }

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

    /// <summary>Copies the rule and also requires one row for each pair of a group and a value in a planned grid.</summary>
    /// <remarks>Each study supplies its own grid with <see cref="RunRequest.WithExpectedGrid"/>. The three grid columns
    /// and the row key must all be different.</remarks>
    /// <param name="groupColumn">A categorical input of the formula with text keys.</param>
    /// <param name="valueColumn">A numeric input of the formula, such as an age or a dose.</param>
    /// <param name="trialsColumn">The column of trials in the formula.</param>
    /// <exception cref="ArgumentException">A name is blank or is not valid text, or two names are the same.</exception>
    public SampleRule RequireBinomialGrid(string groupColumn, string valueColumn, string trialsColumn)
    {
        PlanText.Require(groupColumn, nameof(groupColumn));
        PlanText.Require(valueColumn, nameof(valueColumn));
        PlanText.Require(trialsColumn, nameof(trialsColumn));
        const string message = "The grid needs three different columns, each separate from the row key.";
        if (groupColumn == KeyColumn)
        {
            throw new ArgumentException(message, nameof(groupColumn));
        }

        if (valueColumn == KeyColumn || valueColumn == groupColumn)
        {
            throw new ArgumentException(message, nameof(valueColumn));
        }

        if (trialsColumn == KeyColumn || trialsColumn == groupColumn || trialsColumn == valueColumn)
        {
            throw new ArgumentException(message, nameof(trialsColumn));
        }

        return new SampleRule(KeyColumn) { GroupColumn = groupColumn, ValueColumn = valueColumn, TrialsColumn = trialsColumn };
    }
}
