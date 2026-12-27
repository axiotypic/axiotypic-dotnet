// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment;

/// <summary>One stage of an upgrade check.</summary>
/// <param name="Name">
/// The stage: <c>read</c>, <c>previous</c> or <c>install</c>, <c>report</c>, <c>seed</c>, <c>publish</c>,
/// <c>steps</c>, <c>convergence</c> or <c>repeat</c>.
/// </param>
/// <param name="Outcome">Refused when the change fails the check, and failed when the check could not be made.</param>
/// <param name="Message">What it found.</param>
public sealed record UpgradeStage(string Name, DeploymentOutcome Outcome, string Message);
