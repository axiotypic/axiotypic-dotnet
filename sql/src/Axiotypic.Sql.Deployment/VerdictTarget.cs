// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment;

/// <summary>The server and database a run read or wrote.</summary>
/// <param name="Server">The server.</param>
/// <param name="DatabaseName">The database's name on the server.</param>
public sealed record VerdictTarget(string Server, string DatabaseName);
