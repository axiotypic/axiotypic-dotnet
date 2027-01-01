// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>A diagnostic that the draws or sampler records could not supply for every parameter or chain, or with only one chain.</summary>
public sealed class UnavailableSamplingCheck
{
    internal UnavailableSamplingCheck(SamplingDiagnostic diagnostic, string reason, bool isIncomplete = false) =>
        (Diagnostic, Reason, IsIncomplete) = (diagnostic, reason, isIncomplete);

    // Whether the check ran for a part: the variables that the draws hold, or the two halves of the only chain.
    internal bool IsIncomplete { get; }

    /// <summary>Gets the measure that could not be checked, or not in full.</summary>
    public SamplingDiagnostic Diagnostic { get; }

    /// <summary>Gets the reason the check could not run or is incomplete.</summary>
    public string Reason { get; }

    /// <summary>Names the check and explains why it could not run or is incomplete.</summary>
    public override string ToString() => $"{SamplingFinding.Name(Diagnostic)} {(IsIncomplete ? "incomplete" : "unavailable")}. {Reason}";
}
