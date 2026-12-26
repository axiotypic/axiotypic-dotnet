// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;

namespace Axiotypic.Bayesian;

/// <summary>How to draw the rows of a response. The distribution is set only for a continuous one.</summary>
internal sealed record OutcomeSpec(string Name, int Length, Expr Mean, int[]? Trials,
    bool UseDrawStream = false, Expr? ProcessTerms = null, BetaShapes? Shapes = null, RealDistribution? Distribution = null)
{
    internal static OutcomeSpec Counts(string name, BetaBinomial distribution, int[] trials)
    {
        var (alpha, beta) = distribution.Shapes;
        return new(name, trials.Length, alpha / (alpha + beta), trials, Shapes: distribution.Shapes);
    }

    internal static OutcomeSpec Counts(string name, BinomialLikelihood distribution, int[] trials) =>
        new(name, trials.Length, distribution.Probability, trials);
}

public sealed partial class Model
{
    /// <summary>Draws independent joint priors in declaration order, ignoring observed likelihoods.</summary>
    public PriorDraws SamplePrior(int draws, ulong seed, CancellationToken cancellationToken = default)
        => Compile().SamplePrior(draws, seed, cancellationToken);

    /// <summary>Evaluates named calculations and expected responses, including expected success counts.</summary>
    public Predictions Predict(ParameterDraws source, CancellationToken cancellationToken = default)
        => Compile().Predict(source, cancellationToken);

    /// <summary>Replicates observations and future outcomes once per joint parameter draw.</summary>
    public Predictions Simulate(ParameterDraws source, ulong seed, CancellationToken cancellationToken = default)
        => Compile().Simulate(source, seed, cancellationToken);

    /// <summary>Declares prediction rows with any continuous distribution, without adding evidence to the model.</summary>
    /// <param name="name">The name of the outcome.</param>
    /// <param name="distribution">The distribution. Each input is common to all rows or has one value per row.</param>
    /// <param name="count">The positive number of rows.</param>
    public void Outcome(string name, RealDistribution distribution, int count)
        => ContinuousOutcome(name, distribution, count, useDrawStream: false);

    /// <summary>Declares beta-binomial prediction rows without adding evidence to the model.</summary>
    /// <param name="name">The name of the outcome.</param>
    /// <param name="distribution">The shapes, each common to all rows or with one value per row.</param>
    /// <param name="trials">The positive number of trials in each row.</param>
    public void Outcome(string name, BetaBinomial distribution, ReadOnlySpan<int> trials)
    {
        ArgumentNullException.ThrowIfNull(distribution);
        CheckTrials(trials);
        distribution.Validate(_owner, trials.Length, nameof(distribution));
        Reserve(name);
        _outcomes.Add(OutcomeSpec.Counts(name, distribution, trials.ToArray()));
    }

    /// <summary>Declares binomial prediction rows without adding evidence to the model.</summary>
    /// <param name="name">The name of the outcome.</param>
    /// <param name="distribution">The logit or probability, common to all rows or with one value per row.</param>
    /// <param name="trials">The positive number of trials in each row.</param>
    public void Outcome(string name, BinomialLikelihood distribution, ReadOnlySpan<int> trials)
    {
        ArgumentNullException.ThrowIfNull(distribution);
        CheckTrials(trials);
        distribution.Validate(_owner, trials.Length, nameof(distribution));
        Reserve(name);
        _outcomes.Add(OutcomeSpec.Counts(name, distribution, trials.ToArray()));
    }

    private static void CheckTrials(ReadOnlySpan<int> trials)
    {
        if (trials.IsEmpty || trials.ContainsAnyExceptInRange(1, int.MaxValue))
        {
            throw new ArgumentException("Supply a positive trial count per prediction row.", nameof(trials));
        }
    }

    private void ContinuousOutcome(string name, RealDistribution distribution, int count, bool useDrawStream)
    {
        ArgumentNullException.ThrowIfNull(distribution);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        distribution.Validate(_owner, count, nameof(distribution));
        Reserve(name);
        _outcomes.Add(new(name, count, distribution.Mean, null, useDrawStream, Distribution: distribution));
    }

    /// <summary>Declares prediction rows using a training specification and new inputs, without adding evidence.</summary>
    /// <param name="name">The name of the outcome.</param>
    /// <param name="spec">The training specification, which gives the kind of response and the link.</param>
    /// <param name="rows">The new rows, encoded with the training schema.</param>
    /// <param name="coefficients">The coefficients of the design.</param>
    /// <param name="offset">The offsets of the new rows. Supply them only if training used the same kind of offset.</param>
    /// <param name="trials">The positive number of trials in each row. Supply it only for binomial data.</param>
    /// <param name="standardDeviation">
    /// The standard deviation, common to all rows or with one value per row. Supply it only for Gaussian data.
    /// </param>
    /// <param name="additionalPredictor">
    /// Deviations of your own to add to the linear predictor, common to all rows or with one value per row.
    /// </param>
    /// <param name="varying">
    /// One fitted group effect for each varying block of the specification, in the same order. Map each to the new rows
    /// with <see cref="GroupEffect.ForRows"/>. Omit it if there are no blocks.
    /// </param>
    /// <exception cref="ArgumentNullException">A Gaussian outcome has no standard deviation.</exception>
    /// <exception cref="ArgumentException">
    /// The name is blank or in use, or an argument does not fit the specification, the rows or this model.
    /// </exception>
    /// <exception cref="InvalidOperationException">The specification has varying blocks, but no group effects.</exception>
    public void Outcome(string name, RegressionSpec spec, DesignMatrix rows, CoefficientExpr coefficients,
        Offset? offset = null, ReadOnlySpan<int> trials = default, Expr? standardDeviation = null,
        Expr? additionalPredictor = null, IReadOnlyList<GroupEffect>? varying = null) =>
        RegressionOutcome(name, spec, rows, coefficients, offset, trials, standardDeviation, additionalPredictor,
            [.. varying ?? []]);

    internal void RegressionOutcome(string name, RegressionSpec spec, DesignMatrix rows, CoefficientExpr coefficients,
        Offset? offset, ReadOnlySpan<int> trials, Expr? standardDeviation, Expr? additionalPredictor,
        ReadOnlySpan<GroupEffect> varying = default, bool useDrawStream = false)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(coefficients);
        if (coefficients.Values.Owner != _owner)
        {
            throw new ArgumentException("Use coefficients from this model.", nameof(coefficients));
        }

        var mean = spec.PredictMean(rows, coefficients, offset, additionalPredictor, varying);
        if (spec.Response is BinomialResponse)
        {
            if (trials.Length != rows.RowCount || trials.ContainsAnyExceptInRange(1, int.MaxValue))
            {
                throw new ArgumentException("Supply a positive trial count per prediction row.", nameof(trials));
            }
        }
        else if (!trials.IsEmpty)
        {
            throw new ArgumentException("Only binomial outcomes use trial counts.", nameof(trials));
        }

        if (spec.Response is GaussianResponse)
        {
            CheckScale(standardDeviation);
            ContinuousOutcome(name, RegressionResponse(mean, standardDeviation, rows.RowCount), rows.RowCount, useDrawStream);
            return;
        }

        if (standardDeviation is not null)
        {
            throw new ArgumentException("Only Gaussian outcomes use a standard deviation.", nameof(standardDeviation));
        }

        Reserve(name);
        _outcomes.Add(new(name, rows.RowCount, mean, trials.IsEmpty ? null : trials.ToArray(), useDrawStream));
    }
}
