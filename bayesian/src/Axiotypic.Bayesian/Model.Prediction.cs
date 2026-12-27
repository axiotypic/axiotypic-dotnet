// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;

namespace Axiotypic.Bayesian;

/// <summary>How to draw the rows of a response.</summary>
/// <remarks>
/// One distribution is set, except for a Gaussian process. Successes also need their trials, and categories their totals,
/// which are in <c>Trials</c> too. Only categories have more than one name. They have no mean, because each category has
/// its own.
/// </remarks>
internal sealed record OutcomeSpec(string Name, int Length, Expr? Mean, bool UseDrawStream = false, Expr? ProcessTerms = null,
    RealDistribution? Distribution = null, SuccessDistribution? Successes = null, int[]? Trials = null,
    CountDistribution? Counts = null, CategoryDistribution? Categories = null)
{
    internal Expr[] Inputs { get; } =
        Distribution?.Inputs ?? Successes?.Inputs ?? Counts?.Inputs ?? Categories?.Inputs ?? [];

    /// <summary>Gets the name of each variable that the predictions hold. Each variable has one element per row.</summary>
    internal string[] Variables { get; init; } = [Name];
}

public sealed partial class Model
{
    /// <summary>Draws independent joint priors in declaration order, ignoring observed likelihoods.</summary>
    public PriorDraws SamplePrior(int draws, ulong seed, CancellationToken cancellationToken = default)
        => Compile().SamplePrior(draws, seed, cancellationToken);

    /// <summary>Returns named calculations and expected responses, including expected successes, per joint draw.</summary>
    /// <exception cref="ArgumentException">
    /// The draws do not match the model, or the density changed since an in-memory <see cref="Posterior"/> was fitted.
    /// </exception>
    public Predictions PredictExpectedResponse(ParameterDraws source, CancellationToken cancellationToken = default)
        => Compile().PredictExpectedResponse(source, cancellationToken);

    /// <summary>Replicates observations and future outcomes once per joint parameter draw.</summary>
    /// <exception cref="ArgumentException">
    /// The draws do not match the model, or the density changed since an in-memory <see cref="Posterior"/> was fitted.
    /// </exception>
    public Predictions Simulate(ParameterDraws source, ulong seed, CancellationToken cancellationToken = default)
        => Compile().Simulate(source, seed, cancellationToken);

    /// <summary>Declares prediction rows with any continuous distribution, without adding evidence to the model.</summary>
    /// <param name="name">The name of the outcome.</param>
    /// <param name="distribution">The distribution. Each input is common to all rows or has one value per row.</param>
    /// <param name="count">The positive number of rows.</param>
    public void Outcome(string name, RealDistribution distribution, int count)
        => ContinuousOutcome(name, distribution, count, useDrawStream: false);

    /// <summary>Declares prediction rows of successes in known trials, without adding evidence to the model.</summary>
    /// <param name="name">The name of the outcome.</param>
    /// <param name="distribution">The distribution. Each input is common to all rows or has one value per row.</param>
    /// <param name="trials">The number of trials in each row, which can be zero.</param>
    public void Outcome(string name, SuccessDistribution distribution, ReadOnlySpan<int> trials)
    {
        ArgumentNullException.ThrowIfNull(distribution);
        CheckTrials(trials);
        distribution.Validate(_owner, trials.Length, nameof(distribution));
        SuccessOutcome(name, distribution, trials, useDrawStream: false);
    }

    /// <summary>Declares prediction rows of counts with no known upper limit, without adding evidence to the model.</summary>
    /// <param name="name">The name of the outcome.</param>
    /// <param name="distribution">The distribution. Each input is common to all rows or has one value per row.</param>
    /// <param name="count">The positive number of rows.</param>
    public void Outcome(string name, CountDistribution distribution, int count)
    {
        ArgumentNullException.ThrowIfNull(distribution);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        distribution.Validate(_owner, count, nameof(distribution));
        CountOutcome(name, distribution, count, useDrawStream: false);
    }

    /// <summary>Declares totals to divide among categories, without adding evidence to the model.</summary>
    /// <param name="name">The name of the outcome.</param>
    /// <param name="distribution">The distribution. Each input is common to all rows or has one value per row.</param>
    /// <param name="totals">The total of each row, which can be zero.</param>
    /// <param name="categories">
    /// The names of the categories, in the order of the distribution. <see cref="CountTable.Categories"/> gives those of
    /// the data.
    /// </param>
    /// <remarks>
    /// Predictions have one variable for each category, named after the outcome and the category with a dot between them,
    /// such as <c>next.both</c>. Each has one element per row.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// A name is blank, repeated or in use, a total is negative, there are no totals, or the distribution does not fit
    /// this model or the numbers of rows and categories.
    /// </exception>
    public void Outcome(string name, CategoryDistribution distribution, ReadOnlySpan<int> totals,
        IReadOnlyList<string> categories)
    {
        ArgumentNullException.ThrowIfNull(distribution);
        ArgumentNullException.ThrowIfNull(categories);
        if (totals.IsEmpty || totals.ContainsAnyExceptInRange(0, int.MaxValue))
        {
            throw new ArgumentException("Supply one total, of zero or more, per prediction row.", nameof(totals));
        }

        string[] names = [.. categories];
        if (Array.FindIndex(names, string.IsNullOrWhiteSpace) is >= 0 and var blank)
        {
            throw new ArgumentException($"The category at position {blank} has no name.", nameof(categories));
        }

        if (names.Distinct(StringComparer.Ordinal).Count() != names.Length)
        {
            throw new ArgumentException("A category name is repeated.", nameof(categories));
        }

        distribution.Validate(_owner, totals.Length, names.Length, nameof(distribution));
        CategoryOutcome(name, distribution, totals, names);
    }

    private void CategoryOutcome(string name, CategoryDistribution distribution, ReadOnlySpan<int> totals,
        IReadOnlyList<string> categories)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        string[] variables = [.. categories.Select(category => $"{name}.{category}")];
        // Check every name before the first is reserved, so that a failure leaves them all free.
        CheckAvailable(name);
        foreach (var variable in variables)
        {
            CheckAvailable(variable);
        }

        Reserve(name);
        _names.UnionWith(variables);
        _outcomes.Add(new(name, totals.Length, null, Trials: totals.ToArray(), Categories: distribution)
        {
            Variables = variables,
        });
    }

    private void SuccessOutcome(string name, SuccessDistribution distribution, ReadOnlySpan<int> trials, bool useDrawStream)
    {
        Reserve(name);
        _outcomes.Add(new(name, trials.Length, distribution.Probability, useDrawStream, Successes: distribution,
            Trials: trials.ToArray()));
    }

    private void CountOutcome(string name, CountDistribution distribution, int count, bool useDrawStream)
    {
        Reserve(name);
        _outcomes.Add(new(name, count, distribution.Mean, useDrawStream, Counts: distribution));
    }

    private static void CheckTrials(ReadOnlySpan<int> trials)
    {
        if (trials.IsEmpty || trials.ContainsAnyExceptInRange(0, int.MaxValue))
        {
            throw new ArgumentException("Supply one trial count, of zero or more, per prediction row.", nameof(trials));
        }
    }

    private void ContinuousOutcome(string name, RealDistribution distribution, int count, bool useDrawStream)
    {
        ArgumentNullException.ThrowIfNull(distribution);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        distribution.Validate(_owner, count, nameof(distribution));
        Reserve(name);
        _outcomes.Add(new(name, count, distribution.Mean, useDrawStream, Distribution: distribution));
    }

    /// <summary>Declares prediction rows using a training specification and new inputs, without adding evidence.</summary>
    /// <param name="name">The name of the outcome.</param>
    /// <param name="spec">The training specification, which gives the kind of response and the link.</param>
    /// <param name="rows">The new rows, encoded with the training schema.</param>
    /// <param name="coefficients">The coefficients of the design.</param>
    /// <param name="offset">The offsets of the new rows. Supply them only if training used the same kind of offset.</param>
    /// <param name="trials">The number of trials in each row, which can be zero. Supply it only for binomial data.</param>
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

        var mean = spec.Mean(rows, coefficients, offset, additionalPredictor, varying);
        if (spec.Response is BinomialResponse)
        {
            if (trials.Length != rows.RowCount || trials.ContainsAnyExceptInRange(0, int.MaxValue))
            {
                throw new ArgumentException("Supply one trial count, of zero or more, per prediction row.", nameof(trials));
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

        if (spec.Response is BinomialResponse)
        {
            SuccessOutcome(name, new Binomial(mean), trials, useDrawStream);
        }
        else
        {
            CountOutcome(name, new Poisson(mean), rows.RowCount, useDrawStream);
        }
    }
}
