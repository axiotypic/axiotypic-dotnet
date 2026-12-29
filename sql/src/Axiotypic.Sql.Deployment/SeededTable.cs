// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment;

/// <summary>A table that the publish changes.</summary>
/// <param name="Table">The table.</param>
/// <param name="Outcome">Whether it held a row after seeding, before any step fixtures ran.</param>
/// <param name="Message">Why, or how.</param>
public sealed record SeededTable(string Table, SeedOutcome Outcome, string Message);
