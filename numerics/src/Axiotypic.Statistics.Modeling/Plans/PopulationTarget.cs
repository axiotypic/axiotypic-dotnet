// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>A reference population and the quantity to predict for it in every study.</summary>
/// <remarks>
/// <para>
/// First predict the probability of success separately for each cell. Multiply each
/// probability by <see cref="Multiplier"/> and sum. Averaging log odds first would generally
/// give a different answer because converting log odds to a probability is nonlinear.
/// </para>
/// The plan gives the units of the predictors. Cell counts come from the named source and stay fixed across studies.
/// </remarks>
/// <example>
/// With 30 trials at age 10 and 70 at age 12, probabilities of 0.2 and 0.6 give 48
/// expected successes in 100 trials. The probability for a randomly selected trial is 0.48.
/// <code language="csharp">
/// using Axiotypic.Statistics.Modeling;
/// using Axiotypic.Statistics.Modeling.Plans;
///
/// var younger = new PopulationCell(Profile.Empty.With("age", 10d), 30);
/// var older = new PopulationCell(Profile.Empty.With("age", 12d), 70);
/// var target = PopulationTarget.Create("pass", "roster-v1", "attempt",
///     PopulationPrediction.ProbabilityPerTrial, younger, older);
/// double probability = 0.2 * target.Multiplier(0) + 0.6 * target.Multiplier(1);
/// </code>
/// <code language="fsharp">
/// open Axiotypic.Statistics.Modeling
/// open Axiotypic.Statistics.Modeling.Plans
///
/// let younger = PopulationCell(Profile.Empty.With("age", 10.0), 30)
/// let older = PopulationCell(Profile.Empty.With("age", 12.0), 70)
/// let target =
///     PopulationTarget.Create("pass", "roster-v1", "attempt",
///                             PopulationPrediction.ProbabilityPerTrial, younger, older)
/// let probability = 0.2 * target.Multiplier(0) + 0.6 * target.Multiplier(1)
/// </code>
/// </example>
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
    /// <remarks>
    /// For expected successes the weight is the cell's trial count. For probability per trial
    /// it is the cell's trial count divided by <see cref="TotalTrials"/>.
    /// </remarks>
    /// <param name="index">The zero-based position of the cell.</param>
    public double Multiplier(int index) => Prediction == PopulationPrediction.ExpectedSuccesses
        ? Cells[index].Trials : (double)Cells[index].Trials / TotalTrials;
}
