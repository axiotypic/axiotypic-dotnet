// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment;

/// <summary>An operation in a deploy report.</summary>
/// <param name="Name">The operation, as sqlpackage names it.</param>
/// <param name="Destructive">Whether it needs the destructive allowance.</param>
/// <param name="Items">The objects it acts on.</param>
public sealed record ReportOperation(string Name, bool Destructive, IReadOnlyList<ReportItem> Items);
