// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modelling;

namespace Axiotypic.Bayesian;

internal sealed record OutcomeSpec(string Name, int Length, Expr Mean, Expr? StandardDeviation, int[]? Trials,
    bool UseDrawStream = false, Expr? ProcessTerms = null);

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

    /// <summary>Declares Gaussian prediction rows without adding evidence to the model.</summary>
    public void Outcome(string name, Normal distribution, int count)
        => GaussianOutcome(name, distribution, count, useDrawStream: false);

    private void GaussianOutcome(string name, Normal distribution, int count, bool useDrawStream)
    {
        ArgumentNullException.ThrowIfNull(distribution);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        distribution.Validate(_owner, count);
        Reserve(name);
        _outcomes.Add(new(name, count, distribution.Mean, distribution.StandardDeviation, null, useDrawStream));
    }

    /// <summary>Declares prediction rows using a training specification and new inputs, without adding evidence.</summary>
    /// <remarks>
    /// Supply new trial counts only for binomial data and a scale only for Gaussian data.
    /// The fixed predictor uses the training schema and requires the same kind of offset as the original.
    /// </remarks>
    public void Outcome(string name, RegressionSpec spec, DesignMatrix rows, CoefficientExpr coefficients,
        Offset? offset = null, ReadOnlySpan<int> trials = default, Expr? standardDeviation = null)
        => RegressionOutcome(name, spec, rows, coefficients, offset, trials, standardDeviation, null);

    /// <summary>Declares future observations conditioned on fitted group effects for the supplied rows.</summary>
    public void Outcome(string name, RegressionSpec spec, DesignMatrix rows, CoefficientExpr coefficients,
        ReadOnlySpan<GroupEffect> varying, Offset? offset = null, ReadOnlySpan<int> trials = default,
        Expr? standardDeviation = null) =>
        RegressionOutcome(name, spec, rows, coefficients, offset, trials, standardDeviation, null, varying);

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
            ArgumentNullException.ThrowIfNull(standardDeviation);
            GaussianOutcome(name, new Normal(mean, standardDeviation), rows.RowCount, useDrawStream);
            return;
        }

        if (standardDeviation is not null)
        {
            throw new ArgumentException("Only Gaussian outcomes use a standard deviation.", nameof(standardDeviation));
        }

        Reserve(name);
        _outcomes.Add(new(name, rows.RowCount, mean, null, trials.IsEmpty ? null : trials.ToArray(), useDrawStream));
    }
}
