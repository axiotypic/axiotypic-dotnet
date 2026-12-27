// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment;

/// <summary>A once-only step that a release adds.</summary>
/// <param name="Id">The step's id.</param>
/// <param name="Side">When it runs.</param>
/// <param name="ScriptHash">The hash of its body, which its journal row records.</param>
public sealed record BundleStep(string Id, StepSide Side, string ScriptHash);
