// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>A diagnostic that the draws or sampler records could not supply for every parameter or chain.</summary>
public sealed class UnavailableSamplingCheck
{
    internal UnavailableSamplingCheck(SamplingDiagnostic diagnostic, string reason) => (Diagnostic, Reason) = (diagnostic, reason);

    /// <summary>Gets the measure that could not be checked.</summary>
    public SamplingDiagnostic Diagnostic { get; }

    /// <summary>Gets the reason the check could not run.</summary>
    public string Reason { get; }

    /// <summary>Names the missing check and explains why it could not run.</summary>
    public override string ToString() => $"{SamplingFinding.Name(Diagnostic)} unavailable. {Reason}";
}
