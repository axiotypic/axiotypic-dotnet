// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment;

/// <summary>A database's default collation against its model's.</summary>
/// <param name="Database">The database's.</param>
/// <param name="Model">The model's.</param>
/// <param name="Columns">When they differ, the columns that would silently take the database's.</param>
/// <param name="Error">Why the script could not be read for such columns.</param>
public sealed record CollationCheck(string Database, string Model, IReadOnlyList<DefaultCollationColumn> Columns, string? Error);
