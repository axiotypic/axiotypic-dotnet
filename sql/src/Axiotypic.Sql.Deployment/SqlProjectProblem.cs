// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment;

/// <summary>Something wrong with a SQL project's files.</summary>
/// <param name="File">The file, relative to the project's directory.</param>
/// <param name="Message">What is wrong, and how to put it right.</param>
public sealed record SqlProjectProblem(string File, string Message);
