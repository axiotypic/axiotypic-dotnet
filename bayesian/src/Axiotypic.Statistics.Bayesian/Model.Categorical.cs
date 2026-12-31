// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class Model
{
    /// <summary>Adds one log probability per row, with the first label as the reference.</summary>
    /// <remarks>
    /// Supply a predictor for each remaining label in order. Expected responses give one probability per label.
    /// Simulations and scores use zero-based positions in <see cref="UnorderedAnswers.Labels"/>.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The distribution or the answers are null.</exception>
    /// <exception cref="ArgumentException">
    /// The name is blank or in use, or the predictors do not match the labels, rows or model.
    /// </exception>
    /// <exception cref="OverflowException">The number of rows times the number of labels exceeds <see cref="int.MaxValue"/>.</exception>
    public void Observe(string name, Categorical distribution, UnorderedAnswers answers)
    {
        ArgumentNullException.ThrowIfNull(distribution);
        ArgumentNullException.ThrowIfNull(answers);
        ObservePositions(name, distribution, answers.LabelArray, answers.Positions, nameof(distribution));
    }

    internal void ObservePositions(string name, Categorical distribution, string[] labels, ReadOnlySpan<int> positions,
        string parameter)
    {
        distribution.Validate(_owner, positions.Length, labels.Length, parameter);
        var terms = distribution.LogTerms(positions);
        CategoricalOutcome(name, distribution, labels, positions.Length);
        AddProbabilities(name, nameof(Categorical), terms, positions, null, answers: labels);
    }

    /// <summary>Declares future unordered answers without adding evidence.</summary>
    /// <param name="name">The name of the outcome.</param>
    /// <param name="distribution">One predictor per label after the reference.</param>
    /// <param name="labels">All possible answers, reference first. The model copies the list.</param>
    /// <param name="count">The positive number of rows.</param>
    /// <remarks>Expected responses give probabilities in label order for each row. Simulations give one position per row.</remarks>
    /// <exception cref="ArgumentNullException">The distribution or labels are null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The number of rows is not positive.</exception>
    /// <exception cref="ArgumentException">
    /// The name is blank or in use, a label is blank or repeated, or the predictors do not match the labels, rows or model.
    /// </exception>
    /// <exception cref="OverflowException">The number of rows times the number of labels exceeds <see cref="int.MaxValue"/>.</exception>
    public void Outcome(string name, Categorical distribution, IReadOnlyList<string> labels, int count)
    {
        ArgumentNullException.ThrowIfNull(distribution);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        var copy = AnswerLabels.Copy(labels, nameof(labels));
        distribution.Validate(_owner, count, copy.Length, nameof(distribution));
        CategoricalOutcome(name, distribution, copy, count);
    }

    /// <summary>Adds one joint log probability per row of unordered answer counts, including all constants.</summary>
    /// <param name="name">The name of the response.</param>
    /// <param name="distribution">One predictor per label after the reference.</param>
    /// <param name="labels">One label per column, reference first. The model copies the list.</param>
    /// <param name="counts">Counts in label order. A row with no trials adds zero.</param>
    /// <remarks>
    /// Predictions give one count per label in each row. Leave-one-out scores omit a whole row.
    /// Cross-validation and refits require one answer per row.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The distribution, labels or counts are null.</exception>
    /// <exception cref="ArgumentException">
    /// The name is blank or in use, a label is blank or repeated, or the labels, counts, predictors or model do not agree.
    /// </exception>
    public void Observe(string name, Categorical distribution, IReadOnlyList<string> labels, MultinomialResponse counts)
    {
        ArgumentNullException.ThrowIfNull(distribution);
        ArgumentNullException.ThrowIfNull(counts);
        var copy = AnswerLabels.Copy(labels, nameof(labels));
        if (copy.Length != counts.CategoryCount)
        {
            throw new ArgumentException("Supply one label per column of counts.", nameof(labels));
        }

        distribution.Validate(_owner, counts.Count, copy.Length, nameof(distribution));
        var terms = distribution.LogTerms(counts);
        var trials = counts.Trials.ToArray();
        CategoricalOutcome(name, distribution, copy, counts.Count, trials);
        AddProbabilities(name, nameof(Categorical), terms, counts.Counts, trials, answers: copy);
    }

    /// <summary>Declares future counts of unordered answers without adding evidence.</summary>
    /// <param name="name">The name of the outcome.</param>
    /// <param name="distribution">One predictor per label after the reference.</param>
    /// <param name="labels">One label per column, reference first. The model copies the list.</param>
    /// <param name="trials">A nonnegative total per row. The model copies the totals.</param>
    /// <remarks>Expected counts and simulated counts follow label order within each row.</remarks>
    /// <exception cref="ArgumentNullException">The distribution or labels are null.</exception>
    /// <exception cref="ArgumentException">
    /// The name is blank or in use, a label is blank or repeated, a total is negative, there are no rows or the predictors
    /// do not match the labels, rows or model.
    /// </exception>
    /// <exception cref="OverflowException">The number of rows times the number of labels exceeds <see cref="int.MaxValue"/>.</exception>
    public void Outcome(string name, Categorical distribution, IReadOnlyList<string> labels, ReadOnlySpan<int> trials)
    {
        ArgumentNullException.ThrowIfNull(distribution);
        CheckTrials(trials);
        var copy = AnswerLabels.Copy(labels, nameof(labels));
        distribution.Validate(_owner, trials.Length, copy.Length, nameof(distribution));
        CategoricalOutcome(name, distribution, copy, trials.Length, trials.ToArray());
    }

    private void CategoricalOutcome(string name, Categorical distribution, string[] labels, int count, int[]? trials = null)
    {
        var cells = checked(count * labels.Length);
        Reserve(name);
        _outcomes.Add(new(name, trials is null ? count : cells, null, Trials: trials, Categorical: distribution, Labels: labels));
    }
}
