// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment;

/// <summary>The first line at which two scripts differ.</summary>
/// <param name="Line">The line's number.</param>
/// <param name="Reviewed">The line in the reviewed script, or <see langword="null"/> past its end.</param>
/// <param name="Fresh">The line in the fresh script, or <see langword="null"/> past its end.</param>
public sealed record ScriptDifference(int Line, string? Reviewed, string? Fresh);
