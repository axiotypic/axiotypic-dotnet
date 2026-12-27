// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Learning;

/// <summary>A named measure, the predictions it needs and the rule for comparing plans.</summary>
/// <remarks>Use a built-in measure or supply a metric. A metric can return NaN for an undefined score.
/// It must allow simultaneous calls when folds run in parallel.</remarks>
public sealed class ValidationScore
{
    private readonly RegressionMetric? _metric;
    private readonly Func<ScoreRanking, double>? _ranked;
    private readonly string? _reason;

    /// <summary>Names a metric of predicted values or positive-label probabilities.</summary>
    /// <exception cref="ArgumentException">The name is blank, the metric is null or a choice is invalid.
    /// For a ranking use <see cref="FromRanking"/>.</exception>
    public ValidationScore(string name, RegressionMetric metric, BestScore best,
        ComparedScore compared = ComparedScore.Pooled, ScoreInput input = ScoreInput.Values)
        : this(name, best, compared, input)
    {
        ArgumentNullException.ThrowIfNull(metric);
        if (input is not (ScoreInput.Values or ScoreInput.Probabilities))
        {
            throw new ArgumentOutOfRangeException(nameof(input), input, "Use values or probabilities for this metric.");
        }

        _metric = metric;
    }

    private ValidationScore(string name, BestScore best, ComparedScore compared, ScoreInput input)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (!Enum.IsDefined(best))
        {
            throw new ArgumentOutOfRangeException(nameof(best), best, "The choice of the best score is unknown.");
        }

        if (!Enum.IsDefined(compared))
        {
            throw new ArgumentOutOfRangeException(nameof(compared), compared, "The choice of the score to compare is unknown.");
        }

        Name = name;
        Best = best;
        Compared = compared;
        Input = input;
    }

    private ValidationScore(string name, Func<ScoreRanking, double> metric, BestScore best, ComparedScore compared,
        string? reason) : this(name, best, compared, ScoreInput.Ranking)
    {
        ArgumentNullException.ThrowIfNull(metric);
        _ranked = metric;
        _reason = reason;
    }

    /// <summary>Creates a score that shares the ranking with other measures of the same predictions.</summary>
    /// <exception cref="ArgumentException">The name is blank, the function is null or a choice is invalid.</exception>
    public static ValidationScore FromRanking(string name, Func<ScoreRanking, double> metric, BestScore best,
        ComparedScore compared = ComparedScore.MeanOfFolds) => new(name, metric, best, compared, null);

    /// <summary>Gets the name used in the report.</summary>
    public string Name { get; }

    /// <summary>Gets the kind of predictions the metric needs.</summary>
    public ScoreInput Input { get; }

    /// <summary>Gets whether smaller or larger values are better.</summary>
    public BestScore Best { get; }

    /// <summary>Gets the summary to use if this score selects the plan.</summary>
    public ComparedScore Compared { get; }

    /// <summary>Gets root mean squared error on all held-out rows. Smaller is better.</summary>
    public static ValidationScore RootMeanSquaredError { get; } =
        new(nameof(Metrics.RootMeanSquaredError), Metrics.RootMeanSquaredError, BestScore.Smallest);

    /// <summary>Gets mean absolute error on all held-out rows. Smaller is better.</summary>
    public static ValidationScore MeanAbsoluteError { get; } =
        new(nameof(Metrics.MeanAbsoluteError), Metrics.MeanAbsoluteError, BestScore.Smallest);

    /// <summary>Gets median absolute error on all held-out rows. Smaller is better.</summary>
    public static ValidationScore MedianAbsoluteError { get; } =
        new(nameof(Metrics.MedianAbsoluteError), Metrics.MedianAbsoluteError, BestScore.Smallest);

    /// <summary>Gets R² on all held-out rows. Larger is better.</summary>
    public static ValidationScore RSquared { get; } =
        new(nameof(Metrics.RSquared), Metrics.RSquared, BestScore.Largest);

    /// <summary>Gets pooled log loss. Smaller is better.</summary>
    public static ValidationScore LogLoss { get; } =
        new(nameof(Metrics.LogLoss), Metrics.LogLoss, BestScore.Smallest, input: ScoreInput.Probabilities);

    /// <summary>Gets the pooled Brier score. Smaller is better.</summary>
    public static ValidationScore BrierScore { get; } =
        new(nameof(Metrics.BrierScore), Metrics.BrierScore, BestScore.Smallest, input: ScoreInput.Probabilities);

    /// <summary>Gets the mean of the areas under the ROC curves of the folds. Larger is better.</summary>
    public static ValidationScore AreaUnderRocCurve { get; } =
        new(nameof(Metrics.AreaUnderRocCurve), ranking => ranking.AreaUnderRocCurve, BestScore.Largest,
            ComparedScore.MeanOfFolds, "The area under the ROC curve needs both positive and negative rows.");

    /// <summary>Gets the mean of the average precisions of the folds. Larger is better.</summary>
    public static ValidationScore AveragePrecision { get; } =
        new(nameof(Metrics.AveragePrecision), ranking => ranking.AveragePrecision, BestScore.Largest,
            ComparedScore.MeanOfFolds, "Average precision needs a positive row.");

    internal ScoreValue Measure(double[] targets, double[] predictions, ref ScoreRanking? ranking)
    {
        var value = _metric is not null ? _metric(targets, predictions)
            : _ranked!(ranking ??= Metrics.Rank(targets, predictions));
        var reason = this == RSquared ? "R² needs variation in the targets." : _reason;
        return new ScoreValue(value, targets.Length, double.IsNaN(value) ? reason ?? "The metric returned NaN." : null);
    }
}
