// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal.Modeling;

/// <summary>A requested comparison plan is unavailable. Inspect both checks on the binding.</summary>
/// <remarks>
/// The first line of the message names each code. The findings follow, without the advisories and with at most five for each code.
/// The reports of the <see cref="Binding"/> have every finding.
/// </remarks>
public sealed class OutcomeBindingException : InvalidOperationException
{
    internal OutcomeBindingException(OutcomeBinding binding)
        : base(ModelText.WhyNoPlan(binding))
    {
        Binding = binding;
    }

    /// <summary>Gets the original binding with its graph and data reports.</summary>
    public OutcomeBinding Binding { get; }
}
