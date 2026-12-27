// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Bayesian;

/// <summary>Log prior densities on the declared scales, without sampler Jacobians.</summary>
public sealed class LogPriorDraws
{
    private readonly Dictionary<string, double[]> _values;
    private readonly double[] _total;

    internal LogPriorDraws(Posterior source, string[] names, double[][] values, double[] total)
    {
        Source = source;
        Names = Array.AsReadOnly(names);
        _values = new(StringComparer.Ordinal);
        for (var i = 0; i < names.Length; i++)
        {
            _values.Add(names[i], values[i]);
        }

        _total = total;
    }

    /// <summary>Gets the posterior whose draw order the densities follow.</summary>
    public Posterior Source { get; }

    /// <summary>Gets the parameter names in declaration order. An LKJ prior uses the correlation matrix name.</summary>
    public IReadOnlyList<string> Names { get; }

    /// <summary>Borrows the sum over all priors in [chain, draw] order. A flat prior adds zero.</summary>
    public ReadOnlyTensorSpan<double> Total => new(_total, [Source.Chains, Source.Draws]);

    /// <summary>Borrows one conditional log density per [chain, draw], summed over the elements of the parameter.</summary>
    /// <exception cref="KeyNotFoundException">The name is absent from <see cref="Names"/>.</exception>
    public ReadOnlyTensorSpan<double> this[string name] => new(_values[name], [Source.Chains, Source.Draws]);
}

public sealed partial class Model
{
    /// <inheritdoc cref="CompiledModel.LogPrior"/>
    public LogPriorDraws LogPrior(Posterior source, CancellationToken cancellationToken = default) =>
        Compile().LogPrior(source, cancellationToken);

    /// <inheritdoc cref="CompiledModel.Sensitivity"/>
    public SensitivityResult Sensitivity(Posterior source, IReadOnlyList<string>? priorNames = null,
        CancellationToken cancellationToken = default) => Compile().Sensitivity(source, priorNames, cancellationToken);
}

public sealed partial class CompiledModel
{
    /// <summary>Evaluates every log prior at each joint draw, on the scale of the declared value.</summary>
    /// <remarks>Includes normalizing constants. A free parameter contributes zero.</remarks>
    /// <exception cref="ArgumentException">The posterior is from a different density or omits a parameter.</exception>
    /// <exception cref="InvalidOperationException">The fit was reloaded or has an unclassified custom factor.</exception>
    /// <exception cref="ArithmeticException">A log density or sum is not finite.</exception>
    public LogPriorDraws LogPrior(Posterior source, CancellationToken cancellationToken = default)
    {
        var factors = PriorFactors(source, null, cancellationToken);
        var inputs = Bind(source, cancellationToken);
        var count = checked(source.Chains * source.Draws);
        var values = Array.ConvertAll(factors, _ => new double[count]);
        var total = new double[count];
        var sum = new CompensatedSum();
        EvaluateTerms(source, inputs, factors, (index, i, terms) =>
        {
            values[i][index] = terms[0];
            sum.Add(terms[0]);
            if (i == factors.Length - 1)
            {
                total[index] = CheckedTotal(sum, index, source.Draws);
                sum = default;
            }
        }, cancellationToken);
        return new LogPriorDraws(source, Array.ConvertAll(factors, f => f.Name), values, total);
    }

    /// <summary>Measures how each marginal posterior changes when the prior or likelihood is raised to 0.99 and 1.01.</summary>
    /// <param name="source">Original posterior draws retaining every parameter of this density.</param>
    /// <param name="priorNames">
    /// Names from <see cref="LogPriorDraws.Names"/> to scale together, or null for all. The list is read during the call.
    /// The likelihood always includes all observations.
    /// </param>
    /// <param name="cancellationToken">Cancels evaluation or reweighting.</param>
    /// <exception cref="ArgumentException">
    /// The posterior does not match or omits a parameter, or the selection is empty, repeats a name or names no such prior.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The fit was reloaded, has an unclassified custom factor or has no observations.
    /// </exception>
    /// <exception cref="ArithmeticException">A log density or sum is not finite.</exception>
    public SensitivityResult Sensitivity(Posterior source, IReadOnlyList<string>? priorNames = null,
        CancellationToken cancellationToken = default)
    {
        var priors = PriorFactors(source, priorNames, cancellationToken);
        if (_observations.Length == 0)
        {
            throw new InvalidOperationException("Sensitivity needs an observed likelihood. Declare it with Observe.");
        }

        var inputs = Bind(source, cancellationToken);
        var prior = new double[checked(source.Chains * source.Draws)];
        var likelihood = new double[prior.Length];
        var observations = Array.ConvertAll(_observations, o => (o.Name, o.Terms));
        // Stream the pointwise terms into two totals. No draw-by-observation tensor is needed.
        var sum = new CompensatedSum();
        EvaluateTerms(source, inputs, [.. priors, .. observations], (index, i, terms) =>
        {
            foreach (var term in terms)
            {
                sum.Add(term);
            }

            if (i == priors.Length - 1 || i == priors.Length + observations.Length - 1)
            {
                var totals = i < priors.Length ? prior : likelihood;
                totals[index] = CheckedTotal(sum, index, source.Draws);
                sum = default;
            }
        }, cancellationToken);
        return new SensitivityResult(source, Array.ConvertAll(priors, f => f.Name), prior, likelihood, cancellationToken);
    }

    private static double CheckedTotal(CompensatedSum sum, int index, int draws) => double.IsFinite(sum.Value)
        ? sum.Value
        : throw new ArithmeticException($"Invalid log density at chain {index / draws}, draw {index % draws}.");

    private (string Name, Expr Terms)[] PriorFactors(Posterior source, IReadOnlyList<string>? priorNames,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(source);
        token.ThrowIfCancellationRequested();
        if (source.DensityId is null)
        {
            throw new InvalidOperationException("Use the original fit. Saved draws do not retain the prior or model data.");
        }

        CheckDensity(source);
        if (_priors is null)
        {
            throw new InvalidOperationException("AddLogDensity does not say whether its factor belongs to the prior " +
                "or the likelihood. Declare priors with Parameter and likelihoods with Observe.");
        }

        HashSet<string>? selected = null;
        if (priorNames is not null)
        {
            selected = new(StringComparer.Ordinal);
            foreach (var name in priorNames)
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(name, nameof(priorNames));
                if (!selected.Add(name))
                {
                    throw new ArgumentException($"Repeated prior '{name}'.", nameof(priorNames));
                }
            }

            if (selected.Count == 0)
            {
                throw new ArgumentException("Select at least one prior.", nameof(priorNames));
            }
        }

        var factors = new List<(string, Expr)>();
        for (var i = 0; i < _priors.Length; i++)
        {
            var name = _priors[i].CorrelationName ?? Parameters[i].Name;
            if (selected is null || selected.Remove(name))
            {
                factors.Add((name, _priors[i].Density ?? Expr.Constant(0)));
            }
        }

        if (selected is { Count: > 0 })
        {
            throw new ArgumentException($"No prior named '{selected.First()}'.", nameof(priorNames));
        }

        return [.. factors];
    }
}
