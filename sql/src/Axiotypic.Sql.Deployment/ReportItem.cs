// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment;

/// <summary>An object that an operation acts on.</summary>
/// <param name="Value">Its name, as <c>[schema].[object]</c>.</param>
/// <param name="Type">Its model type, such as <c>SqlTable</c>.</param>
/// <param name="Disposition">What becomes of it, when the operation is a drop.</param>
public sealed record ReportItem(string Value, string? Type, DropDisposition? Disposition = null);
