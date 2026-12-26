// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.CompilerServices;
using Axiotypic.Modeling;

namespace Axiotypic.Bayesian;

public sealed partial class Model
{
    /// <summary>Gets a construction scope over this graph with no name prefix.</summary>
    public ModelScope Root => new(this, string.Empty);

    /// <summary>Starts a named component on this graph.</summary>
    public ModelScope Scope(string segment) => Root.Scope(segment);
}

/// <summary>An immutable name prefix for composing declarations on one model in call order.</summary>
/// <remarks>All scopes share the model's name registry. Creating a child never changes its parent.</remarks>
public sealed partial class ModelScope
{
    private readonly Model _model;
    private readonly string _prefix;

    internal ModelScope(Model model, string prefix) => (_model, _prefix) = (model, prefix);

    /// <summary>Creates a child scope without registering any parameters.</summary>
    public ModelScope Scope(string segment) => new(_model, Qualify(segment) + ".");

    /// <summary>Declares unconstrained real coordinates in this scope. Supply their log density explicitly.</summary>
    // Preview F# would otherwise take an argument without a type for a dimension. The same overload of Model has no lower
    // priority, because C# calls such as model.Parameter("x", new("site", 2)) would then not compile.
    [OverloadResolutionPriority(-1)]
    public Expr Parameter(string name, Dimension? dimension = null) => _model.Parameter(Qualify(name), dimension);

    /// <summary>Adds one scalar log factor. It has no name, so the scope does not change it.</summary>
    /// <remarks>
    /// A model with such a factor cannot draw from its prior. Use <see cref="Functions.Sum"/> for vector contributions.
    /// </remarks>
    public void AddLogDensity(Expr factor) => _model.AddLogDensity(factor);

    /// <summary>Declares independent values in this scope with any continuous prior.</summary>
    public Expr Parameter(string name, RealDistribution prior, Dimension? dimension = null) =>
        _model.Parameter(Qualify(name), prior, dimension);

    /// <summary>Declares population coefficients in this scope.</summary>
    public CoefficientExpr Coefficients(string name, DesignSchema schema, Normal prior) =>
        _model.Coefficients(Qualify(name), schema, prior);

    /// <summary>Records an expression in this scope.</summary>
    public Expr Deterministic(string name, Expr value, Dimension? dimension = null) =>
        _model.Deterministic(Qualify(name), value, dimension);

    /// <summary>Declares a shared correlation matrix in this scope.</summary>
    public CorrelationExpr CorrelationMatrix(string name, int order, CorrelationPrior prior) =>
        _model.CorrelationMatrix(Qualify(name), order, prior);

    /// <summary>Declares a block of non-centered deviations in this scope.</summary>
    public GroupEffect GroupEffects(string name, VaryingBlock block, GaussianGroupPrior prior) =>
        _model.GroupEffects(Qualify(name), block, prior);

    /// <summary>Adds independent observations with any continuous distribution in this scope.</summary>
    /// <exception cref="ArgumentException">A value is not finite, or the distribution cannot give it.</exception>
    public void Observe(string name, RealDistribution likelihood, ReadOnlySpan<double> observed) =>
        _model.Observe(Qualify(name), likelihood, observed);

    /// <summary>Converts observations of any number type to doubles and adds them in this scope.</summary>
    /// <remarks>The conversion can round, for example a large <see cref="long"/> or a <see cref="decimal"/>.</remarks>
    /// <exception cref="ArgumentException">
    /// A value is missing, not finite or out of range for a double, or the distribution cannot give it.
    /// </exception>
    [OverloadResolutionPriority(-1)]
    public void Observe<T>(string name, RealDistribution likelihood, ReadOnlySpan<T> observed)
        where T : struct, INumberBase<T> =>
        _model.Observe(Qualify(name), likelihood, observed);

    /// <summary>Adds independent beta-binomial counts in this scope.</summary>
    public void Observe(string name, BetaBinomial likelihood, BinomialResponse counts) =>
        _model.Observe(Qualify(name), likelihood, counts);

    /// <summary>Adds independent binomial counts in this scope.</summary>
    public void Observe(string name, BinomialLikelihood likelihood, BinomialResponse counts) =>
        _model.Observe(Qualify(name), likelihood, counts);

    /// <summary>Adds a regression likelihood with optional hand-built deviations.</summary>
    public void Observe(string name, RegressionSpec spec, CoefficientExpr coefficients, Expr? standardDeviation = null,
        Expr? additionalPredictor = null) =>
        _model.Observe(Qualify(name), spec, coefficients, standardDeviation, additionalPredictor);

    /// <summary>Adds a likelihood for a specification with varying blocks.</summary>
    public void Observe(string name, RegressionSpec spec, CoefficientExpr coefficients,
        ReadOnlySpan<GroupEffect> varying, Expr? standardDeviation = null) =>
        _model.Observe(Qualify(name), spec, coefficients, varying, standardDeviation);

    /// <summary>Adds a Gaussian likelihood using a design and coefficients from the same schema.</summary>
    public void Observe(string name, DesignMatrix design, CoefficientExpr coefficients,
        ReadOnlySpan<double> observed, Expr standardDeviation) =>
        _model.Observe(Qualify(name), design, coefficients, observed, standardDeviation);

    /// <summary>Declares a scoped prediction that can simulate deviations for previously unseen groups.</summary>
    public void OutcomeWithNewGroups(string name, RegressionSpec spec, DesignMatrix rows, CoefficientExpr coefficients,
        ReadOnlySpan<PredictiveGroup> varying, Offset? offset = null, ReadOnlySpan<int> trials = default,
        Expr? standardDeviation = null) =>
        _model.OutcomeWithNewGroups(Qualify(name), spec, rows, coefficients, varying, offset, trials, standardDeviation);

    private string Qualify(string segment, [CallerArgumentExpression(nameof(segment))] string? parameter = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(segment, parameter);
        if (segment.Contains('.', StringComparison.Ordinal) || segment.Any(char.IsControl))
        {
            var shown = string.Concat(segment.Select(c => char.IsControl(c) ? '?' : c));
            throw new ArgumentException(
                $"Use a single name without dots or control characters. The full name is '{_prefix}{shown}'.", parameter);
        }

        return _prefix + segment;
    }
}
