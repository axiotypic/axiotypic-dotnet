// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment;

/// <summary>Whether the script a publish would run is the one that was reviewed.</summary>
/// <param name="Equal">Whether they are the same.</param>
/// <param name="RefreshRunsSorted">
/// Whether a run of module refreshes was out of name order in either script, so that both were compared with each
/// run sorted.
/// </param>
/// <param name="FirstDifference">Where they first differ.</param>
public sealed record ScriptComparison(bool Equal, bool RefreshRunsSorted, ScriptDifference? FirstDifference);
