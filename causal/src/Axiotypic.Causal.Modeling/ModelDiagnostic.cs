// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Causal.Modeling;

/// <summary>One failure, limitation or advisory together with its supporting evidence.</summary>
public sealed class ModelDiagnostic
{
    internal ModelDiagnostic(ModelCode code, string message, IReadOnlyList<DagVariable> variables,
        ModelSeverity severity = ModelSeverity.Failure, string? sourceName = null, int? row = null,
        AdjustmentDiagnostic? adjustment = null, Term? term = null, Link? scale = null,
        IReadOnlyList<CoefficientReference>? references = null)
    {
        Code = code;
        Message = message;
        Variables = variables;
        Severity = severity;
        SourceName = sourceName;
        Row = row;
        Adjustment = adjustment;
        Term = term;
        Scale = scale;
        References = references ?? [];
    }

    /// <summary>Gets the stable reason for the finding.</summary>
    public ModelCode Code { get; }

    /// <summary>Gets the effect on the overall result.</summary>
    public ModelSeverity Severity { get; }

    /// <summary>Gets the explanation and suggested action.</summary>
    public string Message { get; }

    /// <summary>Gets the involved variables. For a set mismatch these are the differences in either direction.</summary>
    public IReadOnlyList<DagVariable> Variables { get; }

    /// <summary>Gets the source name, if applicable, even when no variable matched it.</summary>
    public string? SourceName { get; }

    /// <summary>Gets the zero-based row with a missing value or the first unsupported stratum, otherwise null.</summary>
    public int? Row { get; }

    /// <summary>Gets the original graph diagnostic with its arrows and opening routes, when applicable.</summary>
    public AdjustmentDiagnostic? Adjustment { get; }

    /// <summary>Gets the relevant design term, when applicable.</summary>
    public Term? Term { get; }

    /// <summary>Gets the link scale for a coefficient advisory, otherwise null.</summary>
    public Link? Scale { get; }

    /// <summary>Gets the fitted references for the interaction partner or, for log odds, the population predictors.</summary>
    public IReadOnlyList<CoefficientReference> References { get; }
}
