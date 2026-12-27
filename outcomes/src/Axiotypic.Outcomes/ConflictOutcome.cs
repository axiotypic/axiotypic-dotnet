// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Outcomes;

/// <summary>
/// The current state of the resource, such as a concurrent change to it, prevented the operation. Declare a named
/// case instead when callers must tell this conflict apart from another.
/// </summary>
public sealed record ConflictOutcome : UnsuccessfulOutcome;
