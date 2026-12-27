// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment;

/// <summary>What one gate found.</summary>
/// <param name="Name">
/// The gate: <c>bundle</c>, <c>release</c>, <c>collation</c>, <c>destructive</c>, <c>dataLoss</c>,
/// <c>refactorLog</c>, <c>stepJournal</c> or <c>reviewedScript</c>.
/// </param>
/// <param name="Outcome">Whether it lets the deployment go on.</param>
/// <param name="Message">What it found. Empty when it found nothing.</param>
public sealed record GateResult(string Name, GateOutcome Outcome, string Message)
{
    internal static GateResult Pass(string name, string message = "") => new(name, GateOutcome.Passed, message);

    internal static GateResult Refuse(string name, string message) => new(name, GateOutcome.Refused, message);
}
