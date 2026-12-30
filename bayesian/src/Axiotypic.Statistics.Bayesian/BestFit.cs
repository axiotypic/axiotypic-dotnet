// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The parameter values that make the observed data most probable. They are also called maximum likelihood estimates.</summary>
/// <remarks>
/// These are single values and not draws from a posterior, so no method that summarizes draws accepts them. Priors have no
/// effect on them, except that each prior sets the range of its parameter.
/// </remarks>
public sealed class BestFit
{
    private readonly Dictionary<string, BestFitEstimate> _byName = new(StringComparer.Ordinal);

    internal BestFit(BestFitEstimate[] estimates, int parameterCount, double logLikelihood, int searches, int searchesThatAgree)
    {
        Estimates = Array.AsReadOnly(estimates);
        ParameterCount = parameterCount;
        LogLikelihood = logLikelihood;
        Searches = searches;
        SearchesThatAgree = searchesThatAgree;
        foreach (var estimate in estimates)
        {
            // A caller can name one parameter "a[0]" and the first element of another "a".
            _byName.TryAdd(estimate.Name, estimate);
        }
    }

    /// <summary>Gets one estimate per element, in the order of <see cref="CompiledModel.Parameters"/>.</summary>
    /// <remarks>Calculations saved with <see cref="Model.Deterministic"/> are not included.</remarks>
    public IReadOnlyList<BestFitEstimate> Estimates { get; }

    /// <summary>Gets the logarithm of the probability or density of all the observations at the estimates.</summary>
    /// <remarks>It includes every constant, and no prior.</remarks>
    public double LogLikelihood { get; }

    /// <summary>Gets the number of free parameters in the model, including those estimated at an edge.</summary>
    /// <remarks>K proportions that sum to one contribute K − 1 parameters and K estimates.</remarks>
    public int ParameterCount { get; }

    /// <summary>Gets the number of searches.</summary>
    public int Searches { get; }

    /// <summary>Gets how many searches reached this log likelihood, to within 0.00001.</summary>
    /// <remarks>
    /// The others stopped at a lower peak or failed. If few agree, use more searches. Even if all agree, there may be
    /// a higher peak that they missed.
    /// </remarks>
    public int SearchesThatAgree { get; }

    /// <summary>Gets the estimate with this name. For an element of a vector, include the brackets.</summary>
    /// <exception cref="KeyNotFoundException">No estimate has this name.</exception>
    public BestFitEstimate this[string name] => _byName.TryGetValue(name, out var estimate) ? estimate
        : throw new KeyNotFoundException($"No estimate is named '{name}'. The names are in Estimates.");
}
