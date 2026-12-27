// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian;

/// <summary>Local sensitivity of one marginal distribution. Larger values mean larger changes.</summary>
public sealed class ElementSensitivity
{
    internal ElementSensitivity(VariableDraws variable, int element, double prior, double likelihood) =>
        (Variable, Element, Prior, Likelihood) = (variable, element, prior, likelihood);

    /// <summary>Gets the original variable, including its dimension and labels.</summary>
    public VariableDraws Variable { get; }

    /// <summary>Gets the zero-based element index, zero for a scalar.</summary>
    public int Element { get; }

    /// <summary>Gets the same display name as the posterior summary.</summary>
    public string Name => Variable.ElementLabel(Element) is { } label ? $"{Variable.Name}[{label}]" : Variable.Name;

    /// <summary>Gets the sensitivity to the selected prior factors.</summary>
    public double Prior { get; }

    /// <summary>Gets the sensitivity to the joint likelihood.</summary>
    public double Likelihood { get; }
}
