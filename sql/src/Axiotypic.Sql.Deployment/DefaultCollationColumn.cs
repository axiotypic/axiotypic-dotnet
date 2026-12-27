// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment;

/// <summary>A character column that a script writes without a collation.</summary>
/// <param name="Object">The table or table type.</param>
/// <param name="Column">The column.</param>
/// <param name="DataType">The type the script gives it.</param>
/// <param name="Kind">The kind of statement.</param>
/// <param name="Line">The script line.</param>
public sealed record DefaultCollationColumn(string Object, string Column, string DataType, string Kind, int Line);
