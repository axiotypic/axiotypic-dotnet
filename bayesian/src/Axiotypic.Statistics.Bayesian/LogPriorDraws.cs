// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Log prior densities on the declared scales, without sampler Jacobians.</summary>
/// <remarks>
/// For a positive parameter x sampled using z = ln(x), the sampler adds z to the
/// log density to account for the change of variable. These values describe the prior
/// on x itself. A conditional prior uses the other parameters from the same draw.
/// </remarks>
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
