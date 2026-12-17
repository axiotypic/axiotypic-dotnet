// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Outcomes;

/// <summary>The operation rejected input that failed its validation rules.</summary>
public sealed record ValidationFailedOutcome : UnsuccessfulOutcome;

/// <summary>The operation could not accept the request.</summary>
public sealed record InvalidRequestOutcome : UnsuccessfulOutcome;

/// <summary>The requested resource could not be found.</summary>
public sealed record NotFoundOutcome : UnsuccessfulOutcome;

/// <summary>The caller lacks access to the operation.</summary>
public sealed record AccessDeniedOutcome : UnsuccessfulOutcome;

/// <summary>A service required to complete the operation was unavailable.</summary>
public sealed record ServiceUnavailableOutcome : UnsuccessfulOutcome;

/// <summary>
/// The current state of the resource, such as a concurrent change to it, prevented the operation. Declare a named
/// case instead when callers must tell this conflict apart from another.
/// </summary>
public sealed record ConflictOutcome : UnsuccessfulOutcome;
