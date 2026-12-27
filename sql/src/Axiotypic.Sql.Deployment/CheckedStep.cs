// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment;

/// <summary>A once-only step in the DACPAC being checked.</summary>
/// <param name="Id">The step's id.</param>
/// <param name="Side">When it runs.</param>
/// <param name="Plan">What the check does with it.</param>
public sealed record CheckedStep(string Id, StepSide Side, StepPlanKind Plan);
