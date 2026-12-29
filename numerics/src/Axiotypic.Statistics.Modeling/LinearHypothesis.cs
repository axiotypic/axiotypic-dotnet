// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling;

/// <summary>A linear equality Lβ = r. Evaluation of Lβ is independent of r.</summary>
public sealed class LinearHypothesis
{
    private readonly double[] _target;

    internal LinearHypothesis(Contrast contrast, double[] target) => (Contrast, _target) = (contrast, target);

    /// <summary>Gets the linear functions in restriction order.</summary>
    public Contrast Contrast { get; }
    /// <summary>Gets the specified values in restriction order.</summary>
    public ReadOnlySpan<double> Target => _target;
}
