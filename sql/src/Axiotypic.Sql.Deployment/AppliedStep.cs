// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment;

/// <summary>A once-only step that a database's journal says was applied to it.</summary>
/// <param name="Id">The step's id.</param>
/// <param name="Side">When it ran.</param>
/// <param name="AppliedAt">When it was applied.</param>
/// <param name="AppliedBy">The login that applied it.</param>
/// <param name="DacpacVersion">The version of the DACPAC that carried it.</param>
/// <param name="ScriptHash">The hash of its body.</param>
public sealed record AppliedStep(string Id, StepSide Side, DateTimeOffset AppliedAt, string AppliedBy, string DacpacVersion, string ScriptHash);
