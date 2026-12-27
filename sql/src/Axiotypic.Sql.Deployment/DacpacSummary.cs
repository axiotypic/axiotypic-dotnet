// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment;

/// <summary>A DACPAC file.</summary>
/// <param name="File">Its file name.</param>
/// <param name="Sha256">Its SHA-256, in lower-case hex.</param>
/// <param name="Version">The version the build gave it, or <see langword="null"/> when it was not read.</param>
public sealed record DacpacSummary(string File, string Sha256, string? Version);
