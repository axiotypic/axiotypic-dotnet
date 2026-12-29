// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>A reference population and the quantity to predict for it in every study.</summary>
/// <remarks>The plan gives the units of the predictors. Cell counts come from the named source and stay fixed across studies.</remarks>
public sealed class PopulationTarget
{
    private PopulationTarget(string id, string source, string unit, PopulationPrediction prediction,
        IReadOnlyList<PopulationCell> cells, long totalTrials, bool allowsExtrapolation)
    {
        Id = id;
        Source = source;
        Unit = unit;
        Prediction = prediction;
        Cells = cells;
        TotalTrials = totalTrials;
        AllowsExtrapolation = allowsExtrapolation;
    }

    /// <summary>Gets the name of this population quantity.</summary>
    public string Id { get; }

    /// <summary>Gets the source of the grid and counts, including its revision.</summary>
    public string Source { get; }

    /// <summary>Gets what one trial represents, such as one visit.</summary>
    public string Unit { get; }

    /// <summary>Gets the scale of the prediction.</summary>
    public PopulationPrediction Prediction { get; }

    /// <summary>Gets the cells in the order given.</summary>
    public IReadOnlyList<PopulationCell> Cells { get; }

    /// <summary>Gets the sum of all cell counts.</summary>
    public long TotalTrials { get; }

    /// <summary>Gets whether the plan accepts profiles outside the observed ranges.</summary>
    public bool AllowsExtrapolation { get; }

    /// <summary>Copies the cells in order and requires a positive total number of trials.</summary>
    /// <exception cref="ArgumentException">A name is invalid, a choice is unknown, a cell is missing or the total is zero.</exception>
    public static PopulationTarget Create(string id, string source, string unit, PopulationPrediction prediction, params PopulationCell[] cells)
    {
        PlanText.Require(id, nameof(id));
        PlanText.Require(source, nameof(source));
        PlanText.Require(unit, nameof(unit));
        if (!Enum.IsDefined(prediction))
        {
            throw new ArgumentOutOfRangeException(nameof(prediction));
        }

        ArgumentNullException.ThrowIfNull(cells);
        var copy = ImmutableArray.Create(cells); // Array.AsReadOnly would expose the array through ICollection.SyncRoot.
        long total = 0;
        foreach (var cell in copy)
        {
            ArgumentNullException.ThrowIfNull(cell, nameof(cells));
            total += cell.Trials;
        }

        return total == 0 ? throw new ArgumentException("The population needs at least one trial.", nameof(cells))
            : new PopulationTarget(id, source, unit, prediction, copy, total, false);
    }

    /// <summary>Copies the target with permission to extrapolate. The study must still determine each linear predictor.</summary>
    public PopulationTarget AllowExtrapolation() => new(Id, Source, Unit, Prediction, Cells, TotalTrials, true);

    /// <summary>Gets the multiplier for a cell probability on the requested scale.</summary>
    /// <param name="index">The zero-based position of the cell.</param>
    public double Multiplier(int index) => Prediction == PopulationPrediction.ExpectedSuccesses
        ? Cells[index].Trials : (double)Cells[index].Trials / TotalTrials;
}
