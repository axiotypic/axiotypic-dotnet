// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>How to draw the rows of a response.</summary>
/// <remarks>
/// Category counts use one output per cell. Individual answers have one simulated
/// value per row, and one probability per answer in place of a mean.
/// </remarks>
internal sealed record OutcomeSpec(string Name, int Length, Expr? Mean, bool UseDrawStream = false, Expr? ProcessTerms = null,
    RealDistribution? Distribution = null, SuccessDistribution? Successes = null, int[]? Trials = null,
    CountDistribution? Counts = null, DirichletMultinomial? Categories = null, MultivariateNormal? Multivariate = null,
    bool ScoresOnly = false, Offset? Offset = null, Multinomial? Multinomial = null, OrderedLogistic? Answers = null,
    Categorical? Categorical = null, string[]? Labels = null)
{
    /// <summary>Gets the inputs of the distribution, in its own order, for the rows of this response.</summary>
    internal Expr[] Inputs { get; private init; } = Distribution?.Inputs ?? Successes?.Inputs ?? Counts?.Inputs
        ?? Categories?.Inputs ?? Answers?.Inputs ?? Categorical?.Inputs ?? [];

    internal string[]? AnswerLabels => Answers?.Thresholds.LabelArray ?? Labels;

    // An observation with several values has one cell for each.
    private int Columns => Categories?.Inputs.Length ?? Multinomial?.Categories ?? Multivariate?.Columns
        ?? CountLabels?.Length ?? 1;

    private string[]? CountLabels => Trials is null ? null : Labels;

    internal Dimension Dimension => Columns == 1 ? new("observation", Length)
        : new("cell", Length) { RowLength = Columns, CellNames = CountLabels };

    /// <summary>
    /// Keeps some rows of a response that has one value per row. The distribution itself still has the inputs of every row,
    /// except for ordered answers. A truncated distribution has the limits of the rows that stay.
    /// </summary>
    internal OutcomeSpec ForRows(int[] rows)
    {
        // The thresholds between ordered answers are an input too, but they have no values of their own for each row.
        var answers = Answers?.ForRows(rows);
        return this with
        {
            Length = rows.Length,
            Mean = Mean is null ? null : SelectedRows.Take(Mean, rows),
            Distribution = Distribution is Truncated truncated ? truncated.Select(rows) : Distribution,
            Inputs = answers?.Inputs ?? Array.ConvertAll(Inputs, input => SelectedRows.Take(input, rows)),
            Trials = Trials is null ? null : SelectedRows.Take(Trials, rows),
            Offset = Offset?.SelectRows(rows),
            Answers = answers,
        };
    }

    /// <summary>Gets the dimension of simulated values or, if not simulated, of expected responses.</summary>
    internal Dimension DimensionOf(bool simulated) => simulated || Trials is not null || AnswerLabels is not { } labels ? Dimension
        : new("cell", checked(Length * labels.Length))
        {
            RowLength = labels.Length,
            CellNames = labels,
        };
}

public sealed partial class Model
{
    /// <summary>Draws parameter values from the prior, ignoring the observations.</summary>
    /// <remarks>
    /// Each draw follows declaration order so a later parameter can depend on earlier ones. Use
    /// <see cref="Simulate"/> on these draws to check what data the model predicts before fitting.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The draw count is less than one.</exception>
    /// <exception cref="InvalidOperationException">
    /// A parameter lacks a prior or draw function, or the model includes an unclassified log factor.
    /// </exception>
    public PriorDraws SamplePrior(int draws, ulong seed, CancellationToken cancellationToken = default)
        => Compile().SamplePrior(draws, seed, cancellationToken);

    /// <summary>Returns named calculations and the mean response at each joint parameter draw.</summary>
    /// <remarks>
    /// For a binomial row with n trials and success probability p, the expected count n p can be fractional.
    /// It varies across draws because p is uncertain. <see cref="Simulate"/> also includes variation in the
    /// outcome at a fixed p.
    /// </remarks>
    /// <example>
    /// Compare the expected number of hits with a simulated count in ten future trials. Both have mean 7
    /// under this prior, but only the simulated counts are restricted to whole numbers.
    /// <code language="csharp">
    /// using Axiotypic.Statistics.Bayesian;
    /// var model = new Model();
    /// var p = model.Parameter("p", new Beta(7, 3));
    /// model.Outcome("hits", new Binomial(p), trials: [10]);
    /// var prior = model.SamplePrior(2000, 42);
    /// var expected = model.PredictExpectedResponse(prior)["hits"];
    /// var simulated = model.Simulate(prior, 43)["hits"];
    /// System.Console.WriteLine(expected.Summary().StandardDeviation);
    /// System.Console.WriteLine(simulated.Summary().StandardDeviation);
    /// </code>
    /// <code language="fsharp">
    /// open System
    /// open Axiotypic.Statistics.Bayesian
    ///
    /// let model = Model()
    /// let p = model.Parameter("p", Beta(7., 3.))
    /// model.Outcome("hits", Binomial(p), ReadOnlySpan [| 10 |])
    /// let prior = model.SamplePrior(2000, 42UL)
    /// let expected = model.PredictExpectedResponse(prior).["hits"]
    /// let simulated = model.Simulate(prior, 43UL).["hits"]
    /// printfn "%g" (expected.Summary().StandardDeviation)
    /// printfn "%g" (simulated.Summary().StandardDeviation)
    /// </code>
    /// </example>
    /// <exception cref="ArgumentException">
    /// The draws do not match the model, or the original in-memory fit belongs to a different density.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// There is nothing to predict, a mean function is missing or a new group needs a seed.
    /// For new groups use <see cref="PredictExpectedResponseWithNewGroups"/>.
    /// </exception>
    /// <exception cref="ArithmeticException">A draw gives invalid inputs or an undefined or nonfinite mean.</exception>
    public Predictions PredictExpectedResponse(ParameterDraws source, CancellationToken cancellationToken = default)
        => Compile().PredictExpectedResponse(source, cancellationToken);

    /// <summary>Replicates observations and future outcomes once per joint parameter draw.</summary>
    /// <remarks>Each simulated response uses the parameter values at the matching chain and draw index.</remarks>
    /// <exception cref="ArgumentException">
    /// The draws do not match the model, or the original in-memory fit belongs to a different density.
    /// </exception>
    /// <exception cref="InvalidOperationException">There is nothing to simulate or a draw function is missing.</exception>
    /// <exception cref="ArithmeticException">A draw gives invalid inputs or a nonfinite simulated value.</exception>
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
    /// <param name="trials">The number of trials in each row, which can be zero. The model copies the counts.</param>
    public void Outcome(string name, SuccessDistribution distribution, ReadOnlySpan<int> trials)
    {
        ArgumentNullException.ThrowIfNull(distribution);
        CheckTrials(trials);
        distribution.Validate(_owner, trials.Length, nameof(distribution));
        SuccessOutcome(name, distribution, trials, useDrawStream: false);
    }

    /// <summary>Declares future multinomial counts and copies the trial total for each row.</summary>
    /// <remarks>Predictions list all categories of the first row in order, then those of the next row.</remarks>
    /// <exception cref="ArgumentNullException">The distribution is null.</exception>
    /// <exception cref="ArgumentException">
    /// The name is blank or in use, no totals were supplied, a total is negative or the probabilities refer to another model.
    /// </exception>
    public void Outcome(string name, Multinomial distribution, ReadOnlySpan<int> trials)
    {
        ArgumentNullException.ThrowIfNull(distribution);
        CheckTrials(trials);
        distribution.Validate(_owner, trials.Length, nameof(distribution));
        MultinomialOutcome(name, distribution, trials.ToArray());
    }

    private void MultinomialOutcome(string name, Multinomial distribution, int[] trials)
    {
        var length = checked(trials.Length * distribution.Categories);
        Reserve(name);
        _outcomes.Add(new(name, length, null, Trials: trials, Multinomial: distribution));
    }

    /// <summary>Declares future counts divided among categories, without adding evidence.</summary>
    /// <param name="name">The name of the outcome.</param>
    /// <param name="distribution">One shape per category, each common to all rows or with one value per row.</param>
    /// <param name="trials">The total for each row, which can be zero. The model copies the totals.</param>
    /// <remarks>Predictions list all categories of the first row in shape order, then those of the next row.</remarks>
    /// <exception cref="ArgumentException">
    /// The name is blank or in use, there are no rows, a total is negative or a shape does not fit the model or rows.
    /// </exception>
    public void Outcome(string name, DirichletMultinomial distribution, ReadOnlySpan<int> trials)
    {
        ArgumentNullException.ThrowIfNull(distribution);
        CheckTrials(trials);
        distribution.Validate(_owner, trials.Length, nameof(distribution));
        CategoryOutcome(name, distribution, trials.ToArray());
    }

    private void CategoryOutcome(string name, DirichletMultinomial distribution, int[] trials)
    {
        var length = checked(trials.Length * distribution.Inputs.Length);
        Reserve(name);
        _outcomes.Add(new(name, length, null, Trials: trials, Categories: distribution));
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

    /// <summary>Declares future ordered answers, without adding evidence to the model.</summary>
    /// <param name="name">The name of the outcome.</param>
    /// <param name="distribution">The distribution. The predictor is common to all rows or has one value per row.</param>
    /// <param name="count">The positive number of rows.</param>
    /// <remarks>
    /// <see cref="PredictExpectedResponse"/> gives the probability of every answer in the first row, from the lowest to the
    /// highest, then those of the next row. <see cref="Simulate"/> gives one position per row in the list of labels, where
    /// 0 is the lowest answer.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The distribution is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The number of rows is not positive.</exception>
    /// <exception cref="ArgumentException">
    /// The name is blank or in use, or the distribution does not fit the rows or this model.
    /// </exception>
    public void Outcome(string name, OrderedLogistic distribution, int count)
    {
        ArgumentNullException.ThrowIfNull(distribution);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        distribution.Validate(_owner, count, nameof(distribution));
        AnswerOutcome(name, distribution, count);
    }

    private void AnswerOutcome(string name, OrderedLogistic distribution, int count)
    {
        Reserve(name);
        _outcomes.Add(new(name, count, null, Answers: distribution));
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
            [.. varying ?? []], RegressionNames.Arguments);

    internal void RegressionOutcome(string name, RegressionSpec spec, DesignMatrix rows, CoefficientExpr coefficients,
        Offset? offset, ReadOnlySpan<int> trials, Expr? standardDeviation, Expr? additionalPredictor,
        ReadOnlySpan<GroupEffect> varying, RegressionNames names, bool useDrawStream = false)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(coefficients);
        if (coefficients.Values.Owner != _owner)
        {
            throw new ArgumentException("Use coefficients from this model.", nameof(coefficients));
        }

        var mean = spec.Mean(rows, coefficients, offset, additionalPredictor, varying, names);
        if (spec.Response is BinomialResponse)
        {
            if (trials.Length != rows.RowCount || trials.ContainsAnyExceptInRange(0, int.MaxValue))
            {
                throw new ArgumentException("Supply one trial count, of zero or more, per prediction row.", names.Trials);
            }
        }
        else if (!trials.IsEmpty)
        {
            throw new ArgumentException("Only binomial outcomes use trial counts.", names.Trials);
        }

        if (spec.Response is GaussianResponse)
        {
            CheckScale(standardDeviation, names.StandardDeviation);
            ContinuousOutcome(name, RegressionResponse(mean, standardDeviation, rows.RowCount, names.StandardDeviation),
                rows.RowCount, useDrawStream);
        }
        else if (standardDeviation is not null)
        {
            throw new ArgumentException("Only Gaussian outcomes use a standard deviation.", names.StandardDeviation);
        }
        else if (spec.Response is BinomialResponse)
        {
            SuccessOutcome(name, new Binomial(mean), trials, useDrawStream);
        }
        else
        {
            CountOutcome(name, new Poisson(mean), rows.RowCount, useDrawStream);
        }

        _outcomes[^1] = _outcomes[^1] with { Offset = offset };
    }
}
