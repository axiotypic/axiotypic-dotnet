// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Outcomes;

/// <summary>Base for expected failures.</summary>
public abstract record UnsuccessfulOutcome : Outcome
{
    /// <inheritdoc />
    public sealed override bool IsSuccess => false;
}
