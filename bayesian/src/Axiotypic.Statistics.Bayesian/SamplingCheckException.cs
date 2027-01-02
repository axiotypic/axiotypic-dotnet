// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>A fit did not pass its sampling check.</summary>
/// <remarks>
/// <see cref="SamplingCheck.ThrowIfFailed"/> throws this exception. The message says what the check found and what it could not
/// check. The exception holds only this text, so it does not keep the draws of the fit in memory.
/// </remarks>
public sealed class SamplingCheckException : InvalidOperationException
{
    // Do not store the check. A finding refers to its quantity and so to every draw of the fit. A simulation keeps the exception of
    // each failed study, and would then keep all of their draws.
    internal SamplingCheckException(SamplingCheck check)
        : base(check.ToString().TrimEnd('\n'))
    {
    }

    internal SamplingCheckException(RepairedFit repaired)
        : base(repaired.ToString().TrimEnd('\n'))
    {
    }
}
