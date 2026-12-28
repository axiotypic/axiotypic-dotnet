// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal.Modeling;

/// <summary>A requested comparison plan is unavailable. Inspect both checks on the binding.</summary>
public sealed class OutcomeBindingException : InvalidOperationException
{
    internal OutcomeBindingException(OutcomeBinding binding)
        : base("No comparison plan. Check the graph and data reports for " +
            string.Join(", ", binding.Report.Diagnostics.Concat(binding.DataReport.Diagnostics)
                .Where(d => d.Severity != ModelSeverity.Advisory).Select(d => d.Code).Distinct()) + ".")
    {
        Binding = binding;
    }

    /// <summary>Gets the original binding with its graph and data reports.</summary>
    public OutcomeBinding Binding { get; }
}
