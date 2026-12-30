// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

public sealed partial class ValidationScore
{
    private static readonly LabelRule s_encodedLabels = new();
    private readonly Func<ConfusionMatrix.Counts, double>? _decision;

    private ValidationScore(string name, LabelRule rule, Func<ConfusionMatrix.Counts, double> measure,
        string? reason = null, BestScore best = BestScore.Largest)
        : this(name, best, ComparedScore.Pooled, ScoreInput.Probabilities)
    {
        ArgumentNullException.ThrowIfNull(rule);
        DecisionRule = rule;
        _decision = measure;
        _reason = reason;
    }

    /// <summary>Gets the fixed rule used to score decisions, or null for other scores.</summary>
    /// <remarks>The labels must match the classifier's. The threshold and tie rule can differ.
    /// Decision scores compare pooled predictions. Give scores distinct names to compare several rules.</remarks>
    public LabelRule? DecisionRule { get; }

    internal double ScoreDecisions(ConfusionMatrix.Counts table) => _decision!(table);

    /// <summary>Scores the share of correct decisions. Larger is better.</summary>
    /// <param name="rule">The two labels, decision threshold and treatment of ties.</param>
    /// <param name="name">Nonblank name, unique within the report.</param>
    public static ValidationScore Accuracy(LabelRule rule, string name = nameof(ConfusionMatrix.Accuracy)) =>
        new(name, rule, table => table.Accuracy);

    /// <summary>Scores the share of actual positives detected, also called recall. Larger is better.</summary>
    /// <param name="rule">The two labels, decision threshold and treatment of ties.</param>
    /// <param name="name">Nonblank name, unique within the report.</param>
    public static ValidationScore Sensitivity(LabelRule rule, string name = nameof(ConfusionMatrix.Sensitivity)) =>
        new(name, rule, table => table.Sensitivity, "Sensitivity needs an actual positive.");

    /// <summary>Scores the share of actual negatives correctly classified. Larger is better.</summary>
    /// <param name="rule">The two labels, decision threshold and treatment of ties.</param>
    /// <param name="name">Nonblank name, unique within the report.</param>
    public static ValidationScore Specificity(LabelRule rule, string name = nameof(ConfusionMatrix.Specificity)) =>
        new(name, rule, table => table.Specificity, "Specificity needs an actual negative.");

    /// <summary>Scores the share of predicted positives that are correct. Larger is better.</summary>
    /// <param name="rule">The two labels, decision threshold and treatment of ties.</param>
    /// <param name="name">Nonblank name, unique within the report.</param>
    public static ValidationScore Precision(LabelRule rule, string name = nameof(ConfusionMatrix.Precision)) =>
        new(name, rule, table => table.Precision, "Precision needs a predicted positive.");

    /// <summary>Scores the mean of sensitivity and specificity. Larger is better.</summary>
    /// <param name="rule">The two labels, decision threshold and treatment of ties.</param>
    /// <param name="name">Nonblank name, unique within the report.</param>
    public static ValidationScore BalancedAccuracy(LabelRule rule, string name = nameof(ConfusionMatrix.BalancedAccuracy)) =>
        new(name, rule, table => table.BalancedAccuracy, "Balanced accuracy needs both actual labels.");

    /// <summary>Scores F1 from the counts of true positives and both kinds of error. Larger is better.</summary>
    /// <param name="rule">The two labels, decision threshold and treatment of ties.</param>
    /// <param name="name">Nonblank name, unique within the report.</param>
    public static ValidationScore F1(LabelRule rule, string name = nameof(ConfusionMatrix.F1)) =>
        new(name, rule, table => table.F1, "F1 needs an actual or predicted positive.");

    /// <summary>Scores the total cost of false alarms and misses. Smaller is better.</summary>
    /// <param name="rule">The two labels, decision threshold and treatment of ties.</param>
    /// <param name="falsePositiveCost">Finite, nonnegative cost per unit weight of false alarms.</param>
    /// <param name="falseNegativeCost">Finite, nonnegative cost per unit weight of missed positives.</param>
    /// <param name="name">Nonblank name, unique within the report.</param>
    /// <exception cref="ArgumentOutOfRangeException">A cost is negative or not finite.</exception>
    public static ValidationScore TotalCost(LabelRule rule, double falsePositiveCost, double falseNegativeCost,
        string name = nameof(ConfusionMatrix.TotalCost))
    {
        ConfusionMatrix.CheckCosts(falsePositiveCost, falseNegativeCost);
        return new(name, rule, table => table.TotalCost(falsePositiveCost, falseNegativeCost), best: BestScore.Smallest);
    }

    /// <summary>Scores the cost of errors divided by the weight of all rows. Smaller is better.</summary>
    /// <param name="rule">The two labels, decision threshold and treatment of ties.</param>
    /// <param name="falsePositiveCost">Finite, nonnegative cost per unit weight of false alarms.</param>
    /// <param name="falseNegativeCost">Finite, nonnegative cost per unit weight of missed positives.</param>
    /// <param name="name">Nonblank name, unique within the report.</param>
    /// <exception cref="ArgumentOutOfRangeException">A cost is negative or not finite.</exception>
    public static ValidationScore MeanCost(LabelRule rule, double falsePositiveCost, double falseNegativeCost,
        string name = nameof(ConfusionMatrix.MeanCost))
    {
        ConfusionMatrix.CheckCosts(falsePositiveCost, falseNegativeCost);
        return new(name, rule, table => table.MeanCost(falsePositiveCost, falseNegativeCost), best: BestScore.Smallest);
    }
}
