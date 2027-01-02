// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.CompilerServices;
using Axiotypic.Statistics.GaussianProcesses;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>An immutable name prefix for composing declarations on one model in call order.</summary>
/// <remarks>
/// <para>
/// A scope lets two parts of a model use the same local name. For example, declaring
/// <c>rate</c> inside <c>model.Scope("north")</c> registers <c>north.rate</c>. Use that
/// full name to look up the draws. Both parts contribute to one joint fit.
/// </para>
/// All scopes share the model's name registry. Creating a child never changes its parent.</remarks>
public sealed partial class ModelScope
{
    private readonly Model _model;
    private readonly string _prefix;

    internal ModelScope(Model model, string prefix) => (_model, _prefix) = (model, prefix);

    /// <summary>Creates a child scope without registering any parameters.</summary>
    public ModelScope Scope(string segment) => new(_model, Qualify(segment) + ".");

    /// <summary>Identifies the rows of an observation named relative to this scope.</summary>
    public void IdentifyObservations(ObservationTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        _model.IdentifyObservations(new ObservationTarget(Qualify(target.Name), target));
    }

    /// <summary>Declares real values with a flat prior. A free parameter prevents prior sampling.</summary>
    public Expr FreeParameter(string name, Dimension? dimension = null) =>
        _model.FreeParameter(Qualify(name), dimension);

    /// <summary>Adds one scalar log factor to the shared model. A custom factor prevents prior sampling.</summary>
    public void AddLogDensity(Expr factor) => _model.AddLogDensity(factor);

    /// <summary>Declares values in this scope, independent given the inputs of their continuous prior.</summary>
#pragma warning disable RS0027 // The overload with coordinates requires all four arguments, so no existing call can select it.
    public Expr Parameter(string name, RealDistribution prior, Dimension? dimension = null) =>
#pragma warning restore RS0027
        _model.Parameter(Qualify(name), prior, dimension);

    /// <summary>Declares values in this scope, independent given the prior inputs, and chooses what the sampler moves.</summary>
    /// <inheritdoc cref="Model.Parameter(string, RealDistribution, Dimension?, ParameterCoordinates)"
    ///   path="/param|/returns|/remarks|/exception"/>
    public Expr Parameter(string name, RealDistribution prior, Dimension? dimension, ParameterCoordinates coordinates) =>
        _model.Parameter(Qualify(name), prior, dimension, coordinates);

    /// <summary>Declares one value per group in this scope, independent given the prior inputs.</summary>
    /// <inheritdoc cref="Model.ParameterBy(string, RealDistribution, GroupIndex)" path="/param|/returns|/remarks|/exception"/>
    public Expr ParameterBy(string name, RealDistribution prior, GroupIndex groups) =>
        _model.ParameterBy(Qualify(name), prior, groups);

    /// <summary>Declares one value per group in this scope, and chooses what the sampler moves.</summary>
    /// <inheritdoc cref="Model.ParameterBy(string, RealDistribution, GroupIndex, ParameterCoordinates)"
    ///   path="/param|/returns|/remarks|/exception"/>
    public Expr ParameterBy(string name, RealDistribution prior, GroupIndex groups, ParameterCoordinates coordinates) =>
        _model.ParameterBy(Qualify(name), prior, groups, coordinates);

    /// <inheritdoc cref="Model.ProportionsBy"/>
    public GroupedProportions ProportionsBy(string name, Dirichlet prior, GroupIndex groups, Dimension? dimension = null) =>
        _model.ProportionsBy(Qualify(name), prior, groups, dimension);

    /// <inheritdoc cref="Model.Proportions"/>
    public Expr Proportions(string name, Dirichlet prior, Dimension? dimension = null) =>
        _model.Proportions(Qualify(name), prior, dimension);

    /// <summary>Declares one coefficient for each column of a design in this scope, with any continuous prior.</summary>
    public CoefficientExpr Coefficients(string name, DesignSchema schema, RealDistribution prior) =>
        _model.Coefficients(Qualify(name), schema, prior);

    /// <summary>Declares one coefficient for each column of a design in this scope, and chooses what the sampler moves.</summary>
    /// <inheritdoc cref="Model.Coefficients(string, DesignSchema, RealDistribution, ParameterCoordinates)"
    ///   path="/param|/returns|/remarks|/exception"/>
    public CoefficientExpr Coefficients(string name, DesignSchema schema, RealDistribution prior,
        ParameterCoordinates coordinates) =>
        _model.Coefficients(Qualify(name), schema, prior, coordinates);

    /// <summary>Declares the coefficients of a design in this scope from priors for the probabilities at a few profiles.</summary>
    /// <inheritdoc cref="Model.Coefficients(string, InducedPrior)" path="/param|/returns|/remarks|/exception"/>
    public CoefficientExpr Coefficients(string name, InducedPrior prior) => _model.Coefficients(Qualify(name), prior);

    /// <inheritdoc cref="Model.CoefficientsByColumn"/>
    public CoefficientExpr CoefficientsByColumn(string name, DesignSchema schema,
        ReadOnlySpan<(DesignColumn Column, RealDistribution Prior)> priors, RealDistribution? defaultPrior = null) =>
        _model.CoefficientsByColumn(Qualify(name), schema, priors, defaultPrior);

    /// <summary>Records an expression in this scope.</summary>
    public Expr Deterministic(string name, Expr value, Dimension? dimension = null) =>
        _model.Deterministic(Qualify(name), value, dimension);

    /// <summary>Declares a shared correlation matrix in this scope.</summary>
    public CorrelationExpr CorrelationMatrix(string name, int order, CorrelationPrior prior) =>
        _model.CorrelationMatrix(Qualify(name), order, prior);

    /// <summary>Declares increasing thresholds between ordered answers in this scope.</summary>
    /// <inheritdoc cref="Model.Thresholds" path="/param|/returns|/remarks|/exception"/>
    public ThresholdsExpr Thresholds(string name, IReadOnlyList<string> labels, RealDistribution first,
        RealDistribution? gaps = null, GroupIndex? groups = null) =>
        _model.Thresholds(Qualify(name), labels, first, gaps, groups);

    /// <summary>Declares a block of non-centered deviations in this scope.</summary>
    public GroupEffect GroupEffects(string name, VaryingBlock block, GaussianGroupPrior prior) =>
        _model.GroupEffects(Qualify(name), block, prior);

    /// <inheritdoc cref="Model.GroupEffects(string, VaryingBlock, GaussianGroupPrior, CoefficientExpr, GroupCoordinates)"/>
    public GroupEffect GroupEffects(string name, VaryingBlock block, GaussianGroupPrior prior, CoefficientExpr coefficients,
        GroupCoordinates coordinates) =>
        _model.GroupEffects(Qualify(name), block, prior, coefficients, coordinates);

    /// <summary>Declares one effect per group in this scope, with all the effects adding up to zero.</summary>
    /// <inheritdoc cref="Model.ZeroSumEffects(string, DistributionInput, Dimension)"
    ///   path="/param|/returns|/remarks|/exception"/>
    public Expr ZeroSumEffects(string name, DistributionInput scale, Dimension dimension) =>
        _model.ZeroSumEffects(Qualify(name), scale, dimension);

    /// <summary>
    /// Declares one effect per group in this scope, with all the effects adding up to zero, and chooses what the sampler
    /// moves.
    /// </summary>
    /// <inheritdoc cref="Model.ZeroSumEffects(string, DistributionInput, Dimension, ZeroSumCoordinates)"
    ///   path="/param|/returns|/remarks|/exception"/>
    public Expr ZeroSumEffects(string name, DistributionInput scale, Dimension dimension, ZeroSumCoordinates coordinates) =>
        _model.ZeroSumEffects(Qualify(name), scale, dimension, coordinates);

    /// <summary>
    /// Declares one effect for each cell of a table in this scope. Every row and every column of the table adds up to zero.
    /// </summary>
    /// <inheritdoc cref="Model.ZeroSumTable(string, DistributionInput, Dimension, Dimension)"
    ///   path="/param|/returns|/remarks|/exception"/>
    public ZeroSumEffectTable ZeroSumTable(string name, DistributionInput scale, Dimension rows, Dimension columns) =>
        _model.ZeroSumTable(Qualify(name), scale, rows, columns);

    /// <summary>
    /// Declares a table in this scope with one effect per cell, whose rows and columns add up to zero, and chooses what the
    /// sampler moves.
    /// </summary>
    /// <inheritdoc cref="Model.ZeroSumTable(string, DistributionInput, Dimension, Dimension, ZeroSumCoordinates)"
    ///   path="/param|/returns|/remarks|/exception"/>
    public ZeroSumEffectTable ZeroSumTable(string name, DistributionInput scale, Dimension rows, Dimension columns,
        ZeroSumCoordinates coordinates) =>
        _model.ZeroSumTable(Qualify(name), scale, rows, columns, coordinates);

    /// <summary>Adds independent observations with any continuous distribution in this scope.</summary>
    /// <exception cref="ArgumentException">A value is not finite, or the distribution cannot give it.</exception>
    public void Observe(string name, RealDistribution distribution, ReadOnlySpan<double> observed) =>
        _model.Observe(Qualify(name), distribution, observed);

    /// <inheritdoc cref="Model.Observe(string, RealDistribution, ReadOnlySpan{ValueRange})"/>
    [OverloadResolutionPriority(-1)]
    public void Observe(string name, RealDistribution distribution, ReadOnlySpan<ValueRange> observed) =>
        _model.Observe(Qualify(name), distribution, observed);

    /// <inheritdoc cref="Model.ObserveLogLikelihoods"/>
    public void ObserveLogLikelihoods(string name, Expr logLikelihoods, LikelihoodKind kind, ReadOnlySpan<double> observed,
        ReadOnlySpan<int> trials = default) =>
        _model.ObserveLogLikelihoods(Qualify(name), logLikelihoods, kind, observed, trials);

    /// <summary>Converts observations of any number type to doubles and adds them in this scope.</summary>
    /// <remarks>The conversion can round, for example a large <see cref="long"/> or a <see cref="decimal"/>.</remarks>
    /// <exception cref="ArgumentException">
    /// A value is missing, not finite or out of range for a double, or the distribution cannot give it.
    /// </exception>
    [OverloadResolutionPriority(-1)]
    public void Observe<T>(string name, RealDistribution distribution, ReadOnlySpan<T> observed)
        where T : struct, INumberBase<T> =>
        _model.Observe(Qualify(name), distribution, observed);

    /// <summary>Adds independent counts of successes in known trials in this scope.</summary>
    /// <exception cref="ArgumentException">A count or its number of trials is missing.</exception>
    public void Observe(string name, SuccessDistribution distribution, BinomialResponse counts) =>
        _model.Observe(Qualify(name), distribution, counts);

    /// <inheritdoc cref="Model.Observe(string, Multinomial, MultinomialResponse)"/>
    public void Observe(string name, Multinomial distribution, MultinomialResponse counts) =>
        _model.Observe(Qualify(name), distribution, counts);

    /// <summary>Adds a log probability for each row of category counts.</summary>
    public void Observe(string name, DirichletMultinomial distribution, MultinomialResponse counts) =>
        _model.Observe(Qualify(name), distribution, counts);

    /// <inheritdoc cref="Model.Observe(string, Categorical, UnorderedAnswers)"/>
    public void Observe(string name, Categorical distribution, UnorderedAnswers answers) =>
        _model.Observe(Qualify(name), distribution, answers);

    /// <inheritdoc cref="Model.Observe(string, Categorical, IReadOnlyList{string}, MultinomialResponse)"/>
    public void Observe(string name, Categorical distribution, IReadOnlyList<string> labels, MultinomialResponse counts) =>
        _model.Observe(Qualify(name), distribution, labels, counts);

    /// <summary>Adds independent counts with no known upper limit in this scope.</summary>
    /// <exception cref="ArgumentException">A count is missing.</exception>
    public void Observe(string name, CountDistribution distribution, PoissonResponse counts) =>
        _model.Observe(Qualify(name), distribution, counts);

    /// <inheritdoc cref="Model.Observe(string, CountDistribution, ReadOnlySpan{CountRange})"/>
    [OverloadResolutionPriority(-1)]
    public void Observe(string name, CountDistribution distribution, ReadOnlySpan<CountRange> counts) =>
        _model.Observe(Qualify(name), distribution, counts);

    /// <summary>Adds one log probability per row of ordered answers in this scope.</summary>
    /// <inheritdoc cref="Model.Observe(string, OrderedLogistic, OrderedAnswers)" path="/remarks|/exception"/>
    public void Observe(string name, OrderedLogistic distribution, OrderedAnswers answers) =>
        _model.Observe(Qualify(name), distribution, answers);

    /// <summary>Adds the likelihood of a regression in this scope.</summary>
    /// <param name="name">The name of the observations.</param>
    /// <param name="spec">The design, response, link and offset.</param>
    /// <param name="coefficients">The coefficients of the design.</param>
    /// <param name="standardDeviation">The standard deviation of Gaussian observations. Omit it for counts.</param>
    /// <param name="additionalPredictor">
    /// Deviations of your own to add to the linear predictor, common to all rows or with one value per row.
    /// </param>
    /// <param name="varying">One group effect for each varying block of the specification, in the same order.</param>
    /// <exception cref="ArgumentNullException">Gaussian observations have no standard deviation.</exception>
    public void Observe(string name, RegressionSpec spec, CoefficientExpr coefficients, Expr? standardDeviation = null,
        Expr? additionalPredictor = null, IReadOnlyList<GroupEffect>? varying = null) =>
        _model.Observe(Qualify(name), spec, coefficients, standardDeviation, additionalPredictor, varying);

    /// <summary>Adds the likelihood of a regression in this scope, with its optional inputs in one object.</summary>
    /// <inheritdoc cref="Model.ObserveWithOptions" path="/param|/remarks|/exception"/>
    public void ObserveWithOptions(string name, RegressionSpec spec, CoefficientExpr coefficients,
        RegressionObservationOptions options) =>
        _model.ObserveWithOptions(Qualify(name), spec, coefficients, options);

    /// <summary>Declares continuous prediction rows in this scope without adding evidence.</summary>
    public void Outcome(string name, RealDistribution distribution, int count) =>
        _model.Outcome(Qualify(name), distribution, count);

    /// <summary>Declares a prediction of successes in this scope. Each row can have zero or more trials.</summary>
    public void Outcome(string name, SuccessDistribution distribution, ReadOnlySpan<int> trials) =>
        _model.Outcome(Qualify(name), distribution, trials);

    /// <inheritdoc cref="Model.Outcome(string, Multinomial, ReadOnlySpan{int})"/>
    public void Outcome(string name, Multinomial distribution, ReadOnlySpan<int> trials) =>
        _model.Outcome(Qualify(name), distribution, trials);

    /// <summary>Copies the trial totals for future rows of category counts. Predictions list cells in row order.</summary>
    public void Outcome(string name, DirichletMultinomial distribution, ReadOnlySpan<int> trials) =>
        _model.Outcome(Qualify(name), distribution, trials);

    /// <inheritdoc cref="Model.Outcome(string, Categorical, IReadOnlyList{string}, int)"/>
    public void Outcome(string name, Categorical distribution, IReadOnlyList<string> labels, int count) =>
        _model.Outcome(Qualify(name), distribution, labels, count);

    /// <inheritdoc cref="Model.Outcome(string, Categorical, IReadOnlyList{string}, ReadOnlySpan{int})"/>
    public void Outcome(string name, Categorical distribution, IReadOnlyList<string> labels, ReadOnlySpan<int> trials) =>
        _model.Outcome(Qualify(name), distribution, labels, trials);

    /// <summary>Declares prediction rows for counts with no known upper limit in this scope.</summary>
    public void Outcome(string name, CountDistribution distribution, int count) =>
        _model.Outcome(Qualify(name), distribution, count);

    /// <summary>Declares future ordered answers in this scope without adding evidence.</summary>
    /// <inheritdoc cref="Model.Outcome(string, OrderedLogistic, int)" path="/param|/remarks|/exception"/>
    public void Outcome(string name, OrderedLogistic distribution, int count) =>
        _model.Outcome(Qualify(name), distribution, count);

    /// <summary>Declares regression predictions for new rows in this scope without adding evidence.</summary>
    /// <remarks>
    /// Supply new offsets when the specification has them, trials for binomial rows and a standard deviation for
    /// Gaussian rows. Map each group effect to the new rows with <see cref="GroupEffect.ForRows"/>.
    /// </remarks>
    public void Outcome(string name, RegressionSpec spec, DesignMatrix rows, CoefficientExpr coefficients,
        Offset? offset = null, ReadOnlySpan<int> trials = default, Expr? standardDeviation = null,
        Expr? additionalPredictor = null, IReadOnlyList<GroupEffect>? varying = null) =>
        _model.Outcome(Qualify(name), spec, rows, coefficients, offset, trials, standardDeviation,
            additionalPredictor, varying);

    /// <summary>Declares regression predictions for new rows in this scope, with their optional inputs in one object.</summary>
    /// <inheritdoc cref="Model.OutcomeWithOptions" path="/param|/remarks|/exception"/>
    public void OutcomeWithOptions(string name, RegressionSpec spec, DesignMatrix rows, CoefficientExpr coefficients,
        RegressionOutcomeOptions options) =>
        _model.OutcomeWithOptions(Qualify(name), spec, rows, coefficients, options);

    /// <summary>Declares a scoped prediction that can simulate deviations for previously unseen groups.</summary>
    public void OutcomeWithNewGroups(string name, RegressionSpec spec, DesignMatrix rows, CoefficientExpr coefficients,
        ReadOnlySpan<PredictiveGroup> varying, Offset? offset = null, ReadOnlySpan<int> trials = default,
        Expr? standardDeviation = null) =>
        _model.OutcomeWithNewGroups(Qualify(name), spec, rows, coefficients, varying, offset, trials, standardDeviation);

    /// <summary>Declares an exact latent curve in this scope, with one value per distinct input.</summary>
    /// <remarks>The model saves the curve under its qualified name and its coordinates under that name plus .z.</remarks>
    public GaussianProcess GaussianProcess(string name, ReadOnlySpan<double> inputs, Expr lengthScale, Expr variance,
        GaussianProcessKernel kernel = GaussianProcessKernel.SquaredExponential, double jitter = 0) =>
        _model.GaussianProcess(Qualify(name), inputs, lengthScale, variance, kernel, jitter);

    /// <summary>Integrates out a Gaussian process and registers its joint likelihood in this scope.</summary>
    /// <remarks>Noise is an observation variance. Jitter adjusts only the training covariance.</remarks>
    public void ObserveGaussianProcess(string name, ReadOnlySpan<double> inputs, ReadOnlySpan<double> observed,
        Expr lengthScale, Expr variance, Expr noiseVariance, Expr? mean = null,
        GaussianProcessKernel kernel = GaussianProcessKernel.SquaredExponential, double jitter = 0) =>
        _model.ObserveGaussianProcess(Qualify(name), inputs, observed, lengthScale, variance, noiseVariance,
            mean, kernel, jitter);

    private string Qualify(string segment, [CallerArgumentExpression(nameof(segment))] string? parameterName = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(segment, parameterName);
        if (segment.Contains('.', StringComparison.Ordinal) || segment.Any(char.IsControl))
        {
            throw new ArgumentException("Use a single name without dots or control characters.", parameterName);
        }

        return _prefix + segment;
    }
}
