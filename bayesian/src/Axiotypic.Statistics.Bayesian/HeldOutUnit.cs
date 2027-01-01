// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>What a predictive score leaves out of the fit at one time. It is data, so a plan can save it.</summary>
/// <remarks>
/// <para>
/// A score asks how well a model predicts rows that it did not see. Leaving out one row asks about a new row of a group that
/// the model knows from its other rows. Leaving out a whole group asks about a group that the model has not seen, which is
/// usually harder. The two scores answer different questions, so never subtract one from the other.
/// </para>
/// A row with 3 successes in 10 trials is left out as a whole. No unit here leaves out a single trial.
/// </remarks>
public sealed class HeldOutUnit
{
    private HeldOutUnit(string? column) => Column = column;

    /// <summary>Gets the unit that leaves out one row at a time.</summary>
    public static HeldOutUnit Row { get; } = new(null);

    /// <summary>Gets the column of the groups, or null if the unit is a row.</summary>
    public string? Column { get; }

    /// <summary>Leaves out all the rows of one group at a time.</summary>
    /// <param name="column">A categorical input of the formula. Rows with the same key in it are one group.</param>
    /// <exception cref="ArgumentException">The name is blank or is not valid text.</exception>
    public static HeldOutUnit Group(string column) => new(PlanText.Require(column, nameof(column)));

    /// <summary>Describes the unit, such as <c>one row</c>.</summary>
    public override string ToString() => Column is null ? "one row" : $"all rows with the same {PlanText.Show(Column)}";
}
