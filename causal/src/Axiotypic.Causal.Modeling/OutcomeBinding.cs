// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Causal.Modeling;

/// <summary>The two checks of a formula and its training frame. Only a successful binding supplies a plan.</summary>
public sealed class OutcomeBinding
{
    private readonly OutcomePlan? _plan;

    internal OutcomeBinding(ModelCheck report, BindingReport dataReport, OutcomePlan? plan)
    {
        Report = report;
        DataReport = dataReport;
        _plan = plan;
    }

    /// <summary>Gets the original outcome check, including the graph, mapping and bound specification.</summary>
    public ModelCheck Report { get; }

    /// <summary>Gets the checks of support, missing inputs and scope for the fixed training population.</summary>
    public BindingReport DataReport { get; }

    /// <summary>Returns a plan only if both checks passed.</summary>
    public bool TryGetPlan([NotNullWhen(true)] out OutcomePlan? plan)
    {
        plan = _plan;
        return plan is not null;
    }

    /// <summary>Returns the checked comparison plan.</summary>
    /// <exception cref="OutcomeBindingException">At least one check failed or was unverified.</exception>
    public OutcomePlan RequirePlan() => _plan ?? throw new OutcomeBindingException(this);
}
