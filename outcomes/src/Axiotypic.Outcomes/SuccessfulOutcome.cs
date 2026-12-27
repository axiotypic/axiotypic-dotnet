// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Outcomes;

/// <summary>Base for successful cases, including completions with warnings.</summary>
public abstract record SuccessfulOutcome : Outcome
{
    /// <inheritdoc />
    public sealed override bool IsSuccess => true;
}
