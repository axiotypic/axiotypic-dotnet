// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;

namespace Axiotypic.Causal.Modeling;

/// <summary>One reason for a model decision, including the source or the graph evidence when available.</summary>
public sealed class ModelDiagnostic
{
    internal ModelDiagnostic(ModelCode code, IReadOnlyList<Variable> variables, string message,
        ModelSeverity severity = ModelSeverity.Failure, string? source = null, int? row = null,
        Term? term = null, AdjustmentDiagnostic? adjustment = null, Link? link = null,
        IReadOnlyList<(string Source, string Value)>? references = null)
    {
        Code = code;
        Variables = variables;
        Message = message;
        Severity = severity;
        Source = source;
        Row = row;
        Term = term;
        Adjustment = adjustment;
        Link = link;
        ReferenceValues = references ?? [];
    }

    internal ModelDiagnostic(AdjustmentDiagnostic finding)
        : this((ModelCode)finding.Code, finding.Variables, finding.Message,
            finding.IsAdvisory ? ModelSeverity.Advisory : ModelSeverity.Failure, adjustment: finding)
    {
    }

    /// <summary>Gets the stable kind of finding.</summary>
    public ModelCode Code { get; }

    /// <summary>Gets how the finding affects the result.</summary>
    public ModelSeverity Severity { get; }

    /// <summary>Gets the involved variables. For a set mismatch these are the differences in declaration order.</summary>
    public IReadOnlyList<Variable> Variables { get; }

    /// <summary>Gets an explanation and guidance for interpreting or correcting the specification.</summary>
    public string Message { get; }

    /// <summary>Gets the original source name for a finding about one column.</summary>
    public string? Source { get; }

    /// <summary>Gets the zero-based observation index for a missing value.</summary>
    public int? Row { get; }

    /// <summary>Gets the original term for a finding about a term.</summary>
    public Term? Term { get; }

    /// <summary>Gets the underlying graph finding, including its path, directed arrows and opening routes.</summary>
    public AdjustmentDiagnostic? Adjustment { get; }

    /// <summary>Gets the link that defines the scale of a coefficient advisory.</summary>
    public Link? Link { get; }

    /// <summary>Gets the source names and fitted reference values for a coefficient advisory.</summary>
    public IReadOnlyList<(string Source, string Value)> ReferenceValues { get; }
}
